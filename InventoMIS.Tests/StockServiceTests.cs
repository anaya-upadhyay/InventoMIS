using InventoMIS.Core.Common;
using InventoMIS.Core.Inventory;
using InventoMIS.Core.Setups;
using InventoMIS.Data.Services;

namespace InventoMIS.Tests;

public class StockServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly StockService _stock;
    private readonly int _itemId;
    private readonly int _variantId;
    private readonly int _godownA;
    private readonly int _godownB;

    public StockServiceTests()
    {
        _stock = new StockService(_testDb.Db);

        var item = new Item { Code = "SH-001", Name = "Test Shoe", CreatedAtUtc = DateTime.UtcNow, CreatedByUserId = 1 };
        var variant = new ItemVariant { Item = item, ColorName = "Black" };
        var a = new Godown { Name = "Main" };
        var b = new Godown { Name = "Branch" };
        _testDb.Db.AddRange(item, variant, a, b);
        _testDb.Db.SaveChanges();
        _itemId = item.Id;
        _variantId = variant.Id;
        _godownA = a.Id;
        _godownB = b.Id;
    }

    private StockTransaction Move(StockMovementType type, decimal qty, int godown, int? variant = null) =>
        StockTransaction.Create(_itemId, variant ?? _variantId, godown, type, qty, DateTime.Today, 1);

    [Fact]
    public async Task Purchase_then_sale_yields_running_balance()
    {
        await _stock.PostMovementAsync(Move(StockMovementType.PurchaseIn, 30, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.SaleOut, 12, _godownA));

        Assert.Equal(18m, await _stock.GetBalanceAsync(_itemId, _variantId, _godownA));
    }

    [Fact]
    public async Task Cannot_sell_more_than_available()
    {
        await _stock.PostMovementAsync(Move(StockMovementType.PurchaseIn, 5, _godownA));
        await Assert.ThrowsAsync<DomainRuleException>(() =>
            _stock.PostMovementAsync(Move(StockMovementType.SaleOut, 6, _godownA)));
        Assert.Equal(5m, await _stock.GetBalanceAsync(_itemId, _variantId, _godownA));
    }

    [Fact]
    public async Task Transfer_moves_stock_between_godowns()
    {
        // The legacy bug this design fixes: transfers were logged but stock never moved (§4.9).
        await _stock.PostMovementAsync(Move(StockMovementType.OpeningStock, 20, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.TransferOut, 8, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.TransferIn, 8, _godownB));

        Assert.Equal(12m, await _stock.GetBalanceAsync(_itemId, _variantId, _godownA));
        Assert.Equal(8m, await _stock.GetBalanceAsync(_itemId, _variantId, _godownB));
    }

    [Fact]
    public async Task Transfer_out_respects_availability()
    {
        await _stock.PostMovementAsync(Move(StockMovementType.OpeningStock, 3, _godownA));
        await Assert.ThrowsAsync<DomainRuleException>(() =>
            _stock.PostMovementAsync(Move(StockMovementType.TransferOut, 4, _godownA)));
    }

    [Fact]
    public async Task Sale_return_restocks_and_damage_writes_off()
    {
        await _stock.PostMovementAsync(Move(StockMovementType.PurchaseIn, 10, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.SaleOut, 10, _godownA));
        // Return 4: 3 sellable back to stock, 1 damaged (in and straight out to damage).
        await _stock.PostMovementAsync(Move(StockMovementType.SaleReturnIn, 3, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.SaleReturnIn, 1, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.DamageOut, 1, _godownA));

        Assert.Equal(3m, await _stock.GetBalanceAsync(_itemId, _variantId, _godownA));
    }

    [Fact]
    public async Task Balances_group_by_item_variant_and_godown()
    {
        await _stock.PostMovementAsync(Move(StockMovementType.OpeningStock, 10, _godownA));
        await _stock.PostMovementAsync(Move(StockMovementType.OpeningStock, 7, _godownB));

        var all = await _stock.GetBalancesAsync();
        Assert.Equal(2, all.Count);

        var onlyA = await _stock.GetBalancesAsync(godownId: _godownA);
        Assert.Single(onlyA);
        Assert.Equal(10m, onlyA[0].Quantity);
    }

    public void Dispose() => _testDb.Dispose();
}
