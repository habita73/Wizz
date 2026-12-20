namespace Wizz.Application.AI;

using Wizz.Application.Abstractions;
using Wizz.Application.UseCases.Sales;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;

/// <summary>
/// مرافق صامت يستخرج تنبيهات حتمية من المستندات القائمة عند الطلب:
/// فارق عدّ الصندوق، كمية شراء غير معتادة، نقص مخزون، ديون متأخرة، وديون قريبة الاستحقاق.
/// لا يرسل ولا يكتب ولا يُنشأ جدولًا.
/// </summary>
public sealed class GuardianAlertService
{
    private readonly GetCashReportUseCase _cashReport;
    private readonly ISaleRepository _sales;
    private readonly IStoreRepository _stores;
    private readonly IProductRepository _products;

    public GuardianAlertService(
        GetCashReportUseCase cashReport,
        ISaleRepository sales,
        IStoreRepository stores,
        IProductRepository products)
    {
        _cashReport = cashReport;
        _sales = sales;
        _stores = stores;
        _products = products;
    }

    /// <summary>يحسب التنبيهات من اللقطة الحالية؛ <paramref name="includeCash"/> يخضع لصلاحية المستخدم.</summary>
    public async Task<IReadOnlyList<GuardianAlertDto>> GetAsync(
        bool includeCash,
        CancellationToken ct = default)
    {
        var store = await _stores.GetAsync(ct);
        if (store is null)
        {
            return Array.Empty<GuardianAlertDto>();
        }

        var today = StockWorkflow.Today(store);
        var alerts = new List<GuardianAlertDto>();

        if (includeCash && store.CashDrawerEnabled)
        {
            var report = await _cashReport.ExecuteAsync(today.AddDays(-7), today, ct);
            if (report.IsSuccess)
            {
                alerts.AddRange(GuardianAlertRules.CashDifferences(report.Value, store.CashDifferenceTolerance));
            }
        }

        var from = today.AddDays(-28).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = today.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var sales = await _sales.GetByDateRangeAsync(from, to, ct);

        var samples = sales
            .Where(s => s.Status == SaleStatus.Completed
                        && !string.IsNullOrWhiteSpace(s.CustomerName))
            .Select(s => new CustomerPurchaseSample(
                s.CustomerName!.Trim(),
                StockWorkflow.BusinessDate(store, s.SaleDate),
                s.Items.Sum(i => i.Quantity)))
            .ToList();

        alerts.AddRange(GuardianAlertRules.QuantitySpikes(samples, today));

        if (store.InventoryEnabled)
        {
            var lowStock = await _products.GetLowStockAsync(ct);
            var stockSamples = lowStock
                .Where(p => p.IsActive)
                .Select(p => new ProductStockSample(p.Name, p.StockQuantity, p.ReorderLevel))
                .ToList();
            alerts.AddRange(GuardianAlertRules.LowStock(
                stockSamples,
                today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
        }

        if (includeCash)
        {
            var outstandingSales = await _sales.GetOutstandingAsync(overdueOnly: false, ct);
            var debtSamples = outstandingSales
                .Where(s => s.DueDate.HasValue)
                .Select(s => (
                    SaleId: s.Id,
                    SaleDate: StockWorkflow.BusinessDate(store, s.SaleDate),
                    DueDate: StockWorkflow.BusinessDate(store, s.DueDate!.Value),
                    s.Remaining,
                    s.CustomerName))
                .ToList();

            var overdueSamples = debtSamples
                .Select(s => new OverdueDebtSample(s.SaleId, s.SaleDate, s.DueDate, s.Remaining, s.CustomerName))
                .ToList();
            alerts.AddRange(GuardianAlertRules.OverdueDebts(overdueSamples, today));

            var upcomingSamples = debtSamples
                .Select(s => new UpcomingDebtSample(s.SaleId, s.SaleDate, s.DueDate, s.Remaining, s.CustomerName))
                .ToList();
            alerts.AddRange(GuardianAlertRules.UpcomingDebts(upcomingSamples, today));
        }

        return alerts;
    }
}
