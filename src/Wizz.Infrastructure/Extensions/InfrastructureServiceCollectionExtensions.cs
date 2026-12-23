namespace Wizz.Infrastructure.Extensions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OllamaSharp;
using System.Linq;
using Wizz.Application.Abstractions;
using Wizz.Application.AI;
using Wizz.Application.Modules;
using Wizz.Application.UseCases.Modules;
using Wizz.Infrastructure.AI;
using Wizz.Infrastructure.AI.Perception;
using Wizz.Infrastructure.Data;
using Wizz.Infrastructure.Devices;
using Wizz.Infrastructure.Modules;
using Wizz.Infrastructure.Repositories;
using Wizz.Infrastructure.Services;

/// <summary>تسجيل خدمات Infrastructure في DI Container.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddWizzInfrastructure(
        this IServiceCollection services,
        string connectionString,
        string ollamaBaseUrl,
        string ollamaModel,
        IConfiguration configuration)
    {
        // DbContext
        services.AddDbContext<WizzDbContext>(options =>
            options.UseSqlite(connectionString));

        // Unit of Work & Repositories
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ISaleRepository, SaleRepository>();
        services.AddScoped<IStockMovementRepository, StockMovementRepository>();
        services.AddScoped<IStockDocumentRepository, StockDocumentRepository>();
        services.AddScoped<ICashMovementRepository, CashMovementRepository>();
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAuditLogger, AuditLogger>();

        // الوحدات الاختيارية — كتالوج محلي ثابت وحالة محفوظة في ملف محلي.
        // الوحدة المطفأة لا تُسجَّل خدماتها ولا تستهلك موارد الجهاز.
        services.AddSingleton<IModuleStateStore>(_ => new ModuleStateStore());
        services.AddSingleton(_ => new ModuleCatalog(new[] { DocumentReaderModule.Descriptor }));
        services.AddScoped<IModuleGate>(sp =>
        {
            var catalog = sp.GetRequiredService<ModuleCatalog>();
            var store = sp.GetRequiredService<IModuleStateStore>();
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            return new ModuleGate(catalog, store, unitOfWork);
        });
        services.AddScoped<GetModulesUseCase>();
        services.AddScoped<SetModuleEnabledUseCase>();

        // تخصيصات التقاط الصورة — ملف محلي مستقل بلا قاعدة بيانات ولا إرسال.
        services.AddSingleton<IImageCaptureSettingsStore>(_ => new ImageCaptureSettingsStore());

        // Devices (Mock for MVP)
        services.AddSingleton<IPrinter, MockPrinter>();

        // AI - Local Ollama (Singleton واحد للمحلي)
        // ملاحظة: AiSettingsProvider Singleton (أُضيف أدناه) — نحقنه لاحقاً لتجنب lifetime mismatch
        services.AddKeyedSingleton<ILlmProvider>("local", (sp, _) =>
        {
            var settings = sp.GetRequiredService<IAiSettingsProvider>();
            var logger = sp.GetService<ILogger<LocalLlmProvider>>();
            return new LocalLlmProvider(ollamaBaseUrl, ollamaModel, settings, logger);
        });

        // AI - الإعدادات (Singleton حتى تُشارَك عبر الخدمات والعمليات)
        services.AddSingleton<IAiSettingsProvider, AiSettingsProvider>();

        // AI - مصنع موفري السحابة
        services.AddSingleton<ILlmProviderFactory, AiProviderFactory>();

        // AI - مقيّم قدرة الجهاز (Singleton)
        services.AddSingleton<IDeviceCapabilityEvaluator>(sp =>
        {
            var localProvider = sp.GetKeyedService<ILlmProvider>("local");
            return new DeviceCapabilityEvaluator(localProvider);
        });

        // AI - مُتبّع الحصة المجانية (Scoped)
        services.AddScoped<IQuotaTracker>(sp =>
        {
            var settings = sp.GetRequiredService<IAiSettingsProvider>();
            return new QuotaTracker(settings.MonthlyFreeTokenLimit);
        });

        // AI - سياسة الإرجاع الآمن (Singleton)
        services.AddSingleton<IFallbackPolicy>(sp =>
        {
            var maxAttemptsStr = configuration["AI:FallbackMaxAttempts"];
            var maxAttempts = string.IsNullOrEmpty(maxAttemptsStr) ? 2 : int.Parse(maxAttemptsStr);
            return new FallbackPolicy(maxAttempts);
        });

        // AI - موجه النماذج المستقل (Scoped)
        services.AddScoped<IModelRouter>(sp =>
        {
            var builtIn = sp.GetRequiredService<BuiltInAssistant>();
            var localLlm = sp.GetKeyedService<ILlmProvider>("local");
            var settings = sp.GetRequiredService<IAiSettingsProvider>();
            var deviceEvaluator = sp.GetRequiredService<IDeviceCapabilityEvaluator>();
            var quotaTracker = sp.GetRequiredService<IQuotaTracker>();
            var fallbackPolicy = sp.GetRequiredService<IFallbackPolicy>();
            var providerFactory = sp.GetRequiredService<ILlmProviderFactory>();
            var memory = sp.GetService<Wizz.Application.AI.Memory.IConversationMemory>();
            var preferences = sp.GetService<Wizz.Application.AI.Memory.UserPreferenceStore>();
            var priority = sp.GetService<Wizz.Application.AI.Routing.AutoRoutePriority>();
            var decisionLog = sp.GetService<Wizz.Application.AI.Routing.RouteDecisionLog>();

            return new ModelRouter(builtIn, localLlm, settings, deviceEvaluator, quotaTracker, fallbackPolicy, providerFactory, memory, preferences, priority, decisionLog);
        });

        // AI Tools
        services.AddScoped<GetSalesSummaryTool>();
        services.AddScoped<SearchProductTool>();
        services.AddScoped<GetStoreInfoTool>();

        // سجل أدوات الذكاء الاصطناعي — يُبنى مرة واحدة لكل نطاق ويُسجَّل فيه الأدوات
        services.AddScoped<IAiToolRegistry>(sp =>
        {
            var registry = new AiToolRegistry();
            registry.Register(sp.GetRequiredService<GetSalesSummaryTool>());
            registry.Register(sp.GetRequiredService<SearchProductTool>());
            registry.Register(sp.GetRequiredService<GetStoreInfoTool>());
            return registry;
        });

        // Backup Service — يعتمد على DbContext المُدار، لذا يجب أن يكون Scoped
        services.AddScoped<IBackupService>(sp =>
            new BackupService(sp.GetRequiredService<WizzDbContext>()));

        // تصدير البيانات الأساسية — ZIP يحوي CSV عربي وmanifest بلا أسرار.
        services.AddScoped<IDataExportService, DataExportService>();

        return services;
    }
}