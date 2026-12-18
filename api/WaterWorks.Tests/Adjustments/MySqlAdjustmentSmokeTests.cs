using WaterWorks.Core.Adjustments;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Adjustments;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlAdjustmentSmokeTests
{
    [Fact]
    public async Task ARequestAndItsApproval_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("88888888-0000-0000-0000-000000000008"));
        var s = await PenaltyTests.SetUpAsync(none: true, existing: l);
        var request = await l.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, null, MemoKind.Credit, AdjustmentCategory.Goodwill, 25m, "Goodwill"), default);
        l.User.UserId = Guid.NewGuid();

        var approved = await l.Adjustments.ApproveAsync(request.Id, default);

        (approved.MemoNumber, (await l.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance).Should().Be(("CM-000001", 353m));
    }
}
