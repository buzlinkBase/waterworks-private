using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

/// <summary>Ana owes 378.00 and is on the list (see <see cref="DisconnectionTests.SetUpAsync"/>). Today is 18 December 2026.</summary>
public class PaymentPromiseTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static Task<PromiseDto> PromiseAsync(DisconnectionTests.Ctx c, int days, decimal amount = 378m) =>
        c.L.Promises.RecordAsync(c.Ana.Id, new PromiseRequest(Today.AddDays(days), amount, null), default);

    private static async Task<PaymentDto> PayAsync(DisconnectionTests.Ctx c, decimal amount)
    {
        if (await c.L.Cashiering.GetMySessionAsync(default) is null) await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        return await c.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    private static async Task<string> StatusAsync(DisconnectionTests.Ctx c) => (await c.L.Promises.GetAsync(c.Ana.Id, default))[0].Status;

    [Fact]
    public async Task APromise_KeepsThemOffTheList_ThroughTheDay_ThenTheyAreBack_Marked()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var made = await PromiseAsync(c, 5);
        (made.Status, made.Holds, made.Paid).Should().Be(("Waiting", true, 0m));

        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();
        (await c.L.Disconnections.GetNoticesAsync(null, default)).Single().CutFrom.Should().Be(Today.AddDays(6));
        var list = () => c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default);
        await list.Should().ThrowAsync<RuleException>().WithMessage("*promised to pay by December 23, 2026*");

        c.L.Time.Advance(TimeSpan.FromDays(5));
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty("the day promised has not passed");

        c.L.Time.Advance(TimeSpan.FromDays(1));
        (await c.L.Disconnections.GetCandidatesAsync(default)).Single().BrokenPromise.Should().Be(Today.AddDays(5));
        (await StatusAsync(c)).Should().Be("Broken");
        (await list()).Should().ContainSingle();
    }

    [Fact]
    public async Task PaymentsAfterIt_KeepThePromise_EarlierAndReversedOnesDoNot()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        await PayAsync(c, 78m);
        await PromiseAsync(c, 5, 200m);
        (await c.L.Promises.GetAsync(c.Ana.Id, default)).Single().Paid.Should().Be(0m, "that payment came before the promise");

        await PayAsync(c, 50m);
        (await StatusAsync(c)).Should().Be("Waiting");
        var last = await PayAsync(c, 150m);
        (await StatusAsync(c)).Should().Be("Kept");
        await c.L.Cashiering.ReverseAsync(last.Id, new ReversePaymentRequest("Wrong account"), default);
        (await StatusAsync(c)).Should().Be("Waiting");

        await PayAsync(c, 150m);
        c.L.Time.Advance(TimeSpan.FromDays(6));
        (await c.L.Disconnections.GetCandidatesAsync(default)).Single().Should().Match<CandidateDto>(x => x.AmountDue == 100m && x.BrokenPromise == null, "the rest was not promised");
    }

    [Fact]
    public async Task ACancelledPromise_HoldsNothing_AndCanBeMadeAgain()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var made = await PromiseAsync(c, 5);
        var second = () => PromiseAsync(c, 9);
        await second.Should().ThrowAsync<RuleException>().WithMessage("*already promised*");

        (await c.L.Promises.CancelAsync(made.Id, default)).Should().Match<PromiseDto>(p => p.Status == "Cancelled" && !p.Holds && p.CancelledBy != null);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().ContainSingle();
        var again = () => c.L.Promises.CancelAsync(made.Id, default);
        await again.Should().ThrowAsync<RuleException>();
        (await second()).Status.Should().Be("Waiting");
    }

    [Theory]
    [InlineData(-1, 378, "*in the past*")]
    [InlineData(31, 378, "*at most 30 days*")]
    [InlineData(5, 0, "*more than 0*")]
    [InlineData(5, 379, "*owes 378.00*")]
    public async Task APromise_IsChecked(int days, int amount, string message)
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var act = () => PromiseAsync(c, days, amount);
        await act.Should().ThrowAsync<RuleException>().WithMessage(message);
    }

    [Fact]
    public async Task TheLimit_IsTheLocations()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        (await c.L.Promises.GetLimitAsync(default)).DaysAhead.Should().Be(30);
        foreach (var bad in new[] { 0, 91 })
        {
            var act = () => c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, PromiseDays: bad), default);
            await act.Should().ThrowAsync<RuleException>().WithMessage("*1 to 90 days*");
        }

        (await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, PromiseDays: 7), default)).PromiseDays.Should().Be(7);
        (await c.L.Promises.GetLimitAsync(default)).DaysAhead.Should().Be(7);
        var tooFar = () => PromiseAsync(c, 8);
        await tooFar.Should().ThrowAsync<RuleException>().WithMessage("*at most 7 days*");
        var made = await PromiseAsync(c, 7);

        // A shorter limit is for new promises: one already given keeps its day.
        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 0, PromiseDays: 1), default);
        (await c.L.Promises.GetAsync(c.Ana.Id, default)).Single().Should().Match<PromiseDto>(p => p.Holds && p.PromisedOn == made.PromisedOn);
    }

    [Fact]
    public async Task AnOrderInProgress_ComesFirst_AndOtherReasonsAreNotHeld()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        var act = () => PromiseAsync(c, 5);
        await act.Should().ThrowAsync<RuleException>().WithMessage($"{order.OrderNumber} is already in progress*");

        await c.L.Disconnections.CancelAsync(order.Id, default);
        await act();
        (await c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(DisconnectionReason.Violation, "Bypass pipe"), default)).Status.Should().Be("Pending");
    }

    [Fact]
    public async Task AnotherLocation_SeesAndTouchesNothing()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var c = await DisconnectionTests.SetUpAsync(a);
        var made = await PromiseAsync(c, 5);
        (await b.Promises.GetAsync(null, default)).Should().BeEmpty();
        var cancel = () => b.Promises.CancelAsync(made.Id, default);
        await cancel.Should().ThrowAsync<NotFoundException>();
        var record = () => b.Promises.RecordAsync(c.Ana.Id, new PromiseRequest(Today, 1m, null), default);
        await record.Should().ThrowAsync<NotFoundException>();
    }
}
