using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Periods;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Periods;

public class PeriodTests
{
    // The test clock is 2026-12-18.
    private static ScheduleRequest Dates(Guid zone, int month = 12, string? reader = "Juan") =>
        new(zone, reader, new DateOnly(2026, month, 1), new DateOnly(2026, month, 5), new DateOnly(2026, month, 8),
            new DateOnly(2026, month, 20), new DateOnly(2026, month, 25), new DateOnly(2026, month, 28));

    [Fact]
    public async Task APeriodIsCreatedOncePerMonth_WithinSensibleYears()
    {
        await using var l = await Location.CreateAsync();

        var created = await l.Periods.CreateAsync(2026, 12, default);
        created.Name.Should().Be("December 2026");

        var again = () => l.Periods.CreateAsync(2026, 12, default);
        var badMonth = () => l.Periods.CreateAsync(2026, 13, default);
        var farYear = () => l.Periods.CreateAsync(2040, 1, default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already exists*");
        await badMonth.Should().ThrowAsync<RuleException>();
        await farYear.Should().ThrowAsync<RuleException>().WithMessage("*year must be between*");
    }

    [Fact]
    public async Task ThePeriodList_ShowsHowManyActiveZonesAreScheduled()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync("Poblacion", "Zone 1");
        await l.AddRouteAsync("Poblacion", "Zone 2", "Route B");
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(period.Id, Dates(route.ZoneId), default);

        var listed = (await l.Periods.ListAsync(default)).Single();

        (listed.ScheduledZones, listed.ActiveZones).Should().Be((1, 2));
        var detail = await l.Periods.GetAsync(period.Id, default);
        detail.Zones.Select(z => (z.ZoneName, z.Schedule is not null)).Should().Equal(("Zone 1", true), ("Zone 2", false));
    }

    [Fact]
    public async Task TheDatesOfASchedule_MustFollowTheOrderOfTheBillingCycle()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var period = await l.Periods.CreateAsync(2026, 12, default);
        var ok = Dates(route.ZoneId);

        var reading = () => l.Periods.SaveScheduleAsync(period.Id, ok with { ReadingTo = ok.ReadingFrom.AddDays(-1) }, default);
        var bill = () => l.Periods.SaveScheduleAsync(period.Id, ok with { BillDate = ok.ReadingTo.AddDays(-1) }, default);
        var due = () => l.Periods.SaveScheduleAsync(period.Id, ok with { DueDate = ok.BillDate.AddDays(-1) }, default);
        var penalty = () => l.Periods.SaveScheduleAsync(period.Id, ok with { PenaltyDate = ok.DueDate.AddDays(-1) }, default);
        var cut = () => l.Periods.SaveScheduleAsync(period.Id, ok with { DisconnectionDate = ok.PenaltyDate.AddDays(-1) }, default);

