using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Readings;

public class ReadingTests
{
    private static readonly DateOnly Install = new(2026, 1, 1);

    private sealed record Setup(Location L, RouteDto Route, ConsumerDetail Ana, BillingPeriod Dec, BillingPeriod Jan, BillingPeriod Nov);

    private static async Task<Setup> SetUpAsync(decimal initial = 100m)
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, Install, initial), default);
        async Task<BillingPeriod> Period(int y, int m) { var p = await l.Periods.CreateAsync(y, m, default); return await l.Db.BillingPeriods.FindAsync(p.Id) ?? throw new InvalidOperationException(); }
        return new Setup(l, route, ana, await Period(2026, 12), await Period(2027, 1), await Period(2026, 11));
    }

    private static CaptureEntry Read(Guid consumer, decimal? current, string? reason = null, Guid? uuid = null) => new(consumer, current, null, null, reason, uuid);

    private static async Task<CaptureOutcome> CaptureOneAsync(Location l, Guid period, CaptureEntry entry) =>
        (await l.Readings.CaptureAsync(new CaptureRequest(period, [entry]), default)).Single();

    [Fact]
    public async Task TheFirstReading_StartsFromTheMetersInitialReading()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;

        var outcome = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 112.5m));

        (outcome.PreviousReading, outcome.CurrentReading, outcome.Consumption, outcome.State).Should().Be((100m, 112.5m, 12.5m, "Entered"));
        outcome.Flags.Should().BeEmpty();
    }

    private static async Task CorrectStartAsync(Setup s, decimal reading, DateOnly? on = null) =>
        await s.L.Meters.CorrectInstallationAsync((await s.L.Db.MeterAssignments.AsNoTracking().SingleAsync()).Id, new CorrectInstallationRequest(on ?? Install, reading), default);

    [Fact]
    public async Task CorrectingTheStartingReading_WorksOutTheReadingsNotYetApprovedAgain()
    {
        var s = await SetUpAsync(initial: 78951m);
        await using var _ = s.L;
        (await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, 7900m))).Flags.Should().Contain("BelowPrevious");
        await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 7912m));

        await CorrectStartAsync(s, 7895m);

        (await s.L.Db.MeterAssignments.AsNoTracking().SingleAsync()).InitialReading.Should().Be(7895m);
        var rows = await s.L.Db.Readings.AsNoTracking().OrderBy(r => r.CurrentReading).ToListAsync();
        rows.Select(r => (r.PreviousReading, r.Consumption, r.Flags)).Should().Equal((7895m, 5m, ReadingFlags.None), (7900m, 12m, ReadingFlags.None));
    }

    [Fact]
    public async Task TheStartingReading_CannotChange_WhileAReadingFromItIsApproved()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        var id = (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 112m))).ReadingId!.Value;
        await s.L.Readings.ApproveAsync([id], default);

        await FluentActions.Awaiting(() => CorrectStartAsync(s, 90m)).Should().ThrowAsync<RuleException>().WithMessage("*December 2026 is already approved*");
        s.L.Db.ChangeTracker.Clear();
        await s.L.Readings.RejectAsync([id], "Wrong start", default);
        await CorrectStartAsync(s, 90m);

        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 112m))).Consumption.Should().Be(22m);
    }

    [Fact]
    public async Task TheInstalledDate_CanBeCorrected_EvenWhenAReadingIsApproved_ButNotPastIt()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        var entry = new CaptureEntry(s.Ana.Id, 112m, new DateOnly(2026, 12, 5), null, null, null);
        await s.L.Readings.ApproveAsync([(await CaptureOneAsync(s.L, s.Dec.Id, entry)).ReadingId!.Value], default);

        await CorrectStartAsync(s, 100m, new DateOnly(2026, 11, 20));

        (await s.L.Db.MeterAssignments.AsNoTracking().SingleAsync()).FromDate.Should().Be(new DateOnly(2026, 11, 20));
        await FluentActions.Awaiting(() => CorrectStartAsync(s, 100m, new DateOnly(2026, 12, 6))).Should().ThrowAsync<RuleException>().WithMessage("*already read on Dec 5, 2026*");
        await FluentActions.Awaiting(() => CorrectStartAsync(s, 100m, new DateOnly(2026, 12, 20))).Should().ThrowAsync<RuleException>().WithMessage("*future*");
    }

    [Fact]
    public async Task TheInstalledDate_CannotBeBeforeTheLastMeterCameOff()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        var first = await s.L.Db.MeterAssignments.AsNoTracking().SingleAsync();
        await s.L.Meters.UnassignAsync(first.Id, new UnassignMeterRequest(new DateOnly(2026, 12, 1), 100m), default);
        var next = await s.L.Meters.SaveAsync(null, new MeterRequest("M-2", null, null, null), default);
        await s.L.Meters.AssignAsync(s.Ana.Id, new AssignMeterRequest(next.Id, new DateOnly(2026, 12, 10), 0m), default);
        var second = await s.L.Db.MeterAssignments.AsNoTracking().SingleAsync(a => a.ToDate == null);

        Task Correct(DateOnly on) => s.L.Meters.CorrectInstallationAsync(second.Id, new CorrectInstallationRequest(on, 0m), default);

        await FluentActions.Awaiting(() => Correct(new DateOnly(2026, 11, 30))).Should().ThrowAsync<RuleException>().WithMessage("*before Dec 1, 2026*");
        await Correct(new DateOnly(2026, 12, 1));
    }

    [Fact]
    public async Task TheStartingReading_IsRefused_WhenNegative_TooFine_OrTheMeterIsOff()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;

        await FluentActions.Awaiting(() => CorrectStartAsync(s, -1m)).Should().ThrowAsync<RuleException>().WithMessage("*negative*");
        await FluentActions.Awaiting(() => CorrectStartAsync(s, 1.2345m)).Should().ThrowAsync<RuleException>().WithMessage("*three decimals*");
        var assignment = await s.L.Db.MeterAssignments.SingleAsync();
        await s.L.Meters.UnassignAsync(assignment.Id, new UnassignMeterRequest(new DateOnly(2026, 12, 1), 100m), default);
        await FluentActions.Awaiting(() => CorrectStartAsync(s, 90m)).Should().ThrowAsync<RuleException>().WithMessage("*already removed*");
    }

    [Fact]
    public async Task TheNextReading_StartsFromTheLastOne_NotFromTheMeterStart()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, 108m));
        await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 120m));

        var jan = await CaptureOneAsync(s.L, s.Jan.Id, Read(s.Ana.Id, 131m));

        (jan.PreviousReading, jan.Consumption).Should().Be((120m, 11m));
        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 121m))).PreviousReading.Should().Be(108m, "a period's previous reading is the one before that period");
    }

    [Fact]
    public async Task ReadingAgain_ReplacesTheEntry_NeverAddsASecondOne()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 130m));

        var corrected = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 125m));

        corrected.Consumption.Should().Be(25m);
        (await s.L.Db.Readings.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task AReadingBelowThePreviousOne_IsFlagged_HasNoConsumption_AndCannotBeApproved()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;

        var outcome = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 90m));

        outcome.Consumption.Should().BeNull();
        outcome.Flags.Should().Equal("BelowPrevious");
        var approval = (await s.L.Readings.ApproveAsync([outcome.ReadingId!.Value], default)).Single();
        approval.Done.Should().BeFalse();
        approval.Error.Should().Contain("below the previous");
    }

    [Fact]
    public async Task ZeroUse_IsFlagged()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;

        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 100m))).Flags.Should().Equal("Zero");
    }

    [Fact]
    public async Task UseFarAboveTheConsumersAverage_IsFlagged_ButNotForASmallJump()
    {
        var s = await SetUpAsync(initial: 0m);
        await using var _ = s.L;
        // Three approved months of 10 m³ each: the average is 10.
        var months = new[] { (2026, 8, 10m), (2026, 9, 20m), (2026, 10, 30m) };
        decimal reading = 0;
        foreach (var (y, m, total) in months)
        {
            var p = await s.L.Periods.CreateAsync(y, m, default);
            reading = total;
            var o = await CaptureOneAsync(s.L, p.Id, Read(s.Ana.Id, reading));
            await s.L.Readings.ApproveAsync([o.ReadingId!.Value], default);
        }

        var high = await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, reading + 25m));  // 25 > 2 × 10 and ≥ 10
        high.Flags.Should().Equal("HighConsumption");

        var ok = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, reading + 25m + 15m)); // 15 < 2 × 10 is false? 15 ≤ 20
        ok.Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task ASmallConsumersJump_BelowTheMinimumVolume_IsNotFlagged()
    {
        var s = await SetUpAsync(initial: 0m);
        await using var _ = s.L;
        var p = await s.L.Periods.CreateAsync(2026, 10, default);
        var o = await CaptureOneAsync(s.L, p.Id, Read(s.Ana.Id, 2m));          // average 2
        await s.L.Readings.ApproveAsync([o.ReadingId!.Value], default);

        // 8 is four times the average but under the 10 m³ minimum.
        (await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, 10m))).Flags.Should().BeEmpty();
    }

    [Fact]
    public async Task TheLocationCanChangeWhatCountsAsHigh()
    {
        var s = await SetUpAsync(initial: 0m);
        await using var _ = s.L;
        var p = await s.L.Periods.CreateAsync(2026, 10, default);
        var o = await CaptureOneAsync(s.L, p.Id, Read(s.Ana.Id, 10m));
        await s.L.Readings.ApproveAsync([o.ReadingId!.Value], default);
        s.L.Db.LocationSettings.Add(new LocationSetting { Key = ReadingSettings.HighFactor, Value = "1.5" });
        await s.L.Db.SaveChangesAsync();

        (await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, 10m + 16m))).Flags.Should().Equal("HighConsumption");
    }

    [Fact]
    public async Task AMeterNotRead_IsRecordedWithItsReason()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        var outcome = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, null, "No access"));

        (outcome.State, outcome.Consumption).Should().Be(("Unread", null));
        var row = (await s.L.Readings.GetSheetAsync(s.Dec.Id, s.Route.Id, default)).Rows.Single();
        (row.State, row.UnreadReason).Should().Be(("Unread", "No access"));
        // Reading it later replaces the "unread".
        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).State.Should().Be("Entered");
    }

    [Fact]
    public async Task AnEntryNeedsAReadingOrAReason_AndNoNegativeNumbers()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, null))).Error.Should().Contain("Enter the reading, or say why");
        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, -1m))).Error.Should().Contain("can't be negative");
        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 1.2345m))).Error.Should().Contain("three decimals");
    }

    [Fact]
    public async Task OneBadEntry_DoesNotStopTheOthers()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var noMeter = await s.L.AddConsumerAsync("Ben", s.Route);

        var outcomes = await s.L.Readings.CaptureAsync(new CaptureRequest(s.Dec.Id, [Read(noMeter.Id, 5m), Read(s.Ana.Id, 110m)]), default);

        outcomes.Single(o => o.Error is not null).Error.Should().Be("This consumer has no meter.");
        outcomes.Single(o => o.Error is null).Consumption.Should().Be(10m);
        (await s.L.Db.Readings.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ARetriedUpload_WithTheSameClientUuid_StoresTheReadingOnce()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var uuid = Guid.NewGuid();

        var first = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m, uuid: uuid));
        var retry = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m, uuid: uuid));

        retry.ReadingId.Should().Be(first.ReadingId);
        (await s.L.Db.Readings.CountAsync()).Should().Be(1);
        (await s.L.Db.Readings.SingleAsync()).Source.Should().Be(ReadingSource.Mobile);
    }

    [Fact]
    public async Task ADisconnectedConsumer_OrOneInALockedPeriod_IsNotRead()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var consumer = await s.L.Db.Consumers.FindAsync(s.Ana.Id);
        consumer!.ConsumerState = ConsumerStatus.Disconnected;
        await s.L.Db.SaveChangesAsync();
        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).Error.Should().Contain("disconnected");

        await s.L.Periods.SetLockedAsync(s.Dec.Id, true, default);
        var locked = () => s.L.Readings.CaptureAsync(new CaptureRequest(s.Dec.Id, [Read(s.Ana.Id, 110m)]), default);
        await locked.Should().ThrowAsync<RuleException>().WithMessage("*is locked*");
    }

    [Fact]
    public async Task AReplacedMeter_StartsFromItsOwnInitialReading()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, 140m));
        var assignment = (await s.L.Consumers.GetAsync(s.Ana.Id, false, default)).Meters.Single();
        // Taking it off charges its last usage, so there must be a rate.
        await s.L.Rates.SaveAsync(null, new WaterWorks.Core.Rates.RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new WaterWorks.Core.Rates.RateTierRequest((await s.L.ResidentialAsync()).Id, null, null, 18m, 0m)]), default);
        await s.L.Meters.UnassignAsync(assignment.AssignmentId, new UnassignMeterRequest(new DateOnly(2026, 11, 20), 145m, true), default);
        var fresh = await s.L.Meters.SaveAsync(null, new MeterRequest("M-2", null, "1/2", null), default);
        await s.L.Meters.AssignAsync(s.Ana.Id, new AssignMeterRequest(fresh.Id, new DateOnly(2026, 11, 20), 0m), default);

        var outcome = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 9m));

        (outcome.PreviousReading, outcome.Consumption).Should().Be((0m, 9m));
        outcome.Flags.Should().BeEmpty();
    }

    // ── The sheet ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheSheet_ListsActiveConsumersInReadingOrder_WithWhatToCompareAgainst()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        var ben = await s.L.AddConsumerAsync("Ben", s.Route);
        var closed = await s.L.AddConsumerAsync("Cora", s.Route);
        (await s.L.Db.Consumers.FindAsync(closed.Id))!.ConsumerState = ConsumerStatus.Closed;
        await s.L.Db.SaveChangesAsync();
        var first = await CaptureOneAsync(s.L, s.Nov.Id, Read(s.Ana.Id, 110m));
        await s.L.Readings.ApproveAsync([first.ReadingId!.Value], default);

        var sheet = await s.L.Readings.GetSheetAsync(s.Dec.Id, s.Route.Id, default);

        sheet.Rows.Select(r => r.Name).Should().Equal("Ana", "Ben");
        var ana = sheet.Rows[0];
        (ana.PreviousReading, ana.AverageConsumption, ana.HasMeter, ana.State, ana.MeterNo).Should().Be((110m, 10m, true, "None", "M-1"));
        var noMeter = sheet.Rows[1];
        (noMeter.HasMeter, noMeter.PreviousReading).Should().Be((false, null));
        ben.AccountNo.Should().Be(noMeter.AccountNo);
        sheet.Period.Name.Should().Be("December 2026");
    }

    [Fact]
    public async Task Find_LooksOnEveryRoute_ByAccountNameOrMeter_AmongActiveConsumers()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        var far = await s.L.AddRouteAsync("San Roque", "Zone 9", "Route Z");
        var ben = await s.L.AddConsumerAsync("Ben Anason", far, "ZZ-77");
        var closed = await s.L.AddConsumerAsync("Anabel", far);
        (await s.L.Db.Consumers.FindAsync(closed.Id))!.ConsumerState = ConsumerStatus.Closed;
        await s.L.Db.SaveChangesAsync();
        await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 130m));
        async Task<IReadOnlyList<SheetRow>> Find(string? text) => (await s.L.Readings.FindAsync(s.Dec.Id, text, default)).Rows;

        var both = await Find("Ana");
        both.Select(r => r.Name).Should().Equal("Ana", "Ben Anason");
        (both[0].PreviousReading, both[0].CurrentReading, both[0].State).Should().Be((100m, 130m, "Entered"));
        both[1].RouteName.Should().Be("San Roque · Zone 9 · Route Z");
        (await Find(" Z-7 ")).Single().ConsumerId.Should().Be(ben.Id);
        (await Find("M-1")).Single().ConsumerId.Should().Be(s.Ana.Id);
        (await Find("nobody")).Should().BeEmpty();
        (await Find(" ")).Should().BeEmpty("nothing was asked for");
    }

    [Fact]
    public async Task Find_StopsAtFifty_AndSaysThereAreMore()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        for (var i = 0; i < 50; i++) await s.L.AddConsumerAsync($"Cruz {i}", s.Route);
        var exact = await s.L.Readings.FindAsync(s.Dec.Id, "Cruz", default);
        (exact.Rows.Count, exact.More).Should().Be((50, false));
        await s.L.AddConsumerAsync("Cruz 50", s.Route);
        var many = await s.L.Readings.FindAsync(s.Dec.Id, "Cruz", default);
        (many.Rows.Count, many.More).Should().Be((50, true));
    }

    [Fact]
    public async Task TheSheet_ShowsWhatWasAlreadyEntered()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 100m));

        var row = (await s.L.Readings.GetSheetAsync(s.Dec.Id, s.Route.Id, default)).Rows.Single();

        (row.State, row.CurrentReading, row.Consumption).Should().Be(("Entered", 100m, 0m));
        row.Flags.Should().Equal("Zero");
    }

    // ── Review ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ApprovingAReading_RecordsWhoDidIt_AndIsHarmlessTwice()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var id = (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).ReadingId!.Value;

        (await s.L.Readings.ApproveAsync([id], default)).Single().Done.Should().BeTrue();
        (await s.L.Readings.ApproveAsync([id], default)).Single().Done.Should().BeTrue();

        var stored = await s.L.Db.Readings.SingleAsync();
        (stored.ReadingState, stored.ReviewedBy).Should().Be((ReadingStatus.Approved, s.L.User.UserId));
        stored.ReviewedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task AnApprovedReading_CannotBeOverwritten_UntilItIsRejected()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var id = (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).ReadingId!.Value;
        await s.L.Readings.ApproveAsync([id], default);

        (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 115m))).Error.Should().Contain("already approved");

        var rejected = (await s.L.Readings.RejectAsync([id], "Photo does not match", default)).Single();
        rejected.Done.Should().BeTrue();
        var again = await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 115m));
        (again.State, again.Consumption).Should().Be(("Entered", 15m));
        (await s.L.Db.Readings.SingleAsync()).RejectionReason.Should().BeNull();
    }

    [Fact]
    public async Task RejectingNeedsAReason()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var id = (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).ReadingId!.Value;

        var act = () => s.L.Readings.RejectAsync([id], "  ", default);

        await act.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
    }

    [Fact]
    public async Task ReviewInABatch_ReportsEachReadingSeparately()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var good = (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).ReadingId!.Value;

        var outcomes = await s.L.Readings.ApproveAsync([good, Guid.NewGuid()], default);

        outcomes.Select(o => o.Done).Should().Equal(true, false);
        outcomes[1].Error.Should().Contain("not found");
    }

    [Fact]
    public async Task ALockedPeriod_CannotBeReviewed()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var id = (await CaptureOneAsync(s.L, s.Dec.Id, Read(s.Ana.Id, 110m))).ReadingId!.Value;
        await s.L.Periods.SetLockedAsync(s.Dec.Id, true, default, "Test");

        (await s.L.Readings.ApproveAsync([id], default)).Single().Error.Should().Contain("is locked");
    }

    [Fact]
    public async Task TheList_FiltersByPeriodPlaceStateAndFlags()
    {
        var s = await SetUpAsync(initial: 100m);
        await using var _ = s.L;
        var ben = await s.L.AddConsumerAsync("Ben", s.Route);
        var meter = await s.L.Meters.SaveAsync(null, new MeterRequest("M-2", null, null, null), default);
        await s.L.Meters.AssignAsync(ben.Id, new AssignMeterRequest(meter.Id, Install, 0m), default);
        await s.L.Readings.CaptureAsync(new CaptureRequest(s.Dec.Id, [Read(s.Ana.Id, 100m), Read(ben.Id, 12m)]), default); // Ana: zero use (flagged)

        (await s.L.Readings.SearchAsync(new ReadingQuery(PeriodId: s.Dec.Id), default)).Total.Should().Be(2);
        (await s.L.Readings.SearchAsync(new ReadingQuery(PeriodId: s.Dec.Id, FlaggedOnly: true), default)).Items.Single().Name.Should().Be("Ana");
        (await s.L.Readings.SearchAsync(new ReadingQuery(PeriodId: s.Jan.Id), default)).Total.Should().Be(0);
        (await s.L.Readings.SearchAsync(new ReadingQuery(RouteId: s.Route.Id, State: ReadingStatus.Entered, Search: "Ben"), default)).Items.Single().Consumption.Should().Be(12m);
        (await s.L.Readings.SearchAsync(new ReadingQuery(State: ReadingStatus.Approved), default)).Total.Should().Be(0);
    }

    [Fact]
    public async Task AnotherLocation_NeverSeesTheReadings()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var route = await a.AddRouteAsync();
        var ana = await a.AddConsumerAsync("Ana", route);
        var meter = await a.Meters.SaveAsync(null, new MeterRequest("M-1", null, null, null), default);
        await a.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, Install, 0m), default);
        var period = await a.Periods.CreateAsync(2026, 12, default);
        await a.Readings.CaptureAsync(new CaptureRequest(period.Id, [Read(ana.Id, 5m)]), default);

        (await b.Readings.SearchAsync(new ReadingQuery(), default)).Total.Should().Be(0);
        var sheet = () => b.Readings.GetSheetAsync(period.Id, route.Id, default);
        await sheet.Should().ThrowAsync<NotFoundException>();
        var own = await b.Periods.CreateAsync(2026, 12, default);
        (await b.Readings.FindAsync(own.Id, "Ana", default)).Rows.Should().BeEmpty();
    }
}
