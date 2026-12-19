using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Abstractions;
using Wizz.Application.DTOs;
using Wizz.Application.Modules;
using Wizz.Application.Security;
using Wizz.Application.UseCases.Modules;
using Wizz.Application.UseCases.Products;
using Wizz.Application.UseCases.Sales;
using Wizz.Application.UseCases.Store;
using Wizz.Domain;
using Wizz.Infrastructure.Data;
using Wizz.Infrastructure.Repositories;

namespace Wizz.Integration.Tests;

/// <summary>
/// أدلة آلية لمعايير قبول MVP التي كانت دون دليل مباشر:
/// منع تكرار الباركود عند الإنشاء والتعديل، واستمرار البيع المحلي بلا اشتراك ساري.
/// اختبارات على SQLite داخل الذاكرة ببيانات اصطناعية فقط.
/// </summary>
public sealed class MvpAcceptanceEvidenceTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private WizzDbContext _db = null!;
    private UnitOfWork _unitOfWork = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<WizzDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new WizzDbContext(options);
        await _db.Database.EnsureCreatedAsync();
        _unitOfWork = new UnitOfWork(_db);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task CreateProduct_DuplicateBarcode_IsRejected()
    {
        await SeedStoreAsync();

        var create = new CreateProductUseCase(_unitOfWork);
        var first = await create.ExecuteAsync(NewProduct("منتج أول", "DUP-001"));
        Assert.True(first.IsSuccess, Describe(first));

        var second = await create.ExecuteAsync(NewProduct("منتج ثانٍ", "DUP-001"));

        Assert.True(second.IsFailure);
        Assert.Contains(second.Errors, e => e.Contains("باركود", StringComparison.Ordinal));
        Assert.Equal(1, await _db.Products.CountAsync());
    }

    [Fact]
    public async Task UpdateProduct_ToBarcodeOfAnotherProduct_IsRejected()
    {
        await SeedStoreAsync();

        var create = new CreateProductUseCase(_unitOfWork);
        var first = await create.ExecuteAsync(NewProduct("منتج أول", "BC-A"));
        var second = await create.ExecuteAsync(NewProduct("منتج ثانٍ", "BC-B"));
        Assert.True(first.IsSuccess, Describe(first));
        Assert.True(second.IsSuccess, Describe(second));

        var update = new UpdateProductUseCase(_unitOfWork);
        var result = await update.ExecuteAsync(
            first.Value.Id,
            new ProductInputDto("منتج أول", 150m, 120m, false, "BC-B", null, null));

        Assert.True(result.IsFailure);
        Assert.Contains(result.Errors, e => e.Contains("باركود", StringComparison.Ordinal));

        var stored = await _db.Products.SingleAsync(p => p.Id == first.Value.Id);
        Assert.Equal("BC-A", stored.Barcode);
    }

    [Fact]
    public async Task UpdateProduct_KeepingItsOwnBarcode_Succeeds()
    {
        await SeedStoreAsync();

        var created = await new CreateProductUseCase(_unitOfWork)
            .ExecuteAsync(NewProduct("منتج أول", "SAME-001"));
        Assert.True(created.IsSuccess, Describe(created));

        var result = await new UpdateProductUseCase(_unitOfWork).ExecuteAsync(
            created.Value.Id,
            new ProductInputDto("منتج أول - معدل", 175m, 130m, false, "SAME-001", "وصف جديد", null));

        Assert.True(result.IsSuccess, Describe(result));
        Assert.Equal("SAME-001", result.Value.Barcode);
        Assert.Equal(175m, result.Value.RetailPrice);
    }

    [Fact]
    public async Task ProductsWithoutBarcode_CanBeCreatedRepeatedly()
    {
        await SeedStoreAsync();

        var create = new CreateProductUseCase(_unitOfWork);
        var first = await create.ExecuteAsync(NewProduct("خدمة أولى", null));
        var second = await create.ExecuteAsync(NewProduct("خدمة ثانية", null));

        Assert.True(first.IsSuccess, Describe(first));
        Assert.True(second.IsSuccess, Describe(second));
        Assert.Equal(2, await _db.Products.CountAsync());
    }

    [Fact]
    public async Task LocalSale_WithExpiredSubscription_StillSucceeds()
    {
        var store = await SeedStoreAsync();
        var product = await SeedProductAsync();
        var cashier = await SeedUserAsync();

        var subscription = new Subscription("Free", "Local", store.Id);
        subscription.Expire();
        await _db.Subscriptions.AddAsync(subscription);
        await _db.SaveChangesAsync();

        var sale = await new CreateSaleUseCase(_unitOfWork).ExecuteAsync(
            new SaleInputDto(
                new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 1m, false) },
                Discount: 0m,
                Paid: 150m,
                PaymentMethodDto.Cash,
                IsCreditSale: false,
                DueDate: null),
            cashier.Id);

        Assert.True(sale.IsSuccess, Describe(sale));
        Assert.Equal(1, await _db.Sales.CountAsync());
    }

    [Fact]
    public async Task CreateSale_SameOperationId_ReturnsSameSale_NoDuplicate_MvpAt15()
    {
        // MVP-AT-15 fix evidence: a client-supplied operation key makes retries safe.
        // Same operation key => same sale returned, no second row created.
        await SeedStoreAsync();
        var product = await SeedProductAsync();
        var cashier = await SeedUserAsync();

        var operationId = Guid.NewGuid();
        var input = new SaleInputDto(
            new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 1m, false) },
            Discount: 0m,
            Paid: 150m,
            PaymentMethodDto.Cash,
            IsCreditSale: false,
            DueDate: null,
            OperationId: operationId);

        var useCase = new CreateSaleUseCase(_unitOfWork);
        var first = await useCase.ExecuteAsync(input, cashier.Id);
        var second = await useCase.ExecuteAsync(input, cashier.Id);

        Assert.True(first.IsSuccess, Describe(first));
        Assert.True(second.IsSuccess, Describe(second));
        Assert.Equal(first.Value.Id, second.Value.Id);
        Assert.Equal(1, await _db.Sales.CountAsync());
    }

    [Fact]
    public async Task CreateSale_DifferentOperationIds_CreateTwoSales()
    {
        await SeedStoreAsync();
        var product = await SeedProductAsync();
        var cashier = await SeedUserAsync();

        var baseInput = new SaleInputDto(
            new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 1m, false) },
            Discount: 0m,
            Paid: 150m,
            PaymentMethodDto.Cash,
            IsCreditSale: false,
            DueDate: null);

        var useCase = new CreateSaleUseCase(_unitOfWork);
        var first = await useCase.ExecuteAsync(baseInput with { OperationId = Guid.NewGuid() }, cashier.Id);
        var second = await useCase.ExecuteAsync(baseInput with { OperationId = Guid.NewGuid() }, cashier.Id);

        Assert.True(first.IsSuccess, Describe(first));
        Assert.True(second.IsSuccess, Describe(second));
        Assert.NotEqual(first.Value.Id, second.Value.Id);
        Assert.Equal(2, await _db.Sales.CountAsync());
    }

    [Fact]
    public async Task CreateSale_SameOperationId_ConcurrentCalls_ReturnSingleSale_MvpAt15()
    {
        // Simulates a real retry race: two requests with the same operation key arrive together.
        // Only one sale row must be created and both callers get the same sale id.
        await SeedStoreAsync();
        var product = await SeedProductAsync();
        var cashier = await SeedUserAsync();

        var operationId = Guid.NewGuid();
        var input = new SaleInputDto(
            new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 1m, false) },
            Discount: 0m,
            Paid: 150m,
            PaymentMethodDto.Cash,
            IsCreditSale: false,
            DueDate: null,
            OperationId: operationId);

        var options = new DbContextOptionsBuilder<WizzDbContext>()
            .UseSqlite(_connection)
            .Options;

        async Task<Wizz.Application.Common.Result<SaleDto>> RunAsync()
        {
            await using var db = new WizzDbContext(options);
            var uow = new UnitOfWork(db);
            return await new CreateSaleUseCase(uow).ExecuteAsync(input, cashier.Id);
        }

        var results = await Task.WhenAll(RunAsync(), RunAsync());

        Assert.All(results, r => Assert.True(r.IsSuccess, Describe(r)));
        Assert.Equal(results[0].Value.Id, results[1].Value.Id);
        Assert.Equal(1, await _db.Sales.CountAsync());
    }

    [Fact]
    public async Task Sale_SurvivesConnectionClose_AndReopen_MvpAt08()
    {
        // MVP-AT-08 evidence (automated part): the sale is committed through one connection,
        // then that context and connection are closed, and the sale is read through a brand-new
        // connection/context on the same database. This proves the saved data survives close/reopen;
        // it is NOT a test of a real process restart or sudden power loss. A named shared in-memory
        // SQLite database is used, so no real files are created.
        var dbName = "wizz-at08-" + Guid.NewGuid().ToString("N");
        var connectionString = $"DataSource=file:{dbName}?mode=memory&cache=shared";

        // Keep a second connection open so the shared in-memory database is not destroyed
        // when the writing connection is closed.
        await using var readerConnection = new SqliteConnection(connectionString);
        await readerConnection.OpenAsync();

        Guid saleId;
        decimal savedTotal;
        var operationId = Guid.NewGuid();

        await using (var writerConnection = new SqliteConnection(connectionString))
        {
            await writerConnection.OpenAsync();
            var writerOptions = new DbContextOptionsBuilder<WizzDbContext>()
                .UseSqlite(writerConnection)
                .Options;

            await using var db = new WizzDbContext(writerOptions);
            await db.Database.EnsureCreatedAsync();

            var store = new Store("متجر الاختبار", "الجزائر العاصمة", "0550000000", "000000000000000", "00/00-0000000", true);
            db.Stores.Add(store);
            await db.SaveChangesAsync();

            var product = new Product("تفاح أحمر", 150m, 120m, false, "FRUIT-001", "تفاح طازج");
            product.AddUnit("كيلوغرام", "كجم", 1m);
            db.Products.Add(product);
            await db.SaveChangesAsync();

            var cashier = new User("cashier", "hash", "كاشير اختبار", UserRole.Cashier);
            db.Users.Add(cashier);
            await db.SaveChangesAsync();

            var created = await new CreateSaleUseCase(new UnitOfWork(db)).ExecuteAsync(
                new SaleInputDto(
                    new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 10m, true) },
                    Discount: 0m,
                    Paid: 1200m,
                    PaymentMethodDto.Cash,
                    IsCreditSale: false,
                    DueDate: null,
                    OperationId: operationId),
                cashier.Id);

            Assert.True(created.IsSuccess, Describe(created));
            saleId = created.Value.Id;
            savedTotal = created.Value.Total;
        } // writing context and connection are closed here

        var readerOptions = new DbContextOptionsBuilder<WizzDbContext>()
            .UseSqlite(readerConnection)
            .Options;

        await using var reopened = new WizzDbContext(readerOptions);
        var stored = await reopened.Sales.AsNoTracking().SingleAsync(s => s.Id == saleId);

        Assert.Equal(savedTotal, stored.Total);
        Assert.Equal(operationId, stored.OperationId);
        Assert.Equal(1, await reopened.SaleItems.AsNoTracking().CountAsync(i => i.SaleId == saleId));
    }

    [Fact]
    public async Task CreditSale_SurvivesConnectionClose_AndReopen_MvpAt08()
    {
        // Same close/reopen simulation as above, but for a credit sale:
        // the remaining balance and due date must also survive in the saved database.
        var dbName = "wizz-at08-credit-" + Guid.NewGuid().ToString("N");
        var connectionString = $"DataSource=file:{dbName}?mode=memory&cache=shared";

        await using var readerConnection = new SqliteConnection(connectionString);
        await readerConnection.OpenAsync();

        Guid saleId;
        decimal savedRemaining;
        DateTime? savedDueDate;
        var operationId = Guid.NewGuid();
        var dueDate = DateTime.UtcNow.Date.AddDays(30);

        await using (var writerConnection = new SqliteConnection(connectionString))
        {
            await writerConnection.OpenAsync();
            var writerOptions = new DbContextOptionsBuilder<WizzDbContext>()
                .UseSqlite(writerConnection)
                .Options;

            await using var db = new WizzDbContext(writerOptions);
            await db.Database.EnsureCreatedAsync();

            var store = new Store("متجر الاختبار", "الجزائر العاصمة", "0550000000", "000000000000000", "00/00-0000000", true);
            db.Stores.Add(store);
            await db.SaveChangesAsync();

            var product = new Product("تفاح أحمر", 150m, 120m, false, "FRUIT-001", "تفاح طازج");
            product.AddUnit("كيلوغرام", "كجم", 1m);
            db.Products.Add(product);
            await db.SaveChangesAsync();

            var cashier = new User("cashier", "hash", "كاشير اختبار", UserRole.Cashier);
            db.Users.Add(cashier);
            await db.SaveChangesAsync();

            var created = await new CreateSaleUseCase(new UnitOfWork(db)).ExecuteAsync(
                new SaleInputDto(
                    new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 2m, false) },
                    Discount: 0m,
                    Paid: 100m,
                    PaymentMethodDto.Credit,
                    IsCreditSale: true,
                    DueDate: dueDate,
                    OperationId: operationId),
                cashier.Id);

            Assert.True(created.IsSuccess, Describe(created));
            saleId = created.Value.Id;
            savedRemaining = created.Value.Remaining;
            savedDueDate = created.Value.DueDate;
        } // writing context and connection are closed here

        var readerOptions = new DbContextOptionsBuilder<WizzDbContext>()
            .UseSqlite(readerConnection)
            .Options;

        await using var reopened = new WizzDbContext(readerOptions);
        var stored = await reopened.Sales.AsNoTracking().SingleAsync(s => s.Id == saleId);

        Assert.True(stored.IsCreditSale);
        Assert.Equal(300m, stored.Total);
        Assert.Equal(savedRemaining, stored.Remaining);
        Assert.Equal(savedDueDate, stored.DueDate);
        Assert.Equal(operationId, stored.OperationId);
    }

    // MVP-AT-01: حفظ هوية المتجر عبر حالة الاستخدام ثم قراءتها من طبقة التطبيق.
    [Fact]
    public async Task InitializeStore_PersistsBusinessIdentity_AndGetSettingsReadsItBack_MvpAt01()
    {
        var input = new StoreInputDto(
            Name: "متجر الهوية الاصطناعي",
            Address: "شارع الاختبار 12",
            Phone: "0550000000",
            TaxNumber: "000000000000000",
            CommercialRegister: "00/00-0000000",
            AllowCreditSales: true,
            InventoryEnabled: true,
            CashDrawerEnabled: true,
            CashDifferenceTolerance: 5m,
            SmallCashSettlementTolerance: 10m);

        var created = await new InitializeStoreUseCase(_unitOfWork).ExecuteAsync(input);

        Assert.True(created.IsSuccess, Describe(created));
        Assert.Equal("متجر الهوية الاصطناعي", created.Value.Name);

        var stored = await _db.Stores.AsNoTracking().SingleAsync();
        Assert.Equal("متجر الهوية الاصطناعي", stored.Name);
        Assert.Equal("شارع الاختبار 12", stored.Address);
        Assert.Equal("0550000000", stored.Phone);
        Assert.Equal("000000000000000", stored.TaxNumber);
        Assert.Equal("00/00-0000000", stored.CommercialRegister);
        Assert.True(stored.AllowCreditSales);

        var read = await new GetStoreSettingsUseCase(_unitOfWork.Store).ExecuteAsync();
        Assert.True(read.IsSuccess, Describe(read));
        Assert.Equal(stored.Id, read.Value.Id);
        Assert.Equal(stored.Name, read.Value.Name);
        Assert.Equal(stored.Address, read.Value.Address);
        Assert.Equal(stored.Phone, read.Value.Phone);
        Assert.Equal(stored.TaxNumber, read.Value.TaxNumber);
        Assert.Equal(stored.CommercialRegister, read.Value.CommercialRegister);

        var duplicate = await new InitializeStoreUseCase(_unitOfWork).ExecuteAsync(input);
        Assert.True(duplicate.IsFailure);
        Assert.Equal(1, await _db.Stores.CountAsync());
    }

    // MVP-AT-01: لا توجد حالة استخدام مستقلة لإنشاء المستخدم في طبقة التطبيق؛
    // يحاكي هذا الاختبار نفس خطوات شاشتي الإعداد وإدارة المستخدمين (تحقق، تجزئة، مستودع، حفظ).
    [Fact]
    public async Task UserCreationWorkflow_PersistsHashedPasswordAndRolePermissions_MvpAt01()
    {
        const string password = "Synthetic123";
        Assert.True(PasswordPolicy.IsValid(password));

        var user = new User(
            "synthetic.manager",
            PasswordHasher.Hash(password),
            "مدير اختبار اصطناعي",
            UserRole.Manager);

        Assert.False(await _unitOfWork.Users.ExistsUsernameAsync(user.Username));
        await _unitOfWork.Users.AddAsync(user);
        Assert.Equal(1, await _unitOfWork.SaveChangesAsync());
        Assert.True(await _unitOfWork.Users.ExistsUsernameAsync("SYNTHETIC.MANAGER"));

        var stored = await _db.Users.AsNoTracking().SingleAsync(u => u.Username == "synthetic.manager");
        Assert.Equal(UserRole.Manager, stored.Role);
        Assert.True(stored.IsActive);
        Assert.NotEqual(password, stored.PasswordHash);
        Assert.True(PasswordHasher.Verify(password, stored.PasswordHash));
        Assert.False(PasswordHasher.Verify("WrongSynthetic123", stored.PasswordHash));
        Assert.True(stored.HasPermission(Permission.ViewReports));
        Assert.False(stored.HasPermission(Permission.ManageUsers));
    }

    // MVP-AT-13: مسار البيع في طبقة التطبيق لا يطلب أي نوع من أنواع AI/ModelRouter.
    // هذا دليل على مستوى طبقة التطبيق فقط، وليس اختبار واجهة/متصفح كاملًا.
    [Fact]
    public void CreateSaleUseCase_HasNoAiOrModelRouterDependency_MvpAt13()
    {
        var type = typeof(CreateSaleUseCase);
        var constructor = Assert.Single(type.GetConstructors());

        Assert.DoesNotContain(constructor.GetParameters(), parameter =>
            IsAiDependency(parameter.ParameterType));
        Assert.DoesNotContain(
            type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic),
            field => IsAiDependency(field.FieldType));
    }

    [Fact]
    public async Task CashSale_Succeeds_WithoutAnyAiServiceInTheFlow_MvpAt13()
    {
        await SeedStoreAsync();
        var product = await SeedProductAsync();
        var cashier = await SeedUserAsync();

        var result = await new CreateSaleUseCase(_unitOfWork).ExecuteAsync(
            new SaleInputDto(
                new[] { new SaleLineInputDto(product.Id, product.GetBaseUnit()!.Id, 1m, false) },
                Discount: 0m,
                Paid: 150m,
                PaymentMethodDto.Cash,
                IsCreditSale: false,
                DueDate: null),
            cashier.Id);

        Assert.True(result.IsSuccess, Describe(result));
        Assert.Equal(150m, result.Value.Total);
        Assert.Equal(1, await _db.Sales.CountAsync());
    }

    // MVP-AT-17: دورة حياة الاشتراك الموجودة فعليًا في المجال (تجديد/انتهاء) مع حفظها.
    [Fact]
    public void SubscriptionLifecycle_ExpireThenRenew_RestoresActiveState_MvpAt17()
    {
        var originalExpiry = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var renewedExpiry = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var subscription = new Subscription("Pro", "Local", Guid.NewGuid(), expiresAt: originalExpiry);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        subscription.Expire();
        Assert.Equal(SubscriptionStatus.Expired, subscription.Status);
        Assert.Equal(originalExpiry, subscription.ExpiresAt);

        subscription.Renew(renewedExpiry);
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(renewedExpiry, subscription.ExpiresAt);
        Assert.Null(subscription.CancelledAt);
    }

    [Fact]
    public async Task SubscriptionLifecycle_ExpireAndRenew_PersistAcrossDbContexts_MvpAt17()
    {
        var store = await SeedStoreAsync();
        var subscription = new Subscription(
            "Pro",
            "Local",
            store.Id,
            expiresAt: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        await _db.Subscriptions.AddAsync(subscription);
        await _db.SaveChangesAsync();

        subscription.Expire();
        await _db.SaveChangesAsync();

        var options = new DbContextOptionsBuilder<WizzDbContext>()
            .UseSqlite(_connection)
            .Options;

        await using (var expiredDb = new WizzDbContext(options))
        {
            var stored = await expiredDb.Subscriptions.AsNoTracking()
                .SingleAsync(s => s.Id == subscription.Id);
            Assert.Equal(SubscriptionStatus.Expired, stored.Status);
        }

        var renewedExpiry = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        subscription.Renew(renewedExpiry);
        await _db.SaveChangesAsync();

        await using (var renewedDb = new WizzDbContext(options))
        {
            var stored = await renewedDb.Subscriptions.AsNoTracking()
                .SingleAsync(s => s.Id == subscription.Id);
            Assert.Equal(SubscriptionStatus.Active, stored.Status);
            Assert.Equal(renewedExpiry, stored.ExpiresAt);
        }
    }

    // MVP-AT-17: ربط الاشتراك ببوابة الوحدات التي تتطلب مؤهّل ترخيص.
    // وحدة require entitlement تُفتح إذا كان الاشتراك نشطًا وغير منتهي، وتُغلق عند انتهاء الاشتراك.
    [Fact]
    public async Task EntitlementModuleGate_StaysClosedBeforeAndAfterSubscriptionExpiry_MvpAt17()
    {
        var store = await SeedStoreAsync();
        var active = new Subscription("Pro", "Local", store.Id, expiresAt: DateTime.UtcNow.AddDays(30));
        await _db.Subscriptions.AddAsync(active);
        await _db.SaveChangesAsync();

        var catalog = new ModuleCatalog(new[]
        {
            new ModuleDescriptor(
                "paid.module",
                "وحدة مدفوعة تجريبية",
                "وصف اصطناعي للاختبار",
                ModuleGroup.Sales,
                "1.0",
                licenseCapability: ModuleLicenseCapability.RequiresEntitlement)
        });
        var state = new MemoryModuleStateStore();
        state.SetEnabled("paid.module", true);
        var gate = new ModuleGate(catalog, state, _unitOfWork);

        // الاشتراك نشط → الوحدة متاحة
        Assert.True(gate.IsEnabled("paid.module"));
        var whileActive = gate.GetStatus("paid.module");
        Assert.NotNull(whileActive);
        Assert.Equal(ModuleAvailability.Available, whileActive!.Availability);
        Assert.True(whileActive.Enabled);
        Assert.True(string.IsNullOrWhiteSpace(whileActive.ReasonAr));

        active.Expire();
        await _db.SaveChangesAsync();

        // بعد الانتهاء → الوحدة مغلقة
        Assert.False(gate.IsEnabled("paid.module"));
        var afterExpiry = gate.GetStatus("paid.module");
        Assert.NotNull(afterExpiry);
        Assert.Equal(ModuleAvailability.Unavailable, afterExpiry!.Availability);
        Assert.False(afterExpiry.Enabled);
        Assert.False(string.IsNullOrWhiteSpace(afterExpiry.ReasonAr));

        // بعد التجديد → الوحدة متاحة مجددًا
        active.Renew(DateTime.UtcNow.AddDays(30));
        await _db.SaveChangesAsync();

        Assert.True(gate.IsEnabled("paid.module"));
        var afterRenewal = gate.GetStatus("paid.module");
        Assert.NotNull(afterRenewal);
        Assert.Equal(ModuleAvailability.Available, afterRenewal!.Availability);
        Assert.True(afterRenewal.Enabled);
        Assert.True(string.IsNullOrWhiteSpace(afterRenewal.ReasonAr));
    }

    [Fact]
    public async Task IncludedModule_EnableThenDisable_UpdatesGateAndAudits_MvpAt17()
    {
        var catalog = new ModuleCatalog(new[] { DocumentReaderModule.Descriptor });
        var state = new MemoryModuleStateStore();
        var gate = new ModuleGate(catalog, state);
        var audit = new RecordingAuditLogger();
        var useCase = new SetModuleEnabledUseCase(catalog, state, gate, audit);

        Assert.False(gate.IsEnabled(DocumentReaderModule.Id));

        var enabled = await useCase.ExecuteAsync(DocumentReaderModule.Id, true, null, "synthetic");
        Assert.True(enabled.IsSuccess);
        Assert.True(gate.IsEnabled(DocumentReaderModule.Id));

        var disabled = await useCase.ExecuteAsync(DocumentReaderModule.Id, false, null, "synthetic");
        Assert.True(disabled.IsSuccess);
        Assert.False(gate.IsEnabled(DocumentReaderModule.Id));
        Assert.Equal(
            new[] { AuditAction.ModuleEnabled, AuditAction.ModuleDisabled },
            audit.Entries.Select(entry => entry.Action));
    }

    private static bool IsAiDependency(Type type)
    {
        if (type.Namespace?.StartsWith("Wizz.Application.AI", StringComparison.Ordinal) == true)
            return true;

        var name = type.Name;
        return name.Contains("ModelRouter", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Llm", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Ollama", StringComparison.OrdinalIgnoreCase)
            || name.Contains("AiService", StringComparison.OrdinalIgnoreCase);
    }

    private static ProductInputDto NewProduct(string name, string? barcode) => new(
        name, 150m, 120m, false, barcode, null, null);

    private static string Describe<T>(Wizz.Application.Common.Result<T> result)
        => result.IsFailure ? string.Join("; ", result.Errors) : string.Empty;

    private async Task<Store> SeedStoreAsync()
    {
        var store = new Store("متجر الاختبار", "الجزائر العاصمة", "0550000000", "000000000000000", "00/00-0000000", true);
        await _unitOfWork.Store.AddAsync(store);
        await _unitOfWork.SaveChangesAsync();
        return store;
    }

    private async Task<Product> SeedProductAsync()
    {
        var product = new Product("تفاح أحمر", 150m, 120m, false, "FRUIT-001", "تفاح طازج");
        product.AddUnit("كيلوغرام", "كجم", 1m);
        await _unitOfWork.Products.AddAsync(product);
        await _unitOfWork.SaveChangesAsync();
        return product;
    }

    private async Task<User> SeedUserAsync()
    {
        var user = new User("cashier", "hash", "كاشير اختبار", UserRole.Cashier);
        await _unitOfWork.Users.AddAsync(user);
        await _unitOfWork.SaveChangesAsync();
        return user;
    }

    private sealed class MemoryModuleStateStore : IModuleStateStore
    {
        private readonly Dictionary<string, bool> _states = new(StringComparer.Ordinal);

        public bool IsEnabled(string moduleId)
            => _states.TryGetValue(moduleId, out var enabled) && enabled;

        public IReadOnlyDictionary<string, bool> GetAll() => new Dictionary<string, bool>(_states);

        public void SetEnabled(string moduleId, bool enabled) => _states[moduleId] = enabled;
    }

    private sealed class RecordingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = new();

        public Task LogAsync(AuditEntry entry, CancellationToken ct = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
