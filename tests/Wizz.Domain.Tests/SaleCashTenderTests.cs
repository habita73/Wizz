using Wizz.Domain;

namespace Wizz.Domain.Tests;

public sealed class SaleCashTenderTests
{
    private static SaleItem Item(decimal unitPrice = 100m, decimal quantity = 1m)
    {
        var product = new Product("منتج اختبار", unitPrice, unitPrice, isService: false, stockQuantity: 10m);
        var unit = product.AddUnit("قطعة", "pcs", 1m);
        var item = new SaleItem(product.Id, unit.Id, quantity, unitPrice, isWholesalePrice: false);
        item.SetCatalog(product, unit);
        return item;
    }

    [Fact]
    public void CashSale_WithTenderedAmount_ComputesChangeAndNoSettlement()
    {
        var sale = new Sale(
            storeId: Guid.NewGuid(),
            cashierId: Guid.NewGuid(),
            items: [Item(100m, 1m)],
            discount: 0m,
            paid: 100m,
            paymentMethod: PaymentMethod.Cash,
            cashTenderedAmount: 150m,
            smallCashSettlementTolerance: 10m);

        Assert.Equal(100m, sale.Paid);
        Assert.Equal(150m, sale.CashTenderedAmount);
        Assert.Equal(50m, sale.CashChangeAmount);
        Assert.Null(sale.CashSettlementDifference);
    }

    [Fact]
    public void CashSale_WithSmallDifferenceWithinTolerance_RecordsSettlement()
    {
        var sale = new Sale(
            storeId: Guid.NewGuid(),
            cashierId: Guid.NewGuid(),
            items: [Item(100m, 1m)],
            discount: 0m,
            paid: 100m,
            paymentMethod: PaymentMethod.Cash,
            cashTenderedAmount: 105m,
            smallCashSettlementTolerance: 10m);

        Assert.Equal(100m, sale.Paid);
        Assert.Equal(105m, sale.CashTenderedAmount);
        Assert.Equal(0m, sale.CashChangeAmount);
        Assert.Equal(5m, sale.CashSettlementDifference);
    }

    [Fact]
    public void CashSale_DifferenceAboveTolerance_ReturnsFullChange_NoSettlement()
    {
        var sale = new Sale(
            storeId: Guid.NewGuid(),
            cashierId: Guid.NewGuid(),
            items: [Item(100m, 1m)],
            discount: 0m,
            paid: 100m,
            paymentMethod: PaymentMethod.Cash,
            cashTenderedAmount: 115m,
            smallCashSettlementTolerance: 10m);

        Assert.Equal(115m, sale.CashTenderedAmount);
        Assert.Equal(15m, sale.CashChangeAmount);
        Assert.Null(sale.CashSettlementDifference);
    }

    [Fact]
    public void CashSale_TenderedLessThanTotal_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sale(
            storeId: Guid.NewGuid(),
            cashierId: Guid.NewGuid(),
            items: [Item(100m, 1m)],
            discount: 0m,
            paid: 100m,
            paymentMethod: PaymentMethod.Cash,
            cashTenderedAmount: 99.99m,
            smallCashSettlementTolerance: 10m));
    }

    [Fact]
    public void NonCashSale_TenderedAmount_IsIgnored()
    {
        var sale = new Sale(
            storeId: Guid.NewGuid(),
            cashierId: Guid.NewGuid(),
            items: [Item(100m, 1m)],
            discount: 0m,
            paid: 100m,
            paymentMethod: PaymentMethod.Card,
            cashTenderedAmount: 120m,
            smallCashSettlementTolerance: 10m);

        Assert.Null(sale.CashTenderedAmount);
        Assert.Null(sale.CashChangeAmount);
        Assert.Null(sale.CashSettlementDifference);
    }

    [Fact]
    public void Edit_CashSale_UpdatesCashTenderFields()
    {
        var storeId = Guid.NewGuid();
        var cashierId = Guid.NewGuid();
        var sale = new Sale(storeId, cashierId, [Item(100m, 1m)], 0m, 100m, PaymentMethod.Cash,
            cashTenderedAmount: 120m, smallCashSettlementTolerance: 10m);

        sale.Edit([Item(80m, 1m)], 0m, 80m, PaymentMethod.Cash, false, null, cashTenderedAmount: 85m, smallCashSettlementTolerance: 10m);

        Assert.Equal(80m, sale.Total);
        Assert.Equal(80m, sale.Paid);
        Assert.Equal(85m, sale.CashTenderedAmount);
        Assert.Equal(0m, sale.CashChangeAmount);
        Assert.Equal(5m, sale.CashSettlementDifference);
    }
}
