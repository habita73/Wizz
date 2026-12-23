namespace Wizz.Infrastructure.Services;

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wizz.Application.Abstractions;
using Wizz.Domain;
using Wizz.Infrastructure.Data;

/// <summary>
/// يصدّر بيانات المتجر الأساسية في أرشيف ZIP يضم ملفات CSV بترميز UTF-8 مع علامة BOM
/// (لقراءة العربية في Excel) وملف manifest.json يوضح الملفات وعدد صفوفها.
/// لا يُخرج كلمات مرور ولا بصمات أمان ولا مفاتيح أجهزة أو أسرار خدمات.
/// </summary>
public sealed class DataExportService : IDataExportService
{
    private const string ZipContentType = "application/zip";

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly WizzDbContext _db;

    public DataExportService(WizzDbContext db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task<DataExportResult> ExportAsync(CancellationToken ct = default)
    {
        var exportedAtUtc = DateTime.UtcNow;

        var stores = await _db.Stores.AsNoTracking().OrderBy(s => s.Name).ThenBy(s => s.Id).ToListAsync(ct);
        var users = await _db.Users.AsNoTracking()
            .OrderBy(u => u.Username)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.FullName,
                u.Role,
                u.IsActive,
                u.CreatedAt,
                u.LastLoginAt,
            })
            .ToListAsync(ct);
        var products = await _db.Products.AsNoTracking().OrderBy(p => p.Name).ThenBy(p => p.Id).ToListAsync(ct);
        var units = await _db.UnitsOfMeasure.AsNoTracking().OrderBy(u => u.ProductId).ThenBy(u => u.Name).ToListAsync(ct);
        var sales = await _db.Sales.AsNoTracking().OrderBy(s => s.SaleDate).ThenBy(s => s.Id).ToListAsync(ct);
        var saleItems = await _db.SaleItems.AsNoTracking().OrderBy(i => i.SaleId).ThenBy(i => i.Id).ToListAsync(ct);
        var debtPayments = await _db.DebtPayments.AsNoTracking().OrderBy(p => p.PaidAt).ThenBy(p => p.Id).ToListAsync(ct);
        var movements = await _db.StockMovements.AsNoTracking().OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToListAsync(ct);
        var documents = await _db.StockDocuments.AsNoTracking().OrderBy(d => d.CreatedAt).ThenBy(d => d.Id).ToListAsync(ct);
        var documentLines = await _db.StockDocumentLines.AsNoTracking().OrderBy(l => l.StockDocumentId).ThenBy(l => l.Id).ToListAsync(ct);
        var sequences = await _db.DocumentSequences.AsNoTracking()
            .OrderBy(s => s.StoreId).ThenBy(s => s.DocumentType).ThenBy(s => s.Year).ToListAsync(ct);
        var shifts = await _db.CashierShifts.AsNoTracking().OrderBy(s => s.OpenedAt).ThenBy(s => s.Id).ToListAsync(ct);
        var cashMovements = await _db.CashMovements.AsNoTracking().OrderBy(m => m.OccurredAt).ThenBy(m => m.Id).ToListAsync(ct);
        var auditLogs = await _db.AuditLogs.AsNoTracking().OrderBy(a => a.OccurredAtUtc).ThenBy(a => a.Id).ToListAsync(ct);
        var devices = await _db.DeviceRegistrations.AsNoTracking().OrderBy(d => d.RegisteredAt).ThenBy(d => d.Id).ToListAsync(ct);
        var subscriptions = await _db.Subscriptions.AsNoTracking().OrderBy(s => s.StartedAt).ThenBy(s => s.Id).ToListAsync(ct);

