using InventoMIS.Core.Accounting;
using InventoMIS.Core.Common;

namespace InventoMIS.Tests;

/// <summary>
/// Debit=credit is the invariant legacy could not guarantee (float columns, client-side-only
/// check, none at all for opening balances — legacy-analysis L-5/L-6).
/// </summary>
public class JournalVoucherTests
{
    private static JournalVoucher NewVoucher(params (decimal Dr, decimal Cr)[] lines)
    {
        var v = new JournalVoucher
        {
            VoucherNumber = "J-TEST-1",
            VoucherType = VoucherType.Journal,
            VoucherDate = new DateTime(2026, 7, 4),
        };
        v.Lines.AddRange(lines.Select((l, i) => new JournalLine
        {
            AccountId = i + 1,
            Debit = l.Dr,
            Credit = l.Cr,
        }));
        return v;
    }

    [Fact]
    public void Balanced_voucher_passes()
    {
        var v = NewVoucher((100.50m, 0), (0, 100.50m));
        v.EnsureBalanced();
        Assert.Equal(100.50m, v.TotalDebit);
        Assert.Equal(100.50m, v.TotalCredit);
    }

    [Fact]
    public void Unbalanced_voucher_throws()
    {
        var v = NewVoucher((100.01m, 0), (0, 100.00m));
        Assert.Throws<DomainRuleException>(v.EnsureBalanced);
    }

    [Fact]
    public void Single_line_voucher_throws()
    {
        var v = NewVoucher((100m, 0));
        Assert.Throws<DomainRuleException>(v.EnsureBalanced);
    }

    [Fact]
    public void Line_with_both_debit_and_credit_throws()
    {
        var v = NewVoucher((100m, 100m), (0, 0));
        Assert.Throws<DomainRuleException>(v.EnsureBalanced);
    }

    [Fact]
    public void Negative_amount_throws()
    {
        var v = NewVoucher((-50m, 0), (0, -50m));
        Assert.Throws<DomainRuleException>(v.EnsureBalanced);
    }

    [Fact]
    public void Zero_total_throws()
    {
        var v = NewVoucher((0m, 0m), (0m, 0m));
        Assert.Throws<DomainRuleException>(v.EnsureBalanced);
    }

    [Fact]
    public void Multi_line_split_posting_balances()
    {
        // Legacy sales payment voucher shape: Dr Cash + Dr Bank / Cr Customer (§4.5).
        var v = NewVoucher((60m, 0), (40m, 0), (0, 100m));
        v.EnsureBalanced();
    }
}
