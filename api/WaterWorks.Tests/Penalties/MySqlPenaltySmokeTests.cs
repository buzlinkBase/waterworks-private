using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Penalties;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlPenaltySmokeTests
{
    [Fact]
    public async Task AnOverdueBill_IsPenalisedAndPosted_OnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("99999999-0000-0000-0000-000000000009"));
        var s = await PenaltyTests.SetUpAsync(existing: l);

        var run = await PenaltyTests.BillMonthAsync(s, 2027, 1, 130m);
        var bill = await PenaltyTests.OnlyBillAsync(l, run);
        bill.Lines.Single(x => x.Kind == BillLineKind.Penalty).Amount.Should().Be(37.80m);

        await l.BillRuns.PostAsync(run.Id, default);
        (await l.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(565.80m);
    }
}