        await reading.Should().ThrowAsync<RuleException>().WithMessage("*last day of reading*");
        await bill.Should().ThrowAsync<RuleException>().WithMessage("*bill date*");
        await due.Should().ThrowAsync<RuleException>().WithMessage("*due date*");
        await penalty.Should().ThrowAsync<RuleException>().WithMessage("*penalty date*");
        await cut.Should().ThrowAsync<RuleException>().WithMessage("*disconnection date*");
    }

    [Fact]
    public async Task SavingTwiceForAZone_UpdatesItsSchedule()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(period.Id, Dates(route.ZoneId, reader: "Juan"), default);

        var second = await l.Periods.SaveScheduleAsync(period.Id, Dates(route.ZoneId, reader: "Maria"), default);

        second.ReaderName.Should().Be("Maria");
        (await l.Db.ReadingSchedules.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task CopyForward_MovesEachZonesLastScheduleToTheNewMonth_AndNamesZonesWithNothingToCopy()
    {
        await using var l = await Location.CreateAsync();
        var one = await l.AddRouteAsync("Poblacion", "Zone 1");
        await l.AddRouteAsync("Poblacion", "Zone 2", "Route B");
        var december = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(december.Id, Dates(one.ZoneId), default);
        var january = await l.Periods.CreateAsync(2027, 1, default);

        var result = await l.Periods.CopyForwardAsync(january.Id, default);

        result.Created.Should().Be(1);
        result.NeedDates.Should().Equal("Zone 2 (Poblacion)");
        var copied = (await l.Periods.GetAsync(january.Id, default)).Zones.Single(z => z.ZoneId == one.ZoneId).Schedule!;
        (copied.ReadingFrom, copied.DueDate, copied.DisconnectionDate, copied.ReaderName)
            .Should().Be((new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 20), new DateOnly(2027, 1, 28), "Juan"));
        // Running it again changes nothing.
        (await l.Periods.CopyForwardAsync(january.Id, default)).Created.Should().Be(0);
    }

    [Fact]
    public async Task CopyForward_KeepsAnEndOfMonthDateInsideTheShorterMonth()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var january = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(january.Id, Dates(route.ZoneId) with { PenaltyDate = new DateOnly(2026, 12, 31), DisconnectionDate = new DateOnly(2026, 12, 31) }, default);
        var next = await l.Periods.CreateAsync(2027, 2, default);

        await l.Periods.CopyForwardAsync(next.Id, default);

        var copied = (await l.Periods.GetAsync(next.Id, default)).Zones.Single().Schedule!;
        copied.PenaltyDate.Should().Be(new DateOnly(2027, 2, 28));
    }

    [Fact]
    public async Task ANewPeriod_CanTakeEachZonesPreviousSchedule()
    {
        await using var l = await Location.CreateAsync();
        var one = await l.AddRouteAsync("Poblacion", "Zone 1");
        await l.AddRouteAsync("Poblacion", "Zone 2", "Route B");
        var december = await l.Periods.CreateAsync(2026, 12, default, copySchedules: true);
        december.Zones.Should().OnlyContain(z => z.Schedule == null);
        await l.Periods.SaveScheduleAsync(december.Id, Dates(one.ZoneId), default);

        var january = await l.Periods.CreateAsync(2027, 1, default, copySchedules: true);

        var copied = january.Zones.Single(z => z.ZoneId == one.ZoneId).Schedule!;
        (copied.ReadingFrom, copied.BillDate, copied.ReaderName).Should().Be((new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 8), "Juan"));
        january.Zones.Single(z => z.ZoneId != one.ZoneId).Schedule.Should().BeNull();
    }

    [Fact]
    public async Task AnEndOfMonthDate_ComesBackAfterAShorterMonth()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var december = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(december.Id, Dates(route.ZoneId) with { DisconnectionDate = new DateOnly(2026, 12, 31) }, default);

        var cuts = new List<DateOnly>();
        for (var month = 1; month <= 5; month++)
            cuts.Add((await l.Periods.CreateAsync(2027, month, default, copySchedules: true)).Zones.Single().Schedule!.DisconnectionDate);

        cuts.Select(d => d.Day).Should().Equal(31, 28, 31, 30, 31);
    }

    [Fact]
    public async Task ARestoredEndOfMonthDate_NeverPassesADateChangedByHand()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var january = await l.Periods.CreateAsync(2027, 1, default);
        DateOnly Jan(int day) => new(2027, 1, day);
        await l.Periods.SaveScheduleAsync(january.Id, new ScheduleRequest(route.ZoneId, null, Jan(1), Jan(5), Jan(8), Jan(20), Jan(31), new DateOnly(2027, 2, 5)), default);
        var february = await l.Periods.CreateAsync(2027, 2, default, copySchedules: true);
        var s = february.Zones.Single().Schedule!;
        await l.Periods.SaveScheduleAsync(february.Id, new ScheduleRequest(route.ZoneId, null, s.ReadingFrom, s.ReadingTo, s.BillDate, s.DueDate, s.PenaltyDate, new DateOnly(2027, 2, 28)), default);

        var march = (await l.Periods.CreateAsync(2027, 3, default, copySchedules: true)).Zones.Single().Schedule!;

        (march.PenaltyDate, march.DisconnectionDate).Should().Be((new DateOnly(2027, 3, 28), new DateOnly(2027, 3, 28)));
    }

    [Fact]
    public async Task ALockedPeriod_CannotHaveItsScheduleChanged_UntilUnlocked()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SetLockedAsync(period.Id, true, default);

        var save = () => l.Periods.SaveScheduleAsync(period.Id, Dates(route.ZoneId), default);
        var copy = () => l.Periods.CopyForwardAsync(period.Id, default);
        await save.Should().ThrowAsync<RuleException>().WithMessage("*is locked*");
        await copy.Should().ThrowAsync<RuleException>().WithMessage("*is locked*");

        (await l.Periods.SetLockedAsync(period.Id, false, default, "Correcting a schedule")).IsLocked.Should().BeFalse();
        await l.Periods.SaveScheduleAsync(period.Id, Dates(route.ZoneId), default);
    }
}
