using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.DTOs;
using Wizz.Application.UseCases.Products;
using Wizz.Application.UseCases.Sales;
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
}
