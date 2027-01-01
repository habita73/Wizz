using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Abstractions;
using Wizz.Application.AI;
using Wizz.Application.AI.Memory;
using Wizz.Application.AI.Routing;
using Wizz.Application.Security;
using Wizz.Application.UseCases.Backup;
using Wizz.Application.UseCases.Products;
using Wizz.Application.UseCases.Receipt;
using Wizz.Application.UseCases.Sales;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Application.UseCases.Store;
using Wizz.Domain;
using Wizz.Infrastructure.Data;
using Wizz.Infrastructure.Extensions;
using Wizz.Presentation.Components;
using Wizz.Presentation.Security;
using Wizz.Presentation.Services;

// وضع «--window»: نافذة تطبيق مستقلة على الكمبيوتر عبر WebView2، مع سقوط تلقائي إلى المتصفح
// إن لم يكن المحرك متاحًا. لا يُمرَّر هذا الخيار إلى إعدادات الخادم.
// افتراضيًا يفتح التطبيق نافذته (WebView2) حتى عند تشغيل الملف التنفيذي مباشرة؛
// --no-window يجعله خادمًا فقط بلا نافذة.
var windowMode = !args.Any(a => string.Equals(a, "--no-window", StringComparison.OrdinalIgnoreCase));
var hostArgs = args.Where(a => !string.Equals(a, "--window", StringComparison.OrdinalIgnoreCase)
    && !string.Equals(a, "--no-window", StringComparison.OrdinalIgnoreCase)).ToArray();
var builder = WebApplication.CreateBuilder(hostArgs);

// يضمن خدمة ملفات wwwroot (التنسيق والسكربتات) أيضًا عند تشغيل الملف التنفيذي
// مباشرة من مجلد البناء بدل `dotnet run`، فلا تظهر الصفحة بلا تنسيق.
builder.WebHost.UseStaticWebAssets();

// ---------------------------------------------------------------------------
// الخدمات الأساسية
// ---------------------------------------------------------------------------
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ---------------------------------------------------------------------------
// المصادقة والتفويض — كوكي آمن + سياسات صلاحيات مشتقة من مصفوفة الأدوار
// ---------------------------------------------------------------------------
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAntiforgery();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "wizz.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.LoginPath = AuthRoutes.Login;
        options.AccessDeniedPath = AuthRoutes.AccessDenied;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        // إبطال الجلسة فورًا عند تغيير كلمة المرور أو الدور أو تعطيل الحساب.
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var principal = context.Principal;
                var idValue = principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                var stamp = principal?.FindFirst(UserClaimsFactory.SecurityStampClaimType)?.Value;

                if (!Guid.TryParse(idValue, out var userId) || string.IsNullOrEmpty(stamp))
                {
                    context.RejectPrincipal();
                    return;
                }

                var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
                var user = await users.GetByIdAsync(userId, context.HttpContext.RequestAborted);

                if (user is null || !user.IsActive || !string.Equals(user.SecurityStamp, stamp, StringComparison.Ordinal))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
            },
        };
    });

builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Enum.GetValues<Permission>())
    {
        options.AddPolicy(PermissionPolicy.For(permission), policy =>
            policy.RequireClaim(PermissionPolicy.ClaimType, permission.ToString()));
    }

    options.AddPolicy("Role:Admin", policy => policy.RequireRole(nameof(UserRole.Admin)));
});

builder.Services.AddSingleton<LoginAttemptTracker>();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<SafeAudit>();
builder.Services.AddHttpContextAccessor();

builder.Services.AddWizzInfrastructure(
    connectionString: builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=wizz.db",
    ollamaBaseUrl: builder.Configuration["Ollama:BaseUrl"] ?? "http://localhost:11434",
    ollamaModel: builder.Configuration["Ollama:Model"] ?? "qwen2.5:1.5b",
    configuration: builder.Configuration);

