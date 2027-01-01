using Bunit;
using Bunit.TestDoubles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Wizz.Application.Abstractions;
using Wizz.Application.AI;
using Wizz.Application.AI.Memory;
using Wizz.Application.AI.Perception;
using Wizz.Application.AI.Routing;
using Wizz.Application.DTOs;
using Wizz.Application.Receipts;
using Wizz.Application.Security;
using Wizz.Application.Reports;
using Wizz.Application.UseCases.Products;
using Wizz.Application.UseCases.Receipt;
using Wizz.Application.UseCases.Reports;
using Wizz.Application.UseCases.Sales;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Application.UseCases.Store;
using Wizz.Domain;
using Wizz.Infrastructure.AI.Perception;
using Wizz.Infrastructure.Data;
using Wizz.Infrastructure.Extensions;
using Wizz.Infrastructure.Modules;
using Wizz.Presentation.Pages.AI;
using Wizz.Presentation.Security;
using Wizz.Presentation.Services;

namespace Wizz.Presentation.Tests;

/// <summary>
/// بيئة اختبار حقيقية لمكوّنات Blazor: SQLite مؤقت + خدمات التطبيق الفعلية
/// مع بدائل لخدمات الذكاء الاصطناعي والملفات المحلية كي لا يُلمس أي ملف أو خدمة خارجية.
/// </summary>
internal sealed class UiTestHost : IAsyncDisposable
{
    private UiTestHost(bool throwOnAi)
    {
        RootDir = Path.Combine(Path.GetTempPath(), "wizz-presentation-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(RootDir);
        DbPath = Path.Combine(RootDir, "wizz-test.db");
        ConnectionString = $"Data Source={DbPath}";

        Context = new BunitContext();
        Context.JSInterop.Mode = JSRuntimeMode.Loose;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ReceiptPrinter:ArchiveDirectory"] = Path.Combine(RootDir, "receipts"),
            })
            .Build();

        ModelRouter = throwOnAi ? new ThrowingModelRouter() : new StubModelRouter();
        AiSettings = throwOnAi ? new ThrowingAiSettingsProvider() : new StubAiSettingsProvider();

        var services = Context.Services;
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddWizzInfrastructure(ConnectionString, "http://127.0.0.1:11434", "offline-test-model", configuration);

        // استبدال الخدمات التي تقرأ/تكتب ملفات المستخدم الحقيقية أو تستدعي الشبكة.
        services.AddSingleton<IAiSettingsProvider>(AiSettings);
        services.AddSingleton<IModelRouter>(ModelRouter);
        services.AddSingleton<ILlmProviderFactory>(
            throwOnAi ? new ThrowingLlmProviderFactory() : new StubLlmProviderFactory());
        services.AddSingleton<IQuotaTracker>(throwOnAi ? new ThrowingQuotaTracker() : new StubQuotaTracker());
        services.AddSingleton<IModuleStateStore>(_ => new ModuleStateStore(Path.Combine(RootDir, "modules.json")));
        services.AddSingleton<IFreeModelCatalogService>(new StubFreeModelCatalogService());
        services.AddSingleton<IDeviceCapabilityEvaluator>(new StubDeviceCapabilityEvaluator());
        services.AddScoped<IBackupService>(_ => new StubBackupService());
        services.AddSingleton<IOcrAliasStore>(new OcrAliasStore(Path.Combine(RootDir, "aliases.json")));

