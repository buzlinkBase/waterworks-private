using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Tests.Cashiering;

public class ReceivablesTests
{
    private static readonly Guid Consumer = Guid.NewGuid();
    private static int _tick;

    private static LedgerRow Debit(string date, decimal amount, string description = "Charge", Guid? id = null, LedgerEntryKind kind = LedgerEntryKind.Bill) =>
        new(id ?? Guid.NewGuid(), DateOnly.Parse(date), new DateTime(2026, 1, 1).AddSeconds(_tick++), kind, description, null, amount, 0m, null);

    private static LedgerRow Credit(string date, decimal amount, Guid? id = null, LedgerEntryKind kind = LedgerEntryKind.Payment) =>
        new(id ?? Guid.NewGuid(), DateOnly.Parse(date), new DateTime(2026, 1, 1).AddSeconds(_tick++), kind, "Payment", null, 0m, amount, null);

    private static LedgerRow Reversal(string date, LedgerRow of) =>
        new(Guid.NewGuid(), DateOnly.Parse(date), new DateTime(2026, 1, 1).AddSeconds(_tick++), LedgerEntryKind.Reversal, "Reversal", null,
            of.Credit, of.Debit, of.Id);

    [Fact]
    public void WhatIsPaid_IsSetAgainstTheOldestChargesFirst()
    {
        var oct = Debit("2026-10-31", 100m, "October");
        var dec = Debit("2026-12-08", 378m, "December");
        var due = Receivables.Compute(Consumer, [dec, oct, Credit("2026-12-10", 150m)]);   // listed out of order on purpose

        due.OpenItems.Select(i => (i.Description, i.Charged, i.Open)).Should().Equal(("December", 378m, 328m));
        (due.Balance, due.AdvanceCredit).Should().Be((328m, 0m));
    }

    [Fact]
    public void ACharge_PaidInPart_ShowsWhatIsLeftOfIt()
    {
        var due = Receivables.Compute(Consumer, [Debit("2026-10-31", 100m), Debit("2026-11-30", 200m), Credit("2026-12-01", 140m)]);

        due.OpenItems.Select(i => (i.Charged, i.Open)).Should().Equal((200m, 160m));
    }

    [Fact]
    public void MoreCreditThanCharges_IsAdvanceCredit_AndTheBalanceIsNegative()
    {
        var due = Receivables.Compute(Consumer, [Debit("2026-12-08", 378m), Credit("2026-12-10", 500m)]);

        due.OpenItems.Should().BeEmpty();
        (due.AdvanceCredit, due.Balance).Should().Be((122m, -122m));
    }

    [Fact]
    public void AnAdvance_IsUsedUpByTheNextBill()
    {
        var due = Receivables.Compute(Consumer, [Debit("2026-11-30", 100m), Credit("2026-12-01", 150m), Debit("2027-01-08", 200m)]);

        due.OpenItems.Select(i => i.Open).Should().Equal(150m);
        (due.AdvanceCredit, due.Balance).Should().Be((0m, 150m));
    }

    [Fact]
    public void AReversedPayment_AndItsReversal_DropOut_SoTheChargesAreOpenAgain()
    {
        var bill = Debit("2026-12-08", 378m);
        var payment = Credit("2026-12-10", 378m);

        var paid = Receivables.Compute(Consumer, [bill, payment]);
        var reversed = Receivables.Compute(Consumer, [bill, payment, Reversal("2026-12-11", payment)]);

        paid.OpenItems.Should().BeEmpty();
        reversed.OpenItems.Should().ContainSingle().Which.Open.Should().Be(378m);
        (reversed.Balance, reversed.AdvanceCredit).Should().Be((378m, 0m));
        reversed.OpenItems[0].Date.Should().Be(new DateOnly(2026, 12, 8), "the bill keeps its own date, not the date of the reversal");
    }

    [Fact]
    public void TheBalance_AlwaysEqualsWhatIsOpenLessTheAdvance()
    {
        var oct = Debit("2026-10-31", 100m);
        var pay = Credit("2026-11-02", 30m);
        var ledger = new[] { oct, pay, Reversal("2026-11-03", pay), Debit("2026-12-08", 250.55m), Credit("2026-12-12", 400m) };

        var due = Receivables.Compute(Consumer, ledger);

        due.Balance.Should().Be(due.OpenItems.Sum(i => i.Open) - due.AdvanceCredit);
        due.Balance.Should().Be(100m + 250.55m - 400m);
    }

    [Fact]
    public void ApplyingAPayment_SpillsOverTheItemsInOrder_AndLeavesTheRestAsAdvance()
    {
        var items = new[]
        {
            new OpenItem(Guid.NewGuid(), new DateOnly(2026, 10, 31), "October", null, 100m, 100m),
            new OpenItem(Guid.NewGuid(), new DateOnly(2026, 12, 8), "December", null, 378m, 300m),
        };

        var (applied, advance) = Receivables.Apply(items, 450m);
        var (small, none) = Receivables.Apply(items, 40m);

        applied.Select(a => a.Amount).Should().Equal(100m, 300m);
        advance.Should().Be(50m);
        small.Select(a => (a.Item.Description, a.Amount)).Should().Equal(("October", 40m));
        none.Should().Be(0m);
    }

    [Theory]
    [InlineData(0, "Zero pesos only")]
    [InlineData(1, "One peso only")]
    [InlineData(21, "Twenty-one pesos only")]
    [InlineData(100, "One hundred pesos only")]
    [InlineData(1250.50, "One thousand two hundred fifty pesos and 50/100 only")]
    [InlineData(0.5, "Zero pesos and 50/100 only")]
    [InlineData(12.34, "Twelve pesos and 34/100 only")]
    [InlineData(1000000.01, "One million pesos and 01/100 only")]
    [InlineData(2345678.9, "Two million three hundred forty-five thousand six hundred seventy-eight pesos and 90/100 only")]
    public void AnAmount_IsWrittenInWordsTheWayAReceiptDoes(double amount, string expected)
    {
        AmountInWords.Pesos((decimal)amount).Should().Be(expected);
    }

    [Fact]
    public void AnAmountInWords_CannotBeNegative()
    {
        var act = () => AmountInWords.Pesos(-1m);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TheBusinessDate_IsThePhilippineDate_NotTheUtcOne()
    {
        var earlyMorningInManila = new FixedClock(DateTimeOffset.Parse("2026-12-17T20:30:00Z"));   // 04:30 on Dec 18 in Manila

        LocalClock.Today(earlyMorningInManila).Should().Be(new DateOnly(2026, 12, 18));
        LocalClock.Today(new FixedClock(DateTimeOffset.Parse("2026-12-18T08:00:00Z"))).Should().Be(new DateOnly(2026, 12, 18));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