// حالات الاستخدام (Application layer)
builder.Services.AddScoped<CreateSaleUseCase>();
builder.Services.AddScoped<GetSaleUseCase>();
builder.Services.AddScoped<CancelSaleUseCase>();
builder.Services.AddScoped<ModifySaleUseCase>();
builder.Services.AddScoped<RecordDebtPaymentUseCase>();
builder.Services.AddScoped<OpenShiftUseCase>();
builder.Services.AddScoped<CloseShiftUseCase>();
builder.Services.AddScoped<GetOpenShiftUseCase>();
builder.Services.AddScoped<RecordCashMovementUseCase>();
builder.Services.AddScoped<GetShiftCashSummaryUseCase>();
builder.Services.AddScoped<GetCashReportUseCase>();
builder.Services.AddScoped<GuardianAlertService>();
builder.Services.AddScoped<CustomerMemoryService>();
builder.Services.AddScoped<SupplierWasteMemoryService>();
builder.Services.AddScoped<CreateProductUseCase>();
builder.Services.AddScoped<GetProductUseCase>();
builder.Services.AddScoped<UpdateProductUseCase>();
builder.Services.AddScoped<AdjustStockUseCase>();
builder.Services.AddScoped<DeleteProductUseCase>();
builder.Services.AddScoped<RecordWasteUseCase>();
builder.Services.AddScoped<CreateSalesReturnUseCase>();
builder.Services.AddScoped<CreatePurchaseUseCase>();
builder.Services.AddScoped<VoidPurchaseUseCase>();
builder.Services.AddScoped<GetPurchasesUseCase>();
builder.Services.AddScoped<GetPurchaseReportUseCase>();
builder.Services.AddScoped<Wizz.Application.UseCases.Reports.GetProfitLossReportUseCase>();
builder.Services.AddScoped<Wizz.Application.Reports.ReportExportService>();
builder.Services.AddScoped<GetStockCardUseCase>();
builder.Services.AddScoped<MigrateStockMovementsUseCase>();
builder.Services.AddScoped<SearchProductsUseCase>();
builder.Services.AddScoped<InitializeStoreUseCase>();
builder.Services.AddScoped<GetStoreSettingsUseCase>();
builder.Services.AddScoped<GenerateReceiptUseCase>();
builder.Services.AddScoped<GenerateSalesReturnReceiptUseCase>();
builder.Services.AddScoped<Wizz.Application.Receipts.ThermalReceiptService>();

// إعدادات قارئ الباركود المحلية (ملف JSON بجانب إعدادات المستخدم) ثم قارئ COM/TCP.
// القارئ لا يفتح قناة إلا إذا سمحت الإعدادات بذلك وكان هناك منفذ COM أو TCP مضبوط.
builder.Services.AddSingleton<Wizz.Presentation.Services.BarcodeReaderSettingsStore>();
// إعدادات الاتصال بالشبكة المحلية (ملف JSON محلي). الافتراضي: محلي فقط على 127.0.0.1:5183.
var networkSettingsStore = new Wizz.Presentation.Services.NetworkAccessSettingsStore(builder.Configuration);
builder.Services.AddSingleton(networkSettingsStore);
builder.Services.AddSingleton<Wizz.Presentation.Services.SerialBarcodeScanner>();
builder.Services.AddSingleton<Wizz.Presentation.Services.ISerialBarcodeScanner>(
    sp => sp.GetRequiredService<Wizz.Presentation.Services.SerialBarcodeScanner>());
builder.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(
    sp => sp.GetRequiredService<Wizz.Presentation.Services.SerialBarcodeScanner>());

// الطباعة المباشرة: طابور Windows (نص UTF-8 أو أوامر TSPL-EZ)، مع أرشفة النسخ.
builder.Services.AddSingleton<WindowsPrinterEnumerator>();
builder.Services.AddScoped<DirectReceiptPrinter>();
builder.Services.AddScoped<ReceiptBrowserPrinter>();
builder.Services.AddScoped<ReportPdfService>();
builder.Services.AddScoped<BackupDatabaseUseCase>();
builder.Services.AddScoped<RestoreDatabaseUseCase>();
builder.Services.AddHttpClient<Wizz.Application.AI.Tools.IWebSearch, Wizz.Infrastructure.AI.WebSearchService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WizzPOS/1.0 (+https://github.com/habita73/wizz)");
});

