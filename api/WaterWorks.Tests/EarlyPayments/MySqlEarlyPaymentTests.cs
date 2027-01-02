using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.EarlyPayments;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Cashiering;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.EarlyPayments;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlEarlyPaymentTests
{
    [Fact]
    public async Task TheIncentive_IsCreditedTakenBackAndCountedInTheNextBill_OnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("88888888-0000-0000-0000-000000000008"));
        var s = await PenaltyTests.SetUpAsync(none: true, existing: l);
        await new EarlyPaymentService(l.Uow).SaveAsync(null, new EarlyPaymentRequest("Early payment incentive", true, EarlyPaymentTiming.BeforeDueDate, 2, EarlyPaymentMethod.Percent, 2m, null, null,
            new DateOnly(2026, 12, 1), null), default);
        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var payment = await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(s.Ana.Id, s.Cash.Id, 378m, null, null, null, "k"), default);
        (payment.EarlyPaymentCredit, payment.BalanceAfter).Should().Be((7.56m, -7.56m));
        await l.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Bounced"), default);
        (await l.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(378m);
        var restored = await l.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest("Wrong receipt"), default);
        (restored.EarlyPaymentCredit, restored.BalanceAfter).Should().Be((7.56m, -7.56m));
        await l.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Bounced after all"), default);
        (await l.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(378m);

        await l.Billers.CommitAsync(BillerPaymentTests.File(BillerPaymentTests.Row(2, s.Ana.AccountNo, "378")), default);
        (await l.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.EarlyPayment)).Should().Be(2, "one was taken back, one stands");

        var january = await PenaltyTests.OnlyBillAsync(l, await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m));
        (january.TotalDue, january.Remarks!.EarlyCredited).Should().Be((142.44m, 7.56m));
    }
}
