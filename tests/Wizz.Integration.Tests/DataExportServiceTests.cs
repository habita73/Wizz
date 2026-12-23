using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Security;
using Wizz.Domain;
using Wizz.Infrastructure.Data;
using Wizz.Infrastructure.Services;

namespace Wizz.Integration.Tests;

/// <summary>
/// MVP-AT-16: اختبارات تصدير البيانات الأساسية كأرشيف ZIP يضم CSV عربيًا مقروءًا
/// وبيانات manifest، مع التأكد من عدم خروج كلمات المرور أو بصمات الأمان أو الأسرار.
/// </summary>
public sealed class DataExportServiceTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private WizzDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<WizzDbContext>()
            .UseSqlite(_connection)
            .Options;
        _db = new WizzDbContext(options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Export_IncludesCoreDataAsReadableUtf8Csv_AndExcludesSecrets()
    {
        var store = new Store(
            name: "متجر تصدير اصطناعي",
            address: "عنوان التصدير 1",
            phone: "0550000000",
            taxNumber: "000000000000000",
            commercialRegister: "CR-EXPORT-SYNTHETIC",
            allowCreditSales: true,
            currency: "DZD",
            inventoryEnabled: true,
            cashDrawerEnabled: true,
            smallCashSettlementTolerance: 10m);
        var user = new User(
            "export.admin",
            PasswordHasher.Hash("Synthetic123"),
            "مدير تصدير اصطناعي",
            UserRole.Admin);
        user.RecordLogin();
        var product = new Product(
            "منتج تصدير اصطناعي",
            250m,
            200m,
            isService: false,
            barcode: "EXP-001",
            description: "وصف تصديري",
            stockQuantity: 12m,
            reorderLevel: 2m);
        product.AddUnit("قطعة", "قطعة", 1m);
        var unit = product.GetBaseUnit()!;
        var sale = new Sale(
            store.Id,
            user.Id,
            new[] { new SaleItem(product.Id, unit.Id, 2m, 250m, false) },
            0m,
            500m,
            PaymentMethod.Cash,
            customerName: "زبون تصدير اصطناعي",
            operationId: Guid.NewGuid());

        _db.Stores.Add(store);
        _db.Users.Add(user);
        _db.Products.Add(product);
        _db.Sales.Add(sale);
        _db.AuditLogs.Add(new AuditLog(
            AuditAction.SaleCreated,
            AuditOutcome.Success,
            user.Id,
            user.Username,
            "Sale",
            sale.Id.ToString(),
            "بيع اصطناعي للتصدير"));
        await _db.SaveChangesAsync();

        var sut = new DataExportService(_db);
        var result = await sut.ExportAsync();

        Assert.StartsWith("wizz-data-export-", result.FileName);
        Assert.EndsWith(".zip", result.FileName);
        Assert.Equal("application/zip", result.ContentType);
        Assert.NotEmpty(result.Content);
        Assert.Equal(1, result.RowCounts["stores.csv"]);
        Assert.Equal(1, result.RowCounts["users.csv"]);
        Assert.Equal(1, result.RowCounts["products.csv"]);
        Assert.Equal(1, result.RowCounts["sales.csv"]);
        Assert.Equal(1, result.RowCounts["sale_items.csv"]);
        Assert.Equal(1, result.RowCounts["audit_logs.csv"]);

        using var zip = new ZipArchive(new MemoryStream(result.Content), ZipArchiveMode.Read);
        var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
        Assert.Contains("manifest.json", entries.Keys);
        Assert.Contains("stores.csv", entries.Keys);
        Assert.Contains("users.csv", entries.Keys);
        Assert.Contains("products.csv", entries.Keys);
        Assert.Contains("sales.csv", entries.Keys);
        Assert.Contains("sale_items.csv", entries.Keys);

        foreach (var entry in entries.Values.Where(e => e.FullName.EndsWith(".csv", StringComparison.Ordinal)))
        {
            var raw = ReadBytes(entry);
            Assert.True(raw.Length >= 3, $"الملف {entry.FullName} فارغ.");
            Assert.Equal(0xEF, raw[0]);
            Assert.Equal(0xBB, raw[1]);
            Assert.Equal(0xBF, raw[2]);
        }

        var storesCsv = ReadText(entries["stores.csv"]);
        var usersCsv = ReadText(entries["users.csv"]);
        var productsCsv = ReadText(entries["products.csv"]);
        var salesCsv = ReadText(entries["sales.csv"]);
        var itemsCsv = ReadText(entries["sale_items.csv"]);
        var auditCsv = ReadText(entries["audit_logs.csv"]);
        var manifest = ReadText(entries["manifest.json"]);

        Assert.Contains("متجر تصدير اصطناعي", storesCsv);
        Assert.Contains("export.admin", usersCsv);
        Assert.Contains("مدير تصدير اصطناعي", usersCsv);
        Assert.Contains("منتج تصدير اصطناعي", productsCsv);
        Assert.Contains("EXP-001", productsCsv);
        Assert.Contains("250", productsCsv);
        Assert.Contains("زبون تصدير اصطناعي", salesCsv);
        Assert.Contains("500", salesCsv);
        Assert.Contains("2", itemsCsv);
        Assert.Contains("بيع اصطناعي للتصدير", auditCsv);

        using (var doc = JsonDocument.Parse(manifest))
        {
            Assert.Equal("Wizz", doc.RootElement.GetProperty("application").GetString());
            Assert.True(doc.RootElement.TryGetProperty("exportedAtUtc", out _));
            Assert.Contains("products.csv", manifest);
        }

        foreach (var entry in entries.Values)
        {
            var text = ReadText(entry);
            Assert.DoesNotContain(user.PasswordHash, text, StringComparison.Ordinal);
            Assert.DoesNotContain(user.SecurityStamp, text, StringComparison.Ordinal);
            Assert.DoesNotContain("PasswordHash", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Password", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SecurityStamp", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ApiKey", text, StringComparison.Ordinal);
            Assert.DoesNotContain("api_key", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Bearer", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Secret", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Token", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Authorization", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Export_NeutralizesFormulaPrefixes_AndHandlesEmptyTables()
    {
        var store = new Store(
            name: "متجر صيغة اصطناعي",
            address: null,
            phone: null,
            taxNumber: null,
            commercialRegister: null,
            allowCreditSales: false,
            currency: "DZD",
            inventoryEnabled: false,
            cashDrawerEnabled: false,
            smallCashSettlementTolerance: 0m);
        var product = new Product("=SUM(A1:A2)", 10m, 10m, isService: true, barcode: null);
        _db.Stores.Add(store);
        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        var sut = new DataExportService(_db);
        var result = await sut.ExportAsync();

        Assert.Equal(0, result.RowCounts["sales.csv"]);
        Assert.Equal(1, result.RowCounts["products.csv"]);

        using var zip = new ZipArchive(new MemoryStream(result.Content), ZipArchiveMode.Read);
        var entries = zip.Entries.ToDictionary(e => e.FullName, StringComparer.Ordinal);
        var productsCsv = ReadText(entries["products.csv"]);
        var salesCsv = ReadText(entries["sales.csv"]);

        Assert.Contains("'=SUM(A1:A2)", productsCsv);
        Assert.DoesNotContain("\"=SUM(A1:A2)\"", productsCsv);
        Assert.Contains("المعرّف", salesCsv);
    }

    private static byte[] ReadBytes(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        var raw = ReadBytes(entry);
        if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
            return Encoding.UTF8.GetString(raw, 3, raw.Length - 3);
        return Encoding.UTF8.GetString(raw);
    }
}