// كتالوج النماذج المجانية: GET عام للبيانات الوصفية فقط، بلا مفتاح أو سؤال أو صورة.
// يُحفظ في ملف محلي بتوقيت قراءته، ولا يُطبِّق أي نموذج تلقائيًا. عامل الخلفية مغلق
// حتى يفعّله المستخدم، ويكتفي بقراءة الكتالوج على فترات متباعدة عند تفعيله.
builder.Services.AddHttpClient("FreeModelCatalog", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WizzPOS/1.0 (+https://github.com/habita73/wizz)");
});
builder.Services.AddSingleton<Wizz.Application.AI.IFreeModelCatalogService>(sp =>
    new Wizz.Infrastructure.AI.FreeModelCatalogService(
        sp.GetRequiredService<IHttpClientFactory>().CreateClient("FreeModelCatalog"),
        sp.GetRequiredService<IConfiguration>(),
        sp.GetService<ILogger<Wizz.Infrastructure.AI.FreeModelCatalogService>>()));
builder.Services.AddHostedService<Wizz.Presentation.Services.FreeModelCatalogBackgroundService>();

builder.Services.AddScoped<BuiltInAssistant>(sp => new BuiltInAssistant(
    sp.GetRequiredService<ISaleRepository>(),
    sp.GetRequiredService<IProductRepository>(),
    sp.GetRequiredService<IStoreRepository>(),
    Wizz.Application.AI.Tools.BuiltInToolRegistry.CreateDefault(
        webSearch: sp.GetRequiredService<Wizz.Application.AI.Tools.IWebSearch>(),
        internetAllowed: () => sp.GetRequiredService<UserPreferenceStore>().AllowInternetAccess),
    sp.GetRequiredService<IConversationMemory>(),
    sp.GetRequiredService<UserPreferenceStore>()));
builder.Services.AddScoped<QueryAiUseCase>();
// طبقة إدخال ناتج التعرّف — محلية بالكامل، للعرض فقط، ولا تمرّ عبر موجه النماذج
builder.Services.AddScoped<Wizz.Application.AI.Perception.DocumentCaptureService>();
// قارئ نصوص الصور وحدة اختيارية: لا يُنشأ محرك التعرّف إلا إذا كانت الوحدة مفعّلة.
// قرة Windows هي الأساس لأنها أدق على صور الوصول، والمضمّن بديل أخير حين لا تتوفر لغتها.
// اختيار القارئ للمقارنة اليدوية لا يغيّر هذا الافتراضي، ولا يضيف أي مسار سحابي.
builder.Services.AddScoped<Wizz.Application.AI.Perception.IOcrReaderSelection,
    Wizz.Application.AI.Perception.OcrReaderSelection>();
builder.Services.AddScoped<Wizz.Application.AI.Perception.IOcrTextReader>(sp =>
{
    var selection = sp.GetRequiredService<Wizz.Application.AI.Perception.IOcrReaderSelection>();
    return new Wizz.Application.AI.Perception.GatedOcrTextReader(
        sp.GetRequiredService<IModuleGate>(),
        Wizz.Application.Modules.DocumentReaderModule.Id,
        () =>
        {
            var windows = new Wizz.Presentation.Services.WindowsOcrTextReader();
            var rapid = new Wizz.Presentation.Services.RapidOcrArabicTextReader();
            return new Wizz.Application.AI.Perception.SelectableOcrTextReader(
                selection,
                new Wizz.Application.AI.Perception.CompositeOcrTextReader(windows, rapid),
                windows,
                rapid);
        });
});
builder.Services.AddScoped<Wizz.Application.AI.Perception.OcrDocumentCaptureService>();
// استخراج النص من صورة الورقة عبر نموذج — إجراء رفاهي لا يُستدعى إلا بضغط المستخدم في كل مرة.
// المسار المحلي عبر Ollama لا يُرسل الصورة للخارج؛ المسار السحابي محصور بالنماذج المجانية
// وبمفتاحي السحابة والتشارك، ولا يُبنى أي طلب قبل تحقيقها. لا كتابة في قاعدة البيانات.
// مهلة العميل نفسها معطَّلة عمدًا: مُستخرِج النص يضبط مهلة كل طلب عبر CancellationToken،
// فلو بقيت مهلة HttpClient الافتراضية (100 ثانية) لسبقتها وألغت الطلب قبل اكتماله.
builder.Services.AddHttpClient("ModelExtraction", client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
    client.DefaultRequestHeaders.UserAgent.ParseAdd("WizzPOS/1.0 (+https://github.com/habita73/wizz)");
});
builder.Services.AddScoped<Wizz.Application.AI.Perception.IModelDocumentExtractor>(sp =>
    new Wizz.Infrastructure.AI.Perception.ModelDocumentExtractor(
        sp.GetRequiredService<IAiSettingsProvider>(),
        sp.GetRequiredService<IConfiguration>(),
        sp.GetRequiredService<IHttpClientFactory>().CreateClient("ModelExtraction"),
        sp.GetService<ILogger<Wizz.Infrastructure.AI.Perception.ModelDocumentExtractor>>()));
