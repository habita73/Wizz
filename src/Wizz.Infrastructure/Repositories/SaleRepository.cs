namespace Wizz.Infrastructure.Repositories;

using Microsoft.EntityFrameworkCore;
using Wizz.Application.Abstractions;
using Wizz.Application.DTOs;
using Wizz.Domain;
using Wizz.Infrastructure.Data;

/// <summary>تنفيذ مستودع المبيعات باستخدام EF Core.</summary>
public sealed class SaleRepository : ISaleRepository
{
    private readonly WizzDbContext _db;

    public SaleRepository(WizzDbContext db) => _db = db;

    public async Task<Sale?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await _db.Sales
            .Include(s => s.Items)
                .ThenInclude(i => i.Product)
            .Include(s => s.Items)
                .ThenInclude(i => i.Unit)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<Sale?> GetByIdAsyncNoTracking(Guid id, CancellationToken ct = default)
        => await _db.Sales
            .AsNoTracking()
            .Include(s => s.Items)
                .ThenInclude(i => i.Product)
            .Include(s => s.Items)
                .ThenInclude(i => i.Unit)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<Sale>> GetByDateRangeAsync(DateTime from, DateTime to, CancellationToken ct = default)
        => await _db.Sales
            .Include(s => s.Items)
                .ThenInclude(i => i.Product)
            .Include(s => s.Items)
                .ThenInclude(i => i.Unit)
            .Where(s => s.SaleDate >= from && s.SaleDate <= to)
            .OrderByDescending(s => s.SaleDate)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Sale>> GetByCashierAsync(Guid cashierId, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var q = _db.Sales.Include(s => s.Items).Where(s => s.CashierId == cashierId);
        if (from.HasValue) q = q.Where(s => s.SaleDate >= from.Value);
        if (to.HasValue) q = q.Where(s => s.SaleDate <= to.Value);
        return await q.OrderByDescending(s => s.SaleDate).ToListAsync(ct);
    }

    public async Task<Sale?> GetByOperationIdAsync(Guid operationId, CancellationToken ct = default)
        => await _db.Sales
            .Include(s => s.Items)
                .ThenInclude(i => i.Product)
            .Include(s => s.Items)
                .ThenInclude(i => i.Unit)
            .FirstOrDefaultAsync(s => s.OperationId == operationId, ct);

    public async Task<IReadOnlyList<Sale>> GetPendingAsync(CancellationToken ct = default)
        => await _db.Sales
            .Include(s => s.Items)
            .Where(s => s.Status == SaleStatus.Pending)
            .OrderBy(s => s.SaleDate)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Sale>> GetOutstandingAsync(bool overdueOnly = false, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var query = _db.Sales
            .Include(s => s.Items)
            .Where(s => s.Status != SaleStatus.Cancelled && s.Remaining > 0);

        if (overdueOnly)
        {
            query = query.Where(s => s.DueDate != null && s.DueDate < now);
        }

        return await query
            .OrderBy(s => s.DueDate == null)
            .ThenBy(s => s.DueDate)
            .ThenBy(s => s.SaleDate)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DebtPayment>> GetPaymentsAsync(Guid saleId, CancellationToken ct = default)
        => await _db.DebtPayments
            .AsNoTracking()
            .Where(p => p.SaleId == saleId)
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<DebtPayment>> GetPaymentsAsync(DateTime from, DateTime to, CancellationToken ct = default)
        => await _db.DebtPayments
            .AsNoTracking()
            .Where(p => p.PaidAt >= from && p.PaidAt <= to)
            .OrderByDescending(p => p.PaidAt)
            .ToListAsync(ct);

    public async Task AddPaymentAsync(DebtPayment payment, CancellationToken ct = default)
        => await _db.DebtPayments.AddAsync(payment, ct);

    public async Task<IReadOnlyList<CustomerSuggestionDto>> GetCustomerSuggestionsAsync(
        string? prefix, int limit = 8, CancellationToken ct = default)
    {
        // التجميع الأول في SQL، ثم توحيد الهجاء في الذاكرة: المقارنة العربية
        // (أ/ا، ة/ه، ى/ي) لا يمكن الاعتماد فيها على ترتيب SQLite الافتراضي.
        var rows = await _db.Sales
            .AsNoTracking()
            .Where(s => s.CustomerName != null && s.CustomerName != "" && s.Status != SaleStatus.Cancelled)
            .GroupBy(s => s.CustomerName!)
            .Select(g => new
            {
                Name = g.Key,
                SaleCount = g.Count(),
                OpenDebtCount = g.Count(s => s.Remaining > 0)
            })
            .ToListAsync(ct);

        var key = CustomerNameRules.Key(prefix);

        return rows
            .GroupBy(r => CustomerNameRules.Key(r.Name))
            .Where(g => g.Key.Length > 0)
            .Select(g =>
            {
                // نعرض الهجاء الأكثر استخدامًا ليصير هو النص المعياري عند الاختيار.
                var display = g
                    .OrderByDescending(r => r.SaleCount)
                    .ThenByDescending(r => r.OpenDebtCount)
                    .ThenBy(r => r.Name, StringComparer.Ordinal)
                    .First().Name;

                return new CustomerSuggestionDto(
                    display,
                    g.Sum(r => r.SaleCount),
                    g.Sum(r => r.OpenDebtCount));
            })
            .Where(s => key.Length == 0
                        || CustomerNameRules.Key(s.Name).Contains(key, StringComparison.Ordinal))
            .OrderByDescending(s => s.OpenDebtCount)
            .ThenByDescending(s => s.SaleCount)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .Take(Math.Clamp(limit, 1, 20))
            .ToList();
    }

    public async Task AddAsync(Sale sale, CancellationToken ct = default)
    {
        await _db.Sales.AddAsync(sale, ct);
        foreach (var item in sale.Items)
            _db.Entry(item).State = EntityState.Added;
    }

    public void Update(Sale sale)
    {
        // المستدعي يتعامل مع الربط عبر DbContext مباشرة
        // هذه الطريقة تُبقي على التوافق مع الكود الحالي
        var entry = _db.Entry(sale);
        if (entry.State == EntityState.Detached)
        {
            _db.Sales.Attach(sale);
            entry.State = EntityState.Modified;
        }
    }

    public async Task<decimal> GetTotalSalesAsync(DateTime from, DateTime to, CancellationToken ct = default)
        => await _db.Sales.Where(s => s.SaleDate >= from && s.SaleDate <= to && s.Status != SaleStatus.Cancelled)
            .SumAsync(s => s.Total, ct);

    public async Task<decimal> GetTotalPaidAsync(DateTime from, DateTime to, CancellationToken ct = default)
        => await _db.Sales.Where(s => s.SaleDate >= from && s.SaleDate <= to && s.Status != SaleStatus.Cancelled)
            .SumAsync(s => s.Paid, ct);

    public async Task<decimal> GetTotalRemainingAsync(CancellationToken ct = default)
        => await _db.Sales.Where(s => s.Status != SaleStatus.Cancelled && s.Remaining > 0)
            .SumAsync(s => s.Remaining, ct);

    public async Task<int> CountAsync(DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var q = _db.Sales.AsQueryable();
        if (from.HasValue) q = q.Where(s => s.SaleDate >= from.Value);
        if (to.HasValue) q = q.Where(s => s.SaleDate <= to.Value);
        return await q.CountAsync(ct);
    }
}