        services.AddScoped<CurrentUser>();
        services.AddScoped<SafeAudit>();
        services.AddScoped<ThermalReceiptService>();
        services.AddScoped<DirectReceiptPrinter>();
        services.AddScoped(_ => new ReceiptBrowserPrinter(
            Path.Combine(RootDir, "print"),
            path => OpenedPrintFiles.Add(path)));
        services.AddScoped<ReportPdfService>();
        services.AddSingleton(BarcodeReaderSettingsStore.CreateInMemory());
        services.AddSingleton(NetworkAccessSettingsStore.CreateInMemory());
        services.AddSingleton<SerialBarcodeScanner>();
        services.AddSingleton<ISerialBarcodeScanner>(sp => sp.GetRequiredService<SerialBarcodeScanner>());
        services.AddSingleton<WindowsPrinterEnumerator>();
        services.AddScoped<CreateSaleUseCase>();
        services.AddScoped<CreatePurchaseUseCase>();
        services.AddScoped<VoidPurchaseUseCase>();
        services.AddScoped<GetPurchasesUseCase>();
        services.AddScoped<GenerateReceiptUseCase>();
        services.AddScoped<GenerateSalesReturnReceiptUseCase>();
        services.AddScoped<OcrDraftHandoff>();
        services.AddScoped<IConversationMemory, ConversationMemory>();
        services.AddScoped<UserPreferenceStore>();
        services.AddScoped<AiMemoryStore>();
        services.AddScoped(_ => AutoRoutePriority.Default);
        services.AddScoped<RouteDecisionLog>();
        services.AddScoped<AiRoutePriorityStore>();
        services.AddScoped<SupplierWasteMemoryService>();
        services.AddScoped<GetCashReportUseCase>();
        services.AddScoped<GetPurchaseReportUseCase>();
        services.AddScoped<GetProfitLossReportUseCase>();
        services.AddScoped<ReportExportService>();
        services.AddScoped<GetStoreSettingsUseCase>();
        services.AddScoped<ModifySaleUseCase>();
        services.AddScoped<CancelSaleUseCase>();
        services.AddScoped<RecordDebtPaymentUseCase>();
        services.AddScoped<CreateSalesReturnUseCase>();
        services.AddScoped<RecordWasteUseCase>();
        services.AddScoped<CreateProductUseCase>();
        services.AddScoped<UpdateProductUseCase>();
        services.AddScoped<AdjustStockUseCase>();