// تسليم نص القراءة إلى شاشة البيع أو الشراء كمسودة غير محفوظة — داخل الجلسة فقط، بلا كتابة أو توزيع آلي.
builder.Services.AddScoped<Wizz.Application.AI.Perception.OcrDraftHandoff>();
// تعلّم مرادفات الأسماء من تأكيدات المستخدم فقط: ملف محلي بلا قاعدة بيانات ولا إرسال، قابل للحذف.
builder.Services.AddSingleton<Wizz.Application.AI.Perception.IOcrAliasStore,
    Wizz.Infrastructure.AI.Perception.OcrAliasStore>();
// عينات تقييم اصطناعية محلية وقياس للدقة؛ لا تدريب نموذج ولا كتابة في قاعدة البيانات.
builder.Services.AddSingleton<Wizz.Application.AI.Perception.IOcrEvaluationSampleStore,
    Wizz.Infrastructure.AI.Perception.OcrEvaluationSampleStore>();
builder.Services.AddScoped<Wizz.Application.AI.Perception.IOcrEvaluationService,
    Wizz.Application.AI.Perception.OcrEvaluationService>();
// تحسين الصورة اختياري داخل الجهاز؛ لا يُستدعى إلا إن فعّله المستخدم في شاشة القراءة.
builder.Services.AddScoped<Wizz.Application.AI.Perception.IImageEnhancer,
    Wizz.Presentation.Services.OpenCvImageEnhancer>();
// مساعدة اختيارية لتصحيح النص المستخرج: لا تُستدعى إلا بضغط المستخدم، وتستخدم الموفر المحلي فقط،
// بلا تنزيل نموذج ولا إرسال للخارج ولا كتابة في قاعدة البيانات.
builder.Services.AddScoped<Wizz.Application.AI.Perception.OcrTextAssistService>(sp =>
    new Wizz.Application.AI.Perception.OcrTextAssistService(
        sp.GetRequiredKeyedService<Wizz.Application.Abstractions.ILlmProvider>("local")));
builder.Services.AddScoped<Wizz.Presentation.Pages.AI.AiHistoryStore>();

// ذاكرة المحادثة والتفضيلات (لكل جلسة Blazor) — تُحفظ في localStorage عبر AiMemoryStore
builder.Services.AddScoped<IConversationMemory, ConversationMemory>();
builder.Services.AddScoped<UserPreferenceStore>();
builder.Services.AddScoped<Wizz.Presentation.Pages.AI.AiMemoryStore>();

// أولوية المسارات التلقائية وسجل القرارات (لكل جلسة Blazor) — تُحفظ في localStorage
builder.Services.AddScoped(_ => AutoRoutePriority.Default);
builder.Services.AddScoped<Wizz.Application.AI.Routing.RouteDecisionLog>();
builder.Services.AddScoped<Wizz.Presentation.Pages.AI.AiRoutePriorityStore>();

// عناوين الاستماع: إذا لم يحدد المستخدم --urls صراحةً، تُقرأ من إعدادات الشبكة المحلية.
// (مع --urls مثل نسخ الاختبار أو المراجعة نترك القرار لسطر الأوامر.)
var hasExplicitUrls = hostArgs.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase))
    || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS"));
if (!hasExplicitUrls)
{
    builder.WebHost.UseUrls(networkSettingsStore.Current.EffectiveUrl);
}

var app = builder.Build();

