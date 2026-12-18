using WaterWorks.Core.Discounts;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Discounts;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlDiscountSmokeTests
{
    [Fact]
    public async Task TypesAndEnrollments_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("ffffffff-0000-0000-0000-00000000000f"));
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var type = await l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SENIOR", "Senior citizen", WaterWorks.Domain.Entities.DiscountMethod.Percent, 5m, 30m, ["ID"], 12, true), default);

        var e = await l.Discounts.EnrollAsync(new EnrollRequest(ana.Id, type.Id, ["ID"], null), default);
        var approved = await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(null, null), default);

        approved.Status.Should().Be("Approved");
        (await l.Discounts.SearchAsync(new EnrollmentQuery(Status: "Approved", Search: "reyes"), default)).Total.Should().Be(1);
        var again = () => l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("senior", "Another", WaterWorks.Domain.Entities.DiscountMethod.Fixed, 1m, null, null, 1, true), default);
        await again.Should().ThrowAsync<WaterWorks.Core.Common.RuleException>();
    }
}