        Authorization = Context.AddAuthorization();
    }

    public BunitContext Context { get; }

    public BunitAuthorizationContext Authorization { get; }

    public string RootDir { get; }

    public string DbPath { get; }

    public string ConnectionString { get; }

    public IModelRouter ModelRouter { get; }

    public IAiSettingsProvider AiSettings { get; }

    /// <summary>مسارات ملفات الإيصالات التي فُتحت للطباعة في المتصفح خلال الاختبار (بدون تشغيل متصفح حقيقي).</summary>
    public List<string> OpenedPrintFiles { get; } = new();

    public static async Task<UiTestHost> CreateAsync(bool throwOnAi = false)
    {
        var host = new UiTestHost(throwOnAi);
        using var scope = host.Context.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WizzDbContext>();
        await db.Database.EnsureCreatedAsync();
        return host;
    }

    public async Task<Store> SeedStoreAsync(bool inventoryEnabled = false)
    {
        using var scope = Context.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WizzDbContext>();
        var store = new Store(
            name: "متجر اختبار اصطناعي",
            address: "عنوان اختبار اصطناعي",
            phone: "0550000000",
            taxNumber: "000000000000000",
            commercialRegister: "00/00-0000000",
            allowCreditSales: true,
            currency: "DZD",
            inventoryEnabled: inventoryEnabled,
            cashDrawerEnabled: true,
            smallCashSettlementTolerance: 10m);
        db.Stores.Add(store);
        await db.SaveChangesAsync();
        return store;
    }

    public async Task<Product> SeedProductAsync(
        string name = "منتج اختبار اصطناعي",
        decimal retailPrice = 150m,
        decimal wholesalePrice = 120m,
        decimal stockQuantity = 50m,
        string barcode = "TEST-001")
    {
        using var scope = Context.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WizzDbContext>();
        var product = new Product(
            name,
            retailPrice,
            wholesalePrice,
            isService: false,
            barcode: barcode,
            description: "وصف اصطناعي",
            stockQuantity: stockQuantity);
        product.AddUnit("قطعة", "قطعة", 1m);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    public async Task<User> SeedUserAsync(
        UserRole role = UserRole.Admin,
        string username = "admin.test",
        string fullName = "مستخدم اختبار اصطناعي")
    {
        using var scope = Context.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WizzDbContext>();
        var existing = await db.Users.FirstOrDefaultAsync(u => u.Username == username);
        if (existing is not null)
        {
            return existing;
        }

        var user = new User(username, PasswordHasher.Hash("Synthetic123"), fullName, role);
        user.RecordLogin();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public void SignIn(User user)
    {
        Authorization.SetAuthorized(user.Username);
        Authorization.SetAuthenticationType("test");
        Authorization.SetClaims(UserClaimsFactory.Create(user, "test").Claims.ToArray());
        Authorization.SetPolicies(
            Enum.GetValues<Permission>()
                .Where(user.HasPermission)
                .Select(PermissionPolicy.For)
                .ToArray());
    }

    public async Task<T> WithDbAsync<T>(Func<WizzDbContext, Task<T>> action)
    {
        using var scope = Context.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WizzDbContext>();
        return await action(db);
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(RootDir))
            {
                Directory.Delete(RootDir, recursive: true);
            }
        }
        catch
        {
            // تنظيف مؤقت فقط؛ لا يفشل الاختبار بسببه.
        }
    }

    internal sealed class StubModelRouter : IModelRouter
    {
        public Task<ModelRouteResult> RouteAsync(AiQueryInputDto input, CancellationToken ct = default)
            => throw new InvalidOperationException("AI route should not be called.");

        public Task<bool> HasCapableRouteAsync(AiQueryInputDto input, CancellationToken ct = default)
            => Task.FromResult(false);

        public Task<RouterStatusDto> GetStatusAsync(CancellationToken ct = default)
            => Task.FromResult(new RouterStatusDto(
                BuiltInAvailable: true,
                LocalAvailable: false,
                LocalModel: null,
                CloudAvailable: false,
                CloudProvider: null,
                RouteCount: 1,
                SummaryMessage: "المساعد المدمج متاح."));

        public Task<(bool Success, string Message)> TestCloudConnectionAsync(CancellationToken ct = default)
            => Task.FromResult((false, "السحابة معطلة في الاختبار."));

        public Task<IReadOnlyList<string>> GetAvailableLocalModelsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());

        public Task SetLocalModelAsync(string modelName, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    internal sealed class ThrowingModelRouter : IModelRouter
    {
        public int CallCount { get; private set; }

        private InvalidOperationException Fail(string operation)
        {
            CallCount++;
            return new InvalidOperationException($"AI model router must not be called during sale flow ({operation}).");
        }

        public Task<ModelRouteResult> RouteAsync(AiQueryInputDto input, CancellationToken ct = default)
            => throw Fail(nameof(RouteAsync));

        public Task<bool> HasCapableRouteAsync(AiQueryInputDto input, CancellationToken ct = default)
            => throw Fail(nameof(HasCapableRouteAsync));

        public Task<RouterStatusDto> GetStatusAsync(CancellationToken ct = default)
            => throw Fail(nameof(GetStatusAsync));

        public Task<(bool Success, string Message)> TestCloudConnectionAsync(CancellationToken ct = default)
            => throw Fail(nameof(TestCloudConnectionAsync));

        public Task<IReadOnlyList<string>> GetAvailableLocalModelsAsync(CancellationToken ct = default)
            => throw Fail(nameof(GetAvailableLocalModelsAsync));

        public Task SetLocalModelAsync(string modelName, CancellationToken ct = default)
            => throw Fail(nameof(SetLocalModelAsync));
    }

    internal sealed class StubAiSettingsProvider : IAiSettingsProvider
    {
        public bool IsCloudEnabled { get; set; }

        public bool CloudSharingEnabled { get; set; }

        public string? PreferredLocalModel => null;

        public string LocalModelLevel { get; set; } = "light";

        public string? PreferredCloudProvider => null;

        public int? MonthlyFreeTokenLimit => null;

        public int UsedTokensThisMonth => 0;

        public bool IsQuotaExceeded => false;

        public void RecordTokenUsage(int tokens)
        {
        }

        public string? GetCloudConfigHash() => null;

        public IEnumerable<CloudProviderConfig>? GetCloudProvidersConfig() => null;

        public string? GetCloudApiKey() => null;

        public void SetCloudApiKey(string apiKey)
        {
        }
    }

    internal sealed class ThrowingAiSettingsProvider : IAiSettingsProvider
    {
        private static InvalidOperationException Fail(string operation)
            => new($"AI settings must not be touched during sale flow ({operation}).");

        public bool IsCloudEnabled
        {
            get => throw Fail(nameof(IsCloudEnabled));
            set => throw Fail(nameof(IsCloudEnabled));
        }

        public bool CloudSharingEnabled
        {
            get => throw Fail(nameof(CloudSharingEnabled));
            set => throw Fail(nameof(CloudSharingEnabled));
        }

        public string? PreferredLocalModel => throw Fail(nameof(PreferredLocalModel));

        public string LocalModelLevel
        {
            get => throw Fail(nameof(LocalModelLevel));
            set => throw Fail(nameof(LocalModelLevel));
        }

        public string? PreferredCloudProvider => throw Fail(nameof(PreferredCloudProvider));

        public int? MonthlyFreeTokenLimit => throw Fail(nameof(MonthlyFreeTokenLimit));

        public int UsedTokensThisMonth => throw Fail(nameof(UsedTokensThisMonth));

        public bool IsQuotaExceeded => throw Fail(nameof(IsQuotaExceeded));

        public void RecordTokenUsage(int tokens) => throw Fail(nameof(RecordTokenUsage));

        public string? GetCloudConfigHash() => throw Fail(nameof(GetCloudConfigHash));

        public IEnumerable<CloudProviderConfig>? GetCloudProvidersConfig() => throw Fail(nameof(GetCloudProvidersConfig));

        public string? GetCloudApiKey() => throw Fail(nameof(GetCloudApiKey));

        public void SetCloudApiKey(string apiKey) => throw Fail(nameof(SetCloudApiKey));
    }

    internal sealed class StubLlmProviderFactory : ILlmProviderFactory
    {
        public ILlmProvider? CreateCloudProvider(CloudProviderConfig config) => null;
    }

    internal sealed class ThrowingLlmProviderFactory : ILlmProviderFactory
    {
        public ILlmProvider? CreateCloudProvider(CloudProviderConfig config)
            => throw new InvalidOperationException("AI provider factory must not be called during sale flow.");
    }

    internal sealed class StubQuotaTracker : IQuotaTracker
    {
        public int RemainingTokens => int.MaxValue;

        public bool IsQuotaExceeded => false;

        public bool RecordUsage(int tokens) => true;

        public bool CanAfford(int tokens) => true;

        public void Reset()
        {
        }
    }

    internal sealed class ThrowingQuotaTracker : IQuotaTracker
    {
        public int RemainingTokens => throw new InvalidOperationException("AI quota must not be touched during sale flow.");

        public bool IsQuotaExceeded => throw new InvalidOperationException("AI quota must not be touched during sale flow.");

        public bool RecordUsage(int tokens) => throw new InvalidOperationException("AI quota must not be touched during sale flow.");

        public bool CanAfford(int tokens) => throw new InvalidOperationException("AI quota must not be touched during sale flow.");

        public void Reset() => throw new InvalidOperationException("AI quota must not be touched during sale flow.");
    }

    internal sealed class StubFreeModelCatalogService : IFreeModelCatalogService
    {
        public FreeModelCatalogSnapshot? Cached => null;

        public Task<FreeModelCatalogSnapshot?> RefreshAsync(CancellationToken ct = default)
            => Task.FromResult<FreeModelCatalogSnapshot?>(null);
    }

    internal sealed class StubDeviceCapabilityEvaluator : IDeviceCapabilityEvaluator
    {
        public Task<DeviceCapabilityAssessment> AssessAsync(CancellationToken ct = default)
            => Task.FromResult(new DeviceCapabilityAssessment(
                DeviceCapabilityTier.Light,
                TotalRamBytes: 8L * 1024 * 1024 * 1024,
                OllamaAvailable: false,
                InternetAvailable: false,
                Reason: "تقييم اصطناعي للاختبار."));

        public void InvalidateCache()
        {
        }
    }

    internal sealed class StubBackupService : IBackupService
    {
        public Task<BackupResult> CreateBackupAsync(CancellationToken ct = default)
            => Task.FromResult(new BackupResult(false, null, "معطل في الاختبار", 0, DateTime.UtcNow));

        public Task<RestoreResult> RestoreAsync(string backupPath, CancellationToken ct = default)
            => Task.FromResult(new RestoreResult(false, "معطل في الاختبار", 0));

        public Task<IReadOnlyList<BackupInfo>> ListBackupsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<BackupInfo>>(Array.Empty<BackupInfo>());

        public Task DeleteBackupAsync(string backupPath, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