// ---------------------------------------------------------------------------
// خط معالجة الطلبات
// ---------------------------------------------------------------------------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// الثقافة العربية والاتجاه من اليمين إلى اليسار
var arabicCulture = new CultureInfo("ar-DZ");
CultureInfo.DefaultThreadCurrentCulture = arabicCulture;
CultureInfo.DefaultThreadCurrentUICulture = arabicCulture;

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(arabicCulture),
    SupportedCultures = new[] { arabicCulture },
    SupportedUICultures = new[] { arabicCulture },
});

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.UseStaticFiles();
app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// تسجيل الخروج عبر POST. تعطيل التحقق من رمز مكافحة التزوير مقصود:
// تسجيل الخروج لا يغيّر بيانات، وأي طلب له يقتصر على إنهاء جلسة صاحب المتصفح.
app.MapPost(AuthRoutes.Logout, async (HttpContext context, SafeAudit audit) =>
{
    var idValue = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    var username = context.User.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value;
    Guid? userId = Guid.TryParse(idValue, out var parsed) ? parsed : null;

    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    await audit.LogAsync(new AuditEntry(
        AuditAction.Logout,
        AuditOutcome.Success,
        userId,
        username,
        "User",
        userId?.ToString(),
        "تسجيل خروج",
        context.Connection.RemoteIpAddress?.ToString()));

    return Results.Redirect(AuthRoutes.Login);
}).DisableAntiforgery().RequireAuthorization();

// ---------------------------------------------------------------------------
// تهيئة قاعدة البيانات والبيانات الأولية
// ---------------------------------------------------------------------------
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<WizzDbContext>();
    if (db.Database.IsRelational())
    {
        await db.Database.MigrateAsync();
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }

    await SeedAsync(scope.ServiceProvider);
}

if (windowMode)
{
    await RunDesktopShellAsync(app, networkSettingsStore.Current.LocalUrl);
    return;
}

await app.RunAsync();

// ---------------------------------------------------------------------------
// نافذة التطبيق الاختيارية (الكمبيوتر): تبدأ الخادم المحلي ثم تعرض النافذة.
// تُغلق النافذة فتُنهى الخدمة مع انتهاء العملية، أو يسقط إلى المتصفح الافتراضي
// إن لم يتوفر محرك العرض مع إبقاء الخادم يعمل كالمعتاد.
// ---------------------------------------------------------------------------
static async Task RunDesktopShellAsync(WebApplication app, string preferredLocalUrl)
{
    await app.StartAsync();

    var url = preferredLocalUrl;

    if (DesktopShell.TryRun(url))
    {
        await app.StopAsync();
        return;
    }

    try
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    catch
    {
        // تعذّر فتح المتصفح الافتراضي؛ يبقى الخادم قائمًا حتى الإيقاف اليدوي.
    }

    await app.WaitForShutdownAsync();
}

// ---------------------------------------------------------------------------
// البيانات الأولية — بيانات اصطناعية للتجربة فقط
// ---------------------------------------------------------------------------
static async Task SeedAsync(IServiceProvider services)
{
    var storeRepo = services.GetRequiredService<IStoreRepository>();
    var userRepo = services.GetRequiredService<IUserRepository>();
    var productRepo = services.GetRequiredService<IProductRepository>();
    var unitOfWork = services.GetRequiredService<IUnitOfWork>();
    var audit = services.GetRequiredService<IAuditLogger>();

    if (!await storeRepo.ExistsAsync())
    {
        await storeRepo.AddAsync(new Store(
            name: "متجر Wizz التجريبي",
            address: "الجزائر العاصمة",
            phone: "+213 21 00 00 00",
            taxNumber: "000000000000000",
            commercialRegister: "00/00-0000000",
            allowCreditSales: true));
        await unitOfWork.SaveChangesAsync();
    }

    // إزالة بيانات الدخول الثابتة القديمة: أي حساب ما زال يستخدم كلمة المرور
    // التجريبية المعروفة يُعطَّل فورًا، وتُطلب إعادة الإعداد الآمن من /setup.
    foreach (var user in await userRepo.GetAllAsync())
    {
        if (!user.IsActive) continue;

        var usesKnownDefault =
            (string.Equals(user.Username, "admin", StringComparison.OrdinalIgnoreCase)
                && PasswordHasher.Verify("Admin@123", user.PasswordHash))
            || (string.Equals(user.Username, "cashier", StringComparison.OrdinalIgnoreCase)
                && PasswordHasher.Verify("Cashier@123", user.PasswordHash));

        if (!usesKnownDefault) continue;

        user.Deactivate();
        userRepo.Update(user);
        await unitOfWork.SaveChangesAsync();
        await audit.LogAsync(new AuditEntry(
            AuditAction.DefaultCredentialDisabled,
            AuditOutcome.Success,
            user.Id,
            user.Username,
            "User",
            user.Id.ToString(),
            "تعطيل حساب كان يستخدم كلمة مرور تجريبية معروفة"));
    }

    if (await productRepo.CountAsync() > 0)
    {
        // إضافة المنتجات الجديدة فقط (لا تكرار): المطابقة بالباركود.
        await AddMissingDemoProductsAsync(productRepo, unitOfWork);
        return;
    }

    await AddMissingDemoProductsAsync(productRepo, unitOfWork);
}