        var tables = new List<ExportTable>
        {
            new(
                "stores.csv",
                "المتاجر",
                new[]
                {
                    "المعرّف", "الاسم", "العنوان", "الهاتف", "الرقم الجبائي", "السجل التجاري",
                    "البيع الآجل مسموح", "المخزون مفعّل", "الصندوق مفعّل", "حد فرق الصندوق",
                    "حد التسوية الصغيرة", "أرقام السنة", "الطابعة", "بروتوكول الطباعة", "عرض الورق مم",
                    "طول القص مم", "العملة", "المنطقة الزمنية", "تاريخ الإنشاء", "آخر تحديث"
                },
                stores.Select(s => Row(
                    s.Id, s.Name, s.Address, s.Phone, s.TaxNumber, s.CommercialRegister,
                    Bool(s.AllowCreditSales), Bool(s.InventoryEnabled), Bool(s.CashDrawerEnabled),
                    Num(s.CashDifferenceTolerance), Num(s.SmallCashSettlementTolerance), s.DocumentYearDigits,
                    s.PrinterName, s.PrintProtocol, s.PaperWidthMm, s.CutLengthMm, s.Currency, s.TimeZone,
                    Date(s.CreatedAt), Date(s.UpdatedAt))).ToList()),
            new(
                "users.csv",
                "المستخدمون — بلا كلمات مرور أو بصمات أمان",
                new[] { "المعرّف", "اسم المستخدم", "الاسم الكامل", "الدور", "نشط", "تاريخ الإنشاء", "آخر دخول" },
                users.Select(u => Row(
                    u.Id, u.Username, u.FullName, u.Role.ToString(), Bool(u.IsActive),
                    Date(u.CreatedAt), Date(u.LastLoginAt))).ToList()),
            new(
                "products.csv",
                "المنتجات والخدمات",
                new[]
                {
                    "المعرّف", "الاسم", "الباركود", "الوصف", "سعر التجزئة", "سعر الجملة",
                    "خدمة", "الرصيد المخزّن", "حد التنبيه", "نشط", "تاريخ الإنشاء", "آخر تحديث"
                },
                products.Select(p => Row(
                    p.Id, p.Name, p.Barcode, p.Description, Num(p.RetailPrice), Num(p.WholesalePrice),
                    Bool(p.IsService), Num(p.StockQuantity), Num(p.ReorderLevel), Bool(p.IsActive),
                    Date(p.CreatedAt), Date(p.UpdatedAt))).ToList()),
            new(
                "units_of_measure.csv",
                "وحدات القياس",
                new[] { "المعرّف", "المنتج", "الاسم", "الرمز", "الكمية الأساسية", "الوحدة الأساسية" },
                units.Select(u => Row(
                    u.Id, u.ProductId, u.Name, u.Symbol, Num(u.BaseQuantity), Bool(u.IsBaseUnit))).ToList()),
            new(
                "sales.csv",
                "المبيعات",
                new[]
                {
                    "المعرّف", "مفتاح العملية", "المتجر", "الكاشير", "الوردية", "تاريخ البيع", "الحالة",
                    "تاريخ الإلغاء", "المستخدم الملغي", "سبب الإلغاء", "تاريخ التعديل", "المستخدم المعدّل",
                    "سبب التعديل", "المجموع قبل الخصم", "الخصم", "الإجمالي", "المدفوع", "المتبقي",
                    "طريقة الدفع", "بيع آجل", "تاريخ الاستحقاق", "اسم الزبون", "طُبّق المخزون",
                    "المبلغ المستلم", "الباقي للزبون", "فرق التسوية الصغيرة"
                },
                sales.Select(s => Row(
                    s.Id, s.OperationId, s.StoreId, s.CashierId, s.ShiftId, Date(s.SaleDate), s.Status.ToString(),
                    Date(s.CancelledAt), s.CancelledByUserId, s.CancelReason, Date(s.ModifiedAt), s.ModifiedByUserId,
                    s.ModificationReason, Num(s.Subtotal), Num(s.Discount), Num(s.Total), Num(s.Paid), Num(s.Remaining),
                    s.PaymentMethod.ToString(), Bool(s.IsCreditSale), Date(s.DueDate), s.CustomerName,
                    Bool(s.InventoryApplied), Num(s.CashTenderedAmount), Num(s.CashChangeAmount),
                    Num(s.CashSettlementDifference))).ToList()),
            new(
                "sale_items.csv",
                "أصناف المبيعات",
                new[]
                {
                    "المعرّف", "البيع", "المنتج", "الوحدة", "الكمية", "سعر الوحدة", "إجمالي السطر", "سعر الجملة"
                },
                saleItems.Select(i => Row(
                    i.Id, i.SaleId, i.ProductId, i.UnitId, Num(i.Quantity), Num(i.UnitPrice),
                    Num(i.LineTotal), Bool(i.IsWholesalePrice))).ToList()),
            new(
                "debt_payments.csv",
                "تسديدات الديون",
                new[]
                {
                    "المعرّف", "البيع", "المتجر", "المبلغ", "الطريقة", "تاريخ الدفع", "المستخدم المسجّل", "ملاحظة"
                },
                debtPayments.Select(p => Row(
                    p.Id, p.SaleId, p.StoreId, Num(p.Amount), p.Method.ToString(), Date(p.PaidAt),
                    p.RecordedByUserId, p.Note)).ToList()),
            new(
                "stock_movements.csv",
                "حركات المخزون",
                new[]
                {
                    "المعرّف", "المنتج", "البيع", "النوع", "التغير", "قبل", "بعد", "السبب",
                    "المستخدم", "التاريخ"
                },
                movements.Select(m => Row(
                    m.Id, m.ProductId, m.SaleId, m.Type.ToString(), Num(m.QuantityDelta),
                    Num(m.QuantityBefore), Num(m.QuantityAfter), m.Reason, m.CreatedByUserId,
                    Date(m.CreatedAt))).ToList()),
            new(
                "stock_documents.csv",
                "مستندات المخزون",
                new[]
                {
                    "المعرّف", "المتجر", "النوع", "الرقم", "التاريخ", "تاريخ الإنشاء", "المستخدم",
                    "السبب", "البيع المرجعي", "المصدر", "المورد", "رقم فاتورة المورد", "ملغى",
                    "تاريخ الإلغاء", "المستخدم الملغي", "سبب الإلغاء", "الحركة القديمة"
                },
                documents.Select(d => Row(
                    d.Id, d.StoreId, d.Type.ToString(), d.Number, Day(d.DocumentDate), Date(d.CreatedAt),
                    d.CreatedByUserId, d.Reason, d.ReferenceSaleId, d.Source, d.SupplierName,
                    d.SupplierInvoiceNumber, Bool(d.IsVoided), Date(d.VoidedAt), d.VoidedByUserId,
                    d.VoidReason, d.LegacyStockMovementId)).ToList()),
            new(
                "stock_document_lines.csv",
                "أسطر مستندات المخزون",
                new[]
                {
                    "المعرّف", "المستند", "المنتج", "الوحدة", "الكمية", "التغير بالوحدة الأساسية",
                    "قبل", "بعد", "السبب", "تكلفة الوحدة", "إجمالي السطر"
                },
                documentLines.Select(l => Row(
                    l.Id, l.StockDocumentId, l.ProductId, l.UnitId, Num(l.Quantity), Num(l.BaseQuantityDelta),
                    Num(l.QuantityBefore), Num(l.QuantityAfter), l.Reason, Num(l.UnitCost),
                    Num(l.LineCost))).ToList()),
            new(
                "document_sequences.csv",
                "تسلسلات ترقيم المستندات",
                new[] { "المتجر", "نوع المستند", "السنة", "آخر رقم" },
                sequences.Select(s => Row(
                    s.StoreId, s.DocumentType.ToString(), s.Year, s.LastNumber)).ToList()),
            new(
                "cashier_shifts.csv",
                "ورديات الصندوق",
                new[]
                {
                    "المعرّف", "المتجر", "الكاشير", "وقت الفتح", "المستخدم الفاتح", "وقت الإغلاق",
                    "المستخدم المغلق", "إجمالي المبيعات", "المبيعات النقدية", "المبيعات الآجلة", "الفكة",
                    "الإيداعات", "السحوبات", "المتوقع", "المعدود", "الفرق", "ملاحظة الإغلاق"
                },
                shifts.Select(s => Row(
                    s.Id, s.StoreId, s.CashierId, Date(s.OpenedAt), s.OpenedByUserId, Date(s.ClosedAt),
                    s.ClosedByUserId, Num(s.SalesTotal), Num(s.CashTotal), Num(s.CreditTotal), Num(s.OpeningFloat),
                    Num(s.DepositsTotal), Num(s.WithdrawalsTotal), Num(s.ExpectedCash), Num(s.CountedCash),
                    Num(s.CashDifference), s.CloseNote)).ToList()),
            new(
                "cash_movements.csv",
                "حركات الصندوق",
                new[]
                {
                    "المعرّف", "المتجر", "الوردية", "النوع", "المبلغ", "السبب", "التاريخ",
                    "المستخدم", "مرجع الشراء"
                },
                cashMovements.Select(m => Row(
                    m.Id, m.StoreId, m.ShiftId, m.Type.ToString(), Num(m.Amount), m.Reason,
                    Date(m.OccurredAt), m.CreatedByUserId, m.ReferencePurchaseId)).ToList()),
            new(
                "audit_logs.csv",
                "سجل التدقيق",
                new[]
                {
                    "المعرّف", "التاريخ UTC", "المستخدم", "اسم المستخدم", "الإجراء", "النتيجة",
                    "نوع الكيان", "معرّف الكيان", "التفاصيل"
                },
                auditLogs.Select(a => Row(
                    a.Id, Date(a.OccurredAtUtc), a.UserId, a.Username, a.Action.ToString(), a.Outcome.ToString(),
                    a.EntityType, a.EntityId, a.Details)).ToList()),
            new(
                "device_registrations.csv",
                "الأجهزة المسجلة — بلا مفاتيح",
                new[]
                {
                    "المعرّف", "معرّف الجهاز", "الاسم", "النوع", "الحالة", "تاريخ التسجيل", "آخر ظهور", "المتجر"
                },
                devices.Select(d => Row(
                    d.Id, d.DeviceId, d.DeviceName, d.DeviceType, d.Status.ToString(), Date(d.RegisteredAt),
                    Date(d.LastSeenAt), d.StoreId)).ToList()),
            new(
                "subscriptions.csv",
                "الاشتراكات",
                new[]
                {
                    "المعرّف", "الخطة", "المزوّد", "المعرّف الخارجي", "الحالة", "تاريخ البدء", "تاريخ الانتهاء",
                    "تاريخ الإلغاء", "السعر الشهري", "العملة", "المتجر"
                },
                subscriptions.Select(s => Row(
                    s.Id, s.PlanName, s.Provider, s.ExternalId, s.Status.ToString(), Date(s.StartedAt),
                    Date(s.ExpiresAt), Date(s.CancelledAt), Num(s.MonthlyPrice), s.Currency, s.StoreId)).ToList()),
        };

