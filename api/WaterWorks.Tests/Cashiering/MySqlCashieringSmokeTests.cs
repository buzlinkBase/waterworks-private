using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Cashiering;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Cashiering;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlCashieringSmokeTests
{
    [Fact]
    public async Task ReceiveReverseAndClose_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("eeeeeeee-0000-0000-0000-00000000000e"));
        var c = await CashieringTests.SetUpAsync(l);

        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(100m), default);
        var first = await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 150m, null, null, null, "k1"), default);
        var again = await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 150m, null, null, null, "k1"), default);
        (first.ReceiptNumber, again.Repeated, again.Id).Should().Be(("00000001", true, first.Id));
        var second = await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Check.Id, 400m, null, "CHK-1", null, "k2"), default);
        (second.AdvanceAmount, second.BalanceAfter).Should().Be((72m, -72m));

        await l.Cashiering.ReverseAsync(second.Id, new ReversePaymentRequest("Bounced"), default);
        (await l.Receivables.GetDueAsync(c.Ana.Id, default)).Balance.Should().Be(328m);
        (await l.Db.Payments.CountAsync()).Should().Be(2);

        var closed = await l.Cashiering.CloseSessionAsync(new CloseSessionRequest(250m, null), default);
        (closed.ExpectedCash, closed.Variance).Should().Be((250m, 0m));
        (await l.Cashiering.GetCollectionsAsync(new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 18), default)).Total.Should().Be(150m);
    }
}