// ---------------------------------------------------------------------------
// كتالوج تجريبي: أسماء وأوصاف متشابهة عمداً لاختبار البحث والتمييز (35 منتجاً)
// ---------------------------------------------------------------------------
static async Task AddMissingDemoProductsAsync(IProductRepository productRepo, IUnitOfWork unitOfWork)
{
    var existing = (await productRepo.GetAllAsync())
        .Select(p => p.Barcode)
        .Where(b => !string.IsNullOrWhiteSpace(b))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    foreach (var d in DemoProductCatalog.All)
    {
        if (existing.Contains(d.Barcode))
        {
            continue;
        }

        var product = new Product(d.Name, d.Retail, d.Wholesale, d.IsService, d.Barcode, d.Description);
        foreach (var unit in d.Units)
        {
            product.AddUnit(unit.Name, unit.Symbol, unit.Quantity);
        }

        await productRepo.AddAsync(product);
    }

    await unitOfWork.SaveChangesAsync();
}

/// <summary>بيانات الكتالوج التجريبي (بيانات اصطناعية).</summary>
internal static class DemoProductCatalog
{
    /// <summary>أسماء وأوصاف متشابهة مقصودة: «حليب كامل الدسم» عدة أحجام، «تفاح» بألوان، «خبز» أنواع…</summary>
    public static readonly (string Name, decimal Retail, decimal Wholesale, bool IsService, string Barcode, string Description, (string Name, string Symbol, decimal Quantity)[] Units)[] All =
    {
        ("تفاح أحمر", 150.00m, 120.00m, false, "FRUIT-001", "تفاح أحمر طازج", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 10m) }),
        ("تفاح أخضر", 165.00m, 135.00m, false, "FRUIT-002", "تفاح أخضر طازج", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 10m) }),
        ("تفاح أصفر", 160.00m, 130.00m, false, "FRUIT-003", "تفاح أصفر طازج", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 10m) }),
        ("موز", 240.00m, 200.00m, false, "FRUIT-004", "موز طازج", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 15m) }),
        ("برتقال", 110.00m, 90.00m, false, "FRUIT-005", "برتقال طازج", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 20m) }),
        ("ليمون", 130.00m, 110.00m, false, "FRUIT-006", "ليمون طازج", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 10m) }),
        ("عنب أسود", 320.00m, 280.00m, false, "FRUIT-007", "عنب أسود بدون بذور", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 8m) }),
        ("عنب أبيض", 300.00m, 260.00m, false, "FRUIT-008", "عنب أبيض بدون بذور", new[] { ("كيلوغرام", "كجم", 1m), ("صندوق", "صندوق", 8m) }),

        ("حليب كامل الدسم", 120.00m, 100.00m, false, "DAIRY-001", "حليب كامل الدسم طازج 1 لتر", new[] { ("لتر", "لتر", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("حليب كامل الدسم 500 مل", 65.00m, 55.00m, false, "DAIRY-002", "حليب كامل الدسم طازج 500 مل", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 24m) }),
        ("حليب نصف الدسم", 115.00m, 98.00m, false, "DAIRY-003", "حليب نصف الدسم طازج 1 لتر", new[] { ("لتر", "لتر", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("حليب خالي الدسم", 125.00m, 105.00m, false, "DAIRY-004", "حليب خالي الدسم طازج 1 لتر", new[] { ("لتر", "لتر", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("حليب بودرة", 380.00m, 340.00m, false, "DAIRY-005", "حليب بودرة 400 غ", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("حليب مكثف محلى", 210.00m, 190.00m, false, "DAIRY-006", "حليب مكثف محلى 397 غ", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 24m) }),
        ("لبن طازج", 90.00m, 75.00m, false, "DAIRY-007", "لبن طازج 1 لتر", new[] { ("لتر", "لتر", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("رايب", 70.00m, 60.00m, false, "DAIRY-008", "رايب 500 مل", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("جبن مثلثات", 320.00m, 290.00m, false, "DAIRY-009", "جبن مثلثات 8 قطع", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("جبن مبشور", 260.00m, 230.00m, false, "DAIRY-010", "جبن مبشور 200 غ", new[] { ("كيس", "كيس", 1m), ("كرتونة", "كرتونة", 20m) }),
        ("زبدة", 450.00m, 410.00m, false, "DAIRY-011", "زبدة طبيعية 250 غ", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 20m) }),
        ("ياغورت فراولة", 45.00m, 38.00m, false, "DAIRY-012", "ياغورت بنكهة الفراولة", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 24m) }),
        ("ياغورت طبيعي", 40.00m, 34.00m, false, "DAIRY-013", "ياغورت طبيعي بدون سكر", new[] { ("علبة", "علبة", 1m), ("كرتونة", "كرتونة", 24m) }),

        ("خبز أبيض", 30.00m, 25.00m, false, "BAKERY-001", "خبز أبيض طازج يومي", new[] { ("رغيف", "رغيف", 1m), ("كيس", "كيس", 10m) }),
        ("خبز كامل", 35.00m, 28.00m, false, "BAKERY-002", "خبز كامل طازج يومي", new[] { ("رغيف", "رغيف", 1m), ("كيس", "كيس", 10m) }),
        ("خبز صغير (باغيت)", 25.00m, 20.00m, false, "BAKERY-003", "خبز صغير طازج يومي", new[] { ("قطعة", "قطعة", 1m), ("كيس", "كيس", 20m) }),
        ("كرواسون", 60.00m, 50.00m, false, "BAKERY-004", "كرواسون بالزبدة", new[] { ("قطعة", "قطعة", 1m), ("علبة", "علبة", 6m) }),

        ("سميد", 95.00m, 80.00m, false, "GROCERY-001", "سميد متوسط 1 كجم", new[] { ("كيس", "كيس", 1m), ("شوال", "شوال", 25m) }),
        ("دقيق أبيض", 90.00m, 75.00m, false, "GROCERY-002", "دقيق أبيض 1 كجم", new[] { ("كيس", "كيس", 1m), ("شوال", "شوال", 25m) }),
        ("أرز", 180.00m, 160.00m, false, "GROCERY-003", "أرز أبيض 1 كجم", new[] { ("كيس", "كيس", 1m), ("شوال", "شوال", 25m) }),
        ("سكر أبيض", 130.00m, 115.00m, false, "GROCERY-004", "سكر أبيض 1 كجم", new[] { ("كيس", "كيس", 1m), ("شوال", "شوال", 50m) }),
        ("زيت زيتون", 1200.00m, 1050.00m, false, "GROCERY-005", "زيت زيتون بكر 1 لتر", new[] { ("قارورة", "قارورة", 1m), ("كرتونة", "كرتونة", 12m) }),
        ("زيت مازولا", 850.00m, 780.00m, false, "GROCERY-006", "زيت مازولا 5 لتر", new[] { ("قارورة", "قارورة", 1m), ("كرتونة", "كرتونة", 4m) }),

        ("ماء معدني", 20.00m, 15.00m, false, "WATER-001", "ماء معدني طبيعي 1.5 لتر", new[] { ("قارورة", "قارورة", 1m), ("صندوق", "صندوق", 12m) }),
        ("ماء معدني 0.5 لتر", 15.00m, 11.00m, false, "WATER-002", "ماء معدني طبيعي 0.5 لتر", new[] { ("قارورة", "قارورة", 1m), ("صندوق", "صندوق", 24m) }),

        ("قهوة مطحونة", 420.00m, 380.00m, false, "BEV-001", "قهوة مطحونة 250 غ", new[] { ("كيس", "كيس", 1m), ("كرتونة", "كرتونة", 12m) }),

        ("خدمة توصيل", 200.00m, 150.00m, true, "SVC-001", "توصيل إلى المنازل", new[] { ("طلب", "طلب", 1m) }),
    };
}

/// <summary>نقطة دخول الاختبارات التكاملية للواجهة عبر <c>WebApplicationFactory</c>.</summary>
public partial class Program
{
}