        var rowCounts = tables.ToDictionary(t => t.FileName, t => t.Rows.Count, StringComparer.Ordinal);
        var manifest = new
        {
            application = "Wizz",
            formatVersion = 1,
            exportedAtUtc = exportedAtUtc.ToString("O", CultureInfo.InvariantCulture),
            note = "تصدير بيانات Wizz الأساسية. لا يحتوي كلمات مرور ولا بصمات أمان ولا مفاتيح أجهزة ولا أسرار خدمات.",
            tables = tables.Select(t => new
            {
                fileName = t.FileName,
                title = t.Title,
                rowCount = t.Rows.Count,
                columns = t.Headers,
            }).ToArray(),
        };

        byte[] zipBytes;
        using (var buffer = new MemoryStream())
        {
            using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                AddEntry(archive, "manifest.json", JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestJsonOptions));
                foreach (var table in tables)
                    AddEntry(archive, table.FileName, BuildCsvBytes(table));
            }

            zipBytes = buffer.ToArray();
        }

        var fileName = $"wizz-data-export-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
        return new DataExportResult(fileName, ZipContentType, zipBytes, exportedAtUtc, rowCounts);
    }

    private static void AddEntry(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(bytes, 0, bytes.Length);
    }

    private static byte[] BuildCsvBytes(ExportTable table)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", table.Headers.Select(CsvCell)));
        foreach (var row in table.Rows)
            sb.AppendLine(string.Join(",", row.Select(CsvCell)));

        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var withBom = new byte[body.Length + 3];
        withBom[0] = 0xEF;
        withBom[1] = 0xBB;
        withBom[2] = 0xBF;
        Buffer.BlockCopy(body, 0, withBom, 3, body.Length);
        return withBom;
    }

    private static string CsvCell(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0)
        {
            var first = text[0];
            var dangerous = first is '=' or '+' or '@' or '\t' or '\r'
                || (first == '-' && (text.Length == 1 || !char.IsAsciiDigit(text[1])));
            if (dangerous)
                text = "'" + text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static IReadOnlyList<string> Row(params object?[] cells)
    {
        var row = new string[cells.Length];
        for (var i = 0; i < cells.Length; i++)
        {
            row[i] = cells[i] switch
            {
                null => string.Empty,
                string text => text,
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
                _ => cells[i]!.ToString() ?? string.Empty,
            };
        }

        return row;
    }

    private static string Date(DateTime? value)
        => value?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Day(DateOnly value)
        => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Num(decimal value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static string Num(decimal? value)
        => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Bool(bool value) => value ? "نعم" : "لا";

    private sealed record ExportTable(
        string FileName,
        string Title,
        IReadOnlyList<string> Headers,
        IReadOnlyList<IReadOnlyList<string>> Rows);
}
