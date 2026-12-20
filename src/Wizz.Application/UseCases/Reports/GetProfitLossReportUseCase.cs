namespace Wizz.Application.UseCases.Reports;

using Microsoft.EntityFrameworkCore;
using Wizz.Application.Abstractions;
using Wizz.Application.Common;
using Wizz.Application.DTOs;
using Wizz.Application.Reports;
using Wizz.Application.UseCases.StockDocuments;
using Wizz.Domain;

/// <summary>
/// يبني تقرير الأرباح والخسائر التقديري عند الطلب من المبيعات والمستندات القائمة دون تخزين.
/// فلترة المبيعات تتم بالتاريخ التجاري للمتجر، ومتوسط تكلفة الشراء من نافذة 90 يومًا
/// المنتهية بتاريخ نهاية الفترة. لا يغيّر أي بيانات ولا يخترع تكلفة لصنف بلا مشتريات.
/// </summary>
public sealed class GetProfitLossReportUseCase
{
    private readonly IUnitOfWork _unitOfWork;

    public GetProfitLossReportUseCase(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    public async Task<Result<ProfitLossReportDto>> ExecuteAsync(
        DateOnly from,
        DateOnly to,
        bool includeProfitLoss = true,
        CancellationToken ct = default)
    {
        if (to < from)
            return Result<ProfitLossReportDto>.Failure("تاريخ نهاية الفترة يجب ألا يسبق تاريخ بدايتها");

        var store = await _unitOfWork.Store.GetAsync(ct);
        if (store == null)
            return Result<ProfitLossReportDto>.Failure("لم يتم إعداد المتجر بعد");

        var costWindowStart = to.AddDays(-ProfitLossRules.CostWindowDays);

        // نوسّع نافذة الاستعلام بتوقيت UTC يومًا لكل جهة ثم نفلتر بالتاريخ التجاري للمتجر.
        var utcFrom = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1);
        var utcTo = to.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc).AddDays(1);

        var allSales = await _unitOfWork.Db.Set<Sale>()
            .AsNoTracking()
            .Include(s => s.Items)
                .ThenInclude(i => i.Unit)
            .Where(s => s.SaleDate >= utcFrom && s.SaleDate <= utcTo)
            .ToListAsync(ct);

        var sales = allSales
            .Where(s =>
            {
                var businessDate = StockWorkflow.BusinessDate(store, s.SaleDate);
                return businessDate >= from && businessDate <= to;
            })
            .ToList();

        var salesReturns = await _unitOfWork.StockDocuments.GetByTypeAsync(
            StockDocumentType.SalesReturn, store.Id, from, to, includeVoided: false, ct);
        var waste = await _unitOfWork.StockDocuments.GetByTypeAsync(
            StockDocumentType.Waste, store.Id, from, to, includeVoided: false, ct);
        var purchases = await _unitOfWork.StockDocuments.GetByTypeAsync(
            StockDocumentType.Purchase, store.Id, costWindowStart, to, includeVoided: false, ct);

        var productIds = sales.SelectMany(s => s.Items).Select(i => i.ProductId)
            .Concat(salesReturns.SelectMany(d => d.Lines).Select(l => l.ProductId))
            .Concat(waste.SelectMany(d => d.Lines).Select(l => l.ProductId))
            .Distinct()
            .ToList();

        var products = productIds.Count == 0
            ? new Dictionary<Guid, ProfitLossProductInfo>()
            : await _unitOfWork.Db.Set<Product>()
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id))
                .Select(p => new { p.Id, p.Name, p.IsService })
                .ToDictionaryAsync(
                    p => p.Id,
                    p => new ProfitLossProductInfo(p.Id, p.Name, p.IsService),
                    ct);

        return Result<ProfitLossReportDto>.Success(ProfitLossRules.Build(
            sales,
            salesReturns,
            waste,
            purchases,
            products,
            from,
            to,
            costWindowStart,
            includeProfitLoss));
    }
}
