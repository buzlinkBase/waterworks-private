using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

public class MeterTests
{
    private static readonly DateOnly Day = new(2026, 12, 1);

    private static async Task<(Location, ConsumerDetail, MeterListItem)> SetUpAsync()
    {
        var l = await Location.CreateAsync();
        var consumer = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        return (l, consumer, meter);
    }

    [Fact]
    public async Task AMeterNumber_IsUnique()
    {
        await using var l = await Location.CreateAsync();
        await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, null, null), default);

        var duplicate = () => l.Meters.SaveAsync(null, new MeterRequest("M-1", null, null, null), default);

        await duplicate.Should().ThrowAsync<RuleException>().WithMessage("*already exists*");
    }

    [Fact]
    public async Task AssigningAMeter_InstallsIt_AndRecordsWhereItStarted()
    {
        var (l, consumer, meter) = await SetUpAsync();
        await using var _ = l;

        await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(meter.Id, Day, 125.5m), default);

        var detail = await l.Consumers.GetAsync(consumer.Id, false, default);
        detail.Meters.Should().ContainSingle().Which.Should().Match<MeterHistoryItem>(x => x.MeterNo == "M-1" && x.InitialReading == 125.5m && x.ToDate == null);
        var listed = (await l.Meters.SearchAsync(new MeterQuery(), default)).Items.Single();
        (listed.State, listed.ConsumerName).Should().Be(("Installed", "Ana"));
    }

    [Fact]
    public async Task AMeterIsOnOneConsumer_AndAConsumerHasOneMeter()
    {
        var (l, consumer, meter) = await SetUpAsync();
        await using var _ = l;
        await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(meter.Id, Day, 0), default);
        var other = await l.AddConsumerAsync("Ben", (await l.Structure.GetRoutesAsync(null, default)).Single());
        var spare = await l.Meters.SaveAsync(null, new MeterRequest("M-2", null, null, null), default);

        var takenMeter = () => l.Meters.AssignAsync(other.Id, new AssignMeterRequest(meter.Id, Day, 0), default);
        var secondMeter = () => l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(spare.Id, Day, 0), default);

        await takenMeter.Should().ThrowAsync<RuleException>().WithMessage("*already on another consumer*");
        await secondMeter.Should().ThrowAsync<RuleException>().WithMessage("*already has a meter*");
    }

    [Fact]
    public async Task RemovingAMeter_ClosesTheAssignment_AndFreesTheConsumerForANewOne()
    {
        var (l, consumer, meter) = await SetUpAsync();
        await using var _ = l;
        await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(meter.Id, Day, 100), default);
        var assignment = (await l.Consumers.GetAsync(consumer.Id, false, default)).Meters.Single();

        await l.Meters.UnassignAsync(assignment.AssignmentId, new UnassignMeterRequest(Day.AddDays(30), 140, Defective: true), default);

        (await l.Meters.SearchAsync(new MeterQuery(), default)).Items.Single().State.Should().Be("Defective");
        var replacement = await l.Meters.SaveAsync(null, new MeterRequest("M-2", null, null, null), default);
        await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(replacement.Id, Day.AddDays(30), 0), default);
        (await l.Consumers.GetAsync(consumer.Id, false, default)).Meters.Select(m => m.MeterNo).Should().Equal("M-2", "M-1");
    }

    [Fact]
    public async Task RemovalRules_DateAndReadingCannotGoBackwards()
    {
        var (l, consumer, meter) = await SetUpAsync();
        await using var _ = l;
        await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(meter.Id, Day, 100), default);
        var id = (await l.Consumers.GetAsync(consumer.Id, false, default)).Meters.Single().AssignmentId;

        var early = () => l.Meters.UnassignAsync(id, new UnassignMeterRequest(Day.AddDays(-1), null), default);
        var lowReading = () => l.Meters.UnassignAsync(id, new UnassignMeterRequest(Day, 99), default);

        await early.Should().ThrowAsync<RuleException>().WithMessage("*before the installation*");
        await lowReading.Should().ThrowAsync<RuleException>().WithMessage("*below the initial*");
    }
}
