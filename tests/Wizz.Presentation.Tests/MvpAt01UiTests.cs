using System.Net;
using System.Net.Http;
using System.Text;
using AngleSharp.Html.Parser;
using Bunit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Security;
using Wizz.Domain;
using Wizz.Infrastructure.Data;
using Wizz.Presentation.Pages.Settings;

namespace Wizz.Presentation.Tests;

/// <summary>
/// MVP-AT-01: مسار الواجهة الحقيقي لإعداد أول مدير نظام عبر /setup،
/// ثم حفظ إعدادات المتجر وإنشاء مستخدم وصلاحياته من شاشة الإعدادات.
/// </summary>
public sealed class MvpAt01UiTests
{
    [Fact]
    public async Task SettingsDashboard_SaveStoreSettings_PersistsAndAudits_MvpAt01()
    {
        await using var host = await UiTestHost.CreateAsync();
        var store = await host.SeedStoreAsync();
        var admin = await host.SeedUserAsync(UserRole.Admin, "admin.settings");
        host.SignIn(admin);

        var cut = host.Context.Render<SettingsDashboard>();

        Assert.NotNull(cut.Find("#settings-card-store"));
        var storeCard = cut.Find("#settings-card-store");
        var textInputs = storeCard.QuerySelectorAll("input[type=text].form-control").ToList();
        Assert.True(textInputs.Count >= 5, "تتوقع البطاقة خمسة حقول نصية على الأقل (الاسم، الهاتف، العملة، الرقم الضريبي، السجل التجاري).");

        // تُعاد جلب العناصر من الشجرة بعد كل إعادة رسم كي تبقى معرّفات الأحداث صالحة.
        cut.FindAll("#settings-card-store input[type=text].form-control")[0].Change("متجر الواجهة الاصطناعي");
        cut.Find("#settings-card-store textarea").Change("عنوان الواجهة 99");
        cut.FindAll("#settings-card-store input[type=text].form-control")[1].Change("0661234567");
        cut.FindAll("#settings-card-store input[type=text].form-control")[2].Change("DZD");
        cut.FindAll("#settings-card-store input[type=text].form-control")[3].Change("123456789012345");
        cut.FindAll("#settings-card-store input[type=text].form-control")[4].Change("16/00-1234567");

        var numberInputs = cut.FindAll("#settings-card-store input[type=number]").ToList();
        Assert.True(numberInputs.Count >= 2, "تتوقع البطاقة حقلي حدّ فرق الصندوق وحدّ التسوية الصغيرة.");
        numberInputs[0].Change("5");
        cut.FindAll("#settings-card-store input[type=number]")[1].Change("12.5");

        cut.Find("#settings-card-store button.btn-primary").Click();

        var saved = await host.WithDbAsync(db => db.Stores.AsNoTracking().SingleAsync(s => s.Id == store.Id));
        Assert.Equal("متجر الواجهة الاصطناعي", saved.Name);
        Assert.Equal("عنوان الواجهة 99", saved.Address);
        Assert.Equal("0661234567", saved.Phone);
        Assert.Equal("DZD", saved.Currency);
        Assert.Equal("123456789012345", saved.TaxNumber);
        Assert.Equal("16/00-1234567", saved.CommercialRegister);
        Assert.Equal(5m, saved.CashDifferenceTolerance);
        Assert.Equal(12.5m, saved.SmallCashSettlementTolerance);

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.StoreSettingsUpdated)
            .OrderByDescending(a => a.OccurredAtUtc)
            .FirstAsync());
        Assert.Equal(AuditOutcome.Success, audit.Outcome);
        Assert.Equal(admin.Id, audit.UserId);
        Assert.Equal("admin.settings", audit.Username);
        Assert.Contains("متجر الواجهة الاصطناعي", audit.Details ?? string.Empty);
    }

    [Fact]
    public async Task SettingsDashboard_SaveUser_CreatesCashierWithLimitedPermissions_MvpAt01()
    {
        await using var host = await UiTestHost.CreateAsync();
        await host.SeedStoreAsync();
        var admin = await host.SeedUserAsync(UserRole.Admin, "admin.users");
        host.SignIn(admin);

        var cut = host.Context.Render<SettingsDashboard>();

        var usersCard = cut.Find("#settings-card-users");
        Assert.NotNull(usersCard);
        var newUserButton = usersCard.ParentElement!.QuerySelector("button.btn-success");
        Assert.NotNull(newUserButton);
        newUserButton!.Click();

        var modal = cut.Find(".modal");
        var inputs = modal.QuerySelectorAll("input").ToList();
        // اسم المستخدم، كلمة المرور، الاسم الكامل، خانه «نشط».
        Assert.True(inputs.Count >= 4, "تتوقع نافذة المستخدم أربعة حقول إدخال.");
        cut.FindAll(".modal input")[0].Change("cashier.ui");
        cut.Find(".modal input[type=password]").Change("Synthetic123");
        cut.FindAll(".modal input[type=text]")[1].Change("كاشير واجهة اصطناعي");
        cut.Find(".modal select.form-select").Change("Cashier");
        cut.Find(".modal input[type=checkbox]").Change(true);

        cut.Find(".modal .modal-footer button.btn-primary").Click();

        var created = await host.WithDbAsync(db => db.Users.AsNoTracking()
            .SingleAsync(u => u.Username == "cashier.ui"));
        Assert.Equal("كاشير واجهة اصطناعي", created.FullName);
        Assert.Equal(UserRole.Cashier, created.Role);
        Assert.True(created.IsActive);
        Assert.NotEqual("Synthetic123", created.PasswordHash);
        Assert.True(PasswordHasher.Verify("Synthetic123", created.PasswordHash));
        Assert.True(created.HasPermission(Permission.CreateSale));
        Assert.False(created.HasPermission(Permission.ManageUsers));
        Assert.False(created.HasPermission(Permission.ManageStoreSettings));
        Assert.False(created.HasPermission(Permission.BackupRestore));

        var audit = await host.WithDbAsync(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.UserCreated && a.EntityId == created.Id.ToString())
            .SingleAsync());
        Assert.Equal(AuditOutcome.Success, audit.Outcome);
        Assert.Equal(admin.Id, audit.UserId);
        Assert.Equal("admin.users", audit.Username);

        Assert.Null(cut.FindAll(".modal").FirstOrDefault());
        Assert.Contains("cashier.ui", cut.Markup);
    }

    [Fact]
    public async Task SettingsDashboard_CashierCannotEditStoreOrManageUsers_MvpAt01()
    {
        await using var host = await UiTestHost.CreateAsync();
        var store = await host.SeedStoreAsync();
        var originalName = store.Name;
        var cashier = await host.SeedUserAsync(UserRole.Cashier, "cashier.limited");
        host.SignIn(cashier);

        var cut = host.Context.Render<SettingsDashboard>();

        // بطاقة المستخدمين محجوبة فعليًا على مستوى الواجهة.
        Assert.Null(cut.FindAll("#settings-card-users").FirstOrDefault());

        // حتى لو حاول المستخدم استدعاء حفظ إعدادات المتجر، الحراسة الداخلية ترفض وتدوّن المحاولة.
        var storeCard = cut.Find("#settings-card-store");
        storeCard.QuerySelector("button.btn-primary")!.Click();

        var unchanged = await host.WithDbAsync(db => db.Stores.AsNoTracking().SingleAsync(s => s.Id == store.Id));
        Assert.Equal(originalName, unchanged.Name);

        var denial = await host.WithDbAsync(db => db.AuditLogs
            .Where(a => a.Action == AuditAction.PermissionDenied)
            .OrderByDescending(a => a.OccurredAtUtc)
            .FirstAsync());
        Assert.Equal(AuditOutcome.Denied, denial.Outcome);
        Assert.Equal(cashier.Id, denial.UserId);
        Assert.Equal("cashier.limited", denial.Username);
        Assert.Equal("Store", denial.EntityType);
    }

    [Fact]
    public async Task SetupEndpoint_CreatesFirstAdmin_SignsInCookie_AndAudits_MvpAt01()
    {
        await using var fixture = await SetupHttpFixture.CreateAsync();

        var get = await fixture.Client.GetAsync("/setup");
        var getBody = await get.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Contains("setup-username", getBody, StringComparison.Ordinal);
        fixture.RecordCookiesFrom(get);

        var parser = new HtmlParser();
        var document = await parser.ParseDocumentAsync(getBody);
        var form = document.QuerySelector("form");
        Assert.NotNull(form);

        string FieldName(string id)
        {
            var element = document.QuerySelector($"#{id}");
            Assert.NotNull(element);
            var name = element!.GetAttribute("name");
            Assert.False(string.IsNullOrWhiteSpace(name), $"الحقل {id} بلا اسم نموذج.");
            return name!;
        }

        var token = document.QuerySelector("form input[name='__RequestVerificationToken']")?.GetAttribute("value");
        Assert.False(string.IsNullOrWhiteSpace(token));

        var fields = new Dictionary<string, string>
        {
            [FieldName("setup-username")] = "first.admin",
            [FieldName("setup-fullname")] = "المدير الأول الاصطناعي",
            [FieldName("setup-password")] = "Synthetic123",
            [FieldName("setup-confirm")] = "Synthetic123",
            ["__RequestVerificationToken"] = token!,
        };
        var handler = document.QuerySelector("form input[name='_handler']")?.GetAttribute("value");
        if (!string.IsNullOrEmpty(handler))
        {
            fields["_handler"] = handler;
        }

        var cookieHeader = string.Join("; ", fixture.Cookies.Select(c => $"{c.Name}={c.Value}"));
        var post = new HttpRequestMessage(HttpMethod.Post, "/setup")
        {
            Content = new FormUrlEncodedContent(fields),
        };
        if (!string.IsNullOrEmpty(cookieHeader))
        {
            post.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        var response = await fixture.Client.SendAsync(post);
        var responseBody = await response.Content.ReadAsStringAsync();
        if ((int)response.StatusCode is not (302 or 303))
        {
            Assert.Fail($"توقع إعادة توجيه بعد إنشاء المدير، لكن الحالة {(int)response.StatusCode}: {responseBody}");
        }

        Assert.True(response.Headers.Location is not null, "تتوقع ترويسة Location بعد إنشاء المدير.");
        Assert.Equal("/", response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.AbsolutePath
            : response.Headers.Location.OriginalString);

        var setCookies = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.ToList()
            : new List<string>();
        Assert.Contains(setCookies, c => c.Contains("wizz.auth=", StringComparison.Ordinal));
        fixture.RecordCookiesFrom(response);

        var user = await fixture.WithDbAsync(db => db.Users.AsNoTracking()
            .SingleAsync(u => u.Username == "first.admin"));
        Assert.Equal(UserRole.Admin, user.Role);
        Assert.True(user.IsActive);
        Assert.Equal("المدير الأول الاصطناعي", user.FullName);
        Assert.True(PasswordHasher.Verify("Synthetic123", user.PasswordHash));
        Assert.True(user.HasPermission(Permission.ManageUsers));
        Assert.True(user.HasPermission(Permission.ManageStoreSettings));

        var audit = await fixture.WithDbAsync(db => db.AuditLogs.AsNoTracking()
            .SingleAsync(a => a.Action == AuditAction.FirstRunSetup));
        Assert.Equal(AuditOutcome.Success, audit.Outcome);
        Assert.Equal(user.Id, audit.UserId);
        Assert.Equal("first.admin", audit.Username);

        // بعد وجود مدير نشط، صفحة الإعداد الأول تعيد التوجيه إلى تسجيل الدخول.
        var secondGet = await fixture.Client.GetAsync("/setup");
        Assert.True((int)secondGet.StatusCode is 302 or 303);

        // كلمة المرور المخزنة ليست نصًا صريحًا.
        await using var dbStream = new FileStream(
            fixture.DbPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var dbCopy = new MemoryStream();
        await dbStream.CopyToAsync(dbCopy);
        var rawText = Encoding.UTF8.GetString(dbCopy.ToArray());
        Assert.DoesNotContain("Synthetic123", rawText, StringComparison.Ordinal);
    }

    private sealed class SetupHttpFixture : IAsyncDisposable
    {
        private readonly Dictionary<string, string?> _previousEnvironment = new();
        private readonly string _rootDir;
        private readonly WizzSetupWebFactory _factory;
        private bool _disposed;

        private SetupHttpFixture(string rootDir)
        {
            _rootDir = rootDir;
            DbPath = Path.Combine(rootDir, "setup-test.db");
            _factory = new WizzSetupWebFactory();
        }

        public string DbPath { get; }

        public HttpClient Client { get; private set; } = null!;

        public List<CookieValue> Cookies { get; } = new();

        public void RecordCookiesFrom(HttpResponseMessage response)
        {
            foreach (var cookie in ParseSetCookies(response))
            {
                Cookies.RemoveAll(c => string.Equals(c.Name, cookie.Name, StringComparison.OrdinalIgnoreCase));
                Cookies.Add(cookie);
            }
        }

        public static async Task<SetupHttpFixture> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "wizz-setup-http-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var fixture = new SetupHttpFixture(root);
            fixture.SetEnvironment("ConnectionStrings__DefaultConnection", $"Data Source={fixture.DbPath}");
            fixture.SetEnvironment("WIZZ_AI_SETTINGS_PATH", Path.Combine(root, "ai-settings.json"));
            fixture.SetEnvironment("WIZZ_MODULE_SETTINGS_PATH", Path.Combine(root, "modules.json"));
            fixture.SetEnvironment("WIZZ_OCR_ALIAS_PATH", Path.Combine(root, "ocr-aliases.json"));
            fixture.SetEnvironment("ReceiptPrinter__ArchiveDirectory", Path.Combine(root, "receipts"));

            fixture.Client = fixture._factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            });

            await Task.CompletedTask;
            return fixture;
        }

        private void SetEnvironment(string name, string value)
        {
            _previousEnvironment[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public async Task<T> WithDbAsync<T>(Func<WizzDbContext, Task<T>> action)
        {
            var options = new DbContextOptionsBuilder<WizzDbContext>()
                .UseSqlite($"Data Source={DbPath}")
                .Options;
            await using var db = new WizzDbContext(options);
            return await action(db);
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Client.Dispose();
            await _factory.DisposeAsync();
            foreach (var entry in _previousEnvironment)
            {
                Environment.SetEnvironmentVariable(entry.Key, entry.Value);
            }

            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(_rootDir))
                {
                    Directory.Delete(_rootDir, recursive: true);
                }
            }
            catch
            {
                // تنظيف مؤقت فقط.
            }
        }

        private static IEnumerable<CookieValue> ParseSetCookies(HttpResponseMessage response)
        {
            if (!response.Headers.TryGetValues("Set-Cookie", out var values))
            {
                return Array.Empty<CookieValue>();
            }

            var result = new List<CookieValue>();
            foreach (var header in values)
            {
                var pair = header.Split(';', 2)[0];
                var index = pair.IndexOf('=');
                if (index <= 0)
                {
                    continue;
                }

                result.Add(new CookieValue(pair[..index].Trim(), pair[(index + 1)..].Trim()));
            }

            return result;
        }
    }

    private sealed record CookieValue(string Name, string Value);

    private sealed class WizzSetupWebFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");

            // لا تفتح مستمع باركود حقيقيًا على منفذ ثابت أثناء الاختبار.
            builder.UseSetting("Scanner:TcpPort", "0");
        }
    }
}
