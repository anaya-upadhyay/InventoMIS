using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;

namespace InventoMIS.Tests;

public class StockTransactionTests
{
    [Theory]
    [InlineData(StockMovementType.OpeningStock, 5, 5)]
    [InlineData(StockMovementType.PurchaseIn, 5, 5)]
    [InlineData(StockMovementType.SaleReturnIn, 5, 5)]
    [InlineData(StockMovementType.TransferIn, 5, 5)]
    [InlineData(StockMovementType.SaleOut, 5, -5)]
    [InlineData(StockMovementType.DamageOut, 5, -5)]
    [InlineData(StockMovementType.TransferOut, 5, -5)]
    [InlineData(StockMovementType.IssueOut, 5, -5)]
    public void Signed_quantity_follows_movement_type(
        StockMovementType type, decimal qty, decimal expected)
    {
        var tx = StockTransaction.Create(1, null, 1, type, qty, DateTime.Today, userId: 1);
        Assert.Equal(expected, tx.SignedQuantity);
    }

    [Fact]
    public void Adjustment_keeps_its_sign()
    {
        var down = StockTransaction.Create(1, null, 1, StockMovementType.Adjustment, -3m,
            DateTime.Today, userId: 1);
        Assert.Equal(-3m, down.SignedQuantity);
    }

    [Fact]
    public void Non_positive_quantity_rejected_for_directional_movements()
    {
        Assert.Throws<DomainRuleException>(() => StockTransaction.Create(
            1, null, 1, StockMovementType.SaleOut, 0m, DateTime.Today, userId: 1));
        Assert.Throws<DomainRuleException>(() => StockTransaction.Create(
            1, null, 1, StockMovementType.PurchaseIn, -2m, DateTime.Today, userId: 1));
    }
}
