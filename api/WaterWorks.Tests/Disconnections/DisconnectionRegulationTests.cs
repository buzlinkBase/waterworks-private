using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Setup;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class DisconnectionRegulationTests
{
    // Ana's bill is 20 days past its disconnection date (28 Nov); today is Friday 18 Dec 2026.
    [Fact]
    public async Task TheNoticePeriod_KeepsAConsumerOffTheList_UntilItHasPassed()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);

        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, 30), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty("30 days of notice have not passed");

        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, 19), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);
    }

    [Fact]
    public async Task ServiceIsNotCut_OnANoDisconnectDay()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var saved = await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, 0, "friday, sat; 2026-12-25"), default);
        saved.NoDisconnectDays.Should().Be("Fri, Sat, 2026-12-25");

        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        c.L.User.UserId = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"); c.L.User.Name = "manager@example.com";
        await c.L.Disconnections.ApproveAsync(order.Id, default);

        var friday = () => c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default);
        await friday.Should().ThrowAsync<RuleException>().WithMessage("*not cut on Friday*");

        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, 0, null), default);
        (await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default)).Status.Should().Be("Disconnected");
    }

    [Fact]
    public async Task ANoDisconnectEntry_ThatIsNeitherADayNorADate_IsRefused()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var bad = () => c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, 0, "holiday"), default);
        await bad.Should().ThrowAsync<RuleException>().WithMessage("*is not a weekday*");
    }

    [Fact]
    public async Task TheChecklist_ShowsWhatIsDone_AndWhatIsLeft()
    {
        await using var l = await Location.CreateAsync();
        var items = await new SetupChecklistService(l.Uow).GetAsync(default);
        items.Where(i => i.Required).Should().OnlyContain(i => !i.Done);
        await l.AddRouteAsync();
        await l.AddConsumerAsync("Ana Cruz", await l.AddRouteAsync());
        items = await new SetupChecklistService(l.Uow).GetAsync(default);
        items.Single(i => i.Key == "structure").Done.Should().BeTrue();
        items.Single(i => i.Key == "consumers").Done.Should().BeTrue();
        items.Single(i => i.Key == "rates").Done.Should().BeFalse();
    }
}
