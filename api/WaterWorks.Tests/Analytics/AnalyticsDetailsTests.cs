using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Analytics;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Cashiering;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Analytics;

/// <summary>Ana owes 100.00 from October and a December bill of 378.00 for 21 m³. Today is December 18, 2026.</summary>
public class AnalyticsDetailsTests
{
    private static readonly DateOnly October = new(2026, 10, 1), Today = new(2026, 12, 18);

    private static AnalyticsService Service(Location l) => new(l.Uow, new AgingService(l.Uow, l.Time), l.Time);

    private static LedgerEntry Credit(Guid consumer, decimal amount, DateOnly on) => new() { Id = Guid.CreateVersion7(), ConsumerId = consumer, EntryDate = on, Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = amount };

    private static async Task DueOnAsync(Location l, DateOnly date)
    {
        (await l.Db.Bills.SingleAsync()).DueDate = date;
        await l.Db.SaveChangesAsync();
    }

    [Theory]
    [InlineData(478, 10, true)]
    [InlineData(478, 15, true)]
    [InlineData(478, 16, false)] // a day late
    [InlineData(378, 10, false)] // it covered the older debt first
    public async Task ABill_IsOnTime_OnlyWhenItWasFullyPaidByItsDueDate(decimal amount, int day, bool onTime)
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await DueOnAsync(c.L, new DateOnly(2026, 12, 15));
        c.L.Db.LedgerEntries.Add(Credit(c.Ana.Id, amount, new DateOnly(2026, 12, day)));
        await c.L.Db.SaveChangesAsync();

        var d = await Service(c.L).DetailsAsync(October, Today, default);

        (d.BillsDue, d.BillsOnTime, d.OnTimePercent).Should().Be((1, onTime ? 1 : 0, onTime ? 100m : 0m));
        d.OnTime.Select(p => (p.Month, p.Due, p.Percent)).Should().Equal(("2026-10", 0, null), ("2026-11", 0, null), ("2026-12", 1, onTime ? 100m : 0m));
    }

    [Fact]
    public async Task APaymentReversedLater_WasNotOnTime_AndABillNotYetDueIsNotCounted()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await DueOnAsync(c.L, Today);
        (await Service(c.L).DetailsAsync(October, Today, default)).Should().Match<AnalyticsDetailsDto>(d => d.BillsDue == 0 && d.OnTimePercent == null, "it can still be paid today");

        await DueOnAsync(c.L, new DateOnly(2026, 12, 15));
        var payment = Credit(c.Ana.Id, 478m, new DateOnly(2026, 12, 10));
        c.L.Db.LedgerEntries.AddRange(payment, new LedgerEntry { ConsumerId = c.Ana.Id, EntryDate = Today, Kind = LedgerEntryKind.Reversal, Description = "Bounced", Debit = 478m, ReversesEntryId = payment.Id });
        await c.L.Db.SaveChangesAsync();
        (await Service(c.L).DetailsAsync(October, Today, default)).BillsOnTime.Should().Be(0);
    }

    [Fact]
    public async Task Zones_Routes_Readings_AndWaterUse_AddUp()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var period = await c.L.Db.BillingPeriods.SingleAsync();
        var ana = await c.L.Db.Consumers.SingleAsync();
        var ben = new Consumer { Id = Guid.CreateVersion7(), AccountNo = "B-1", Name = "Ben Cruz", RouteId = ana.RouteId, ClassificationId = ana.ClassificationId, ConsumerState = ConsumerStatus.Active };
        c.L.Db.Consumers.Add(ben);
        c.L.Db.Readings.Add(new Reading { ConsumerId = ben.Id, BillingPeriodId = period.Id, ReadingState = ReadingStatus.Unread, UnreadReason = "Gate locked" });
        await c.L.Db.SaveChangesAsync();

        var d = await Service(c.L).DetailsAsync(October, Today, default);

        d.Zones.Should().ContainSingle().Which.Should().Match<ZoneItem>(z => z.Active == 2 && z.Billed == 378m && z.Collected == 0 && z.Efficiency == 0 && z.Consumption == 21m && z.Owed == 478m);
        d.ArrearsByRoute.Should().ContainSingle().Which.Amount.Should().Be(478m);
        d.Makeup.Sum(m => m.Amount).Should().Be(378m);
        d.UseBands.Single(b => b.Count > 0).Should().Be(new CountItem("20–30 m³", 1));
        d.Readings[^1].Should().Be(new ReadingPoint("2026-12", 1, 1, 50m));
        d.Readings[0].Percent.Should().BeNull();
        d.UnreadReasons.Should().Equal(new CountItem("Gate locked", 1));
    }

    [Fact]
    public async Task Service_CountsCutsReconnectionsAndNewConnections_InTheirOwnMonths()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var (route, kind) = (await c.L.Db.Routes.SingleAsync(), await c.L.ResidentialAsync());
        c.L.Db.DisconnectionOrders.AddRange(
            new DisconnectionOrder { OrderNumber = "1", ConsumerId = c.Ana.Id, OrderState = DisconnectionStatus.Reconnected, DisconnectedOn = new(2026, 11, 5), ReconnectedOn = new(2026, 12, 2) },
            new DisconnectionOrder { OrderNumber = "2", ConsumerId = c.Ana.Id, OrderState = DisconnectionStatus.Reconnected, DisconnectedOn = new(2026, 9, 5), ReconnectedOn = new(2026, 10, 2) },
            new DisconnectionOrder { OrderNumber = "3", ConsumerId = c.Ana.Id, OrderState = DisconnectionStatus.Reconnecting, ReasonKind = DisconnectionReason.AlreadyDisconnected, DisconnectedOn = new(2026, 11, 5) });
        // 5 pm UTC on October 31 is already November 1 here.
        c.L.Db.ServiceApplications.Add(new ServiceApplication { ApplicationNumber = "SA-1", ApplicantName = "Cora", ClassificationId = kind.Id, RouteId = route.Id, ApplicationState = ApplicationStatus.Completed, CompletedAt = new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc) });
        await c.L.Db.SaveChangesAsync();

        (await Service(c.L).DetailsAsync(October, Today, default)).Service.Should().Equal(new ServicePoint("2026-10", 0, 0, 1), new ServicePoint("2026-11", 1, 1, 0), new ServicePoint("2026-12", 0, 0, 1));
    }

    [Fact]
    public async Task TheMonthsBefore_AreComparedDayForDay_WhileAMonthIsStillGoingOn()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        foreach (var (month, day, amount) in new[] { (10, 31, 1m), (11, 18, 10m), (11, 19, 100m), (11, 30, 1000m) })
            c.L.Db.Payments.Add(new Payment { ConsumerId = c.Ana.Id, ChannelId = c.Cash.Id, TransactionDate = new DateOnly(2026, month, day), Amount = amount, ReceiptNumber = $"R{month}{day}", IdempotencyKey = $"k{month}{day}" });
        await c.L.Db.SaveChangesAsync();

        var december = await Service(c.L).AnalyticsAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), default);
        december.Previous.Should().Match<PreviousTotals>(p => p.From == "2026-11-01" && p.To == "2026-11-18" && p.Collected == 10m);
        var november = await Service(c.L).AnalyticsAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), default);
        november.Previous.Should().Match<PreviousTotals>(p => p.To == "2026-10-31" && p.Collected == 1m);
        (await Service(c.L).AnalyticsAsync(October, Today, default)).Previous.Should().BeNull("there was nothing before October");
    }

    [Fact]
    public async Task TheFigures_CanBeReadFromRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("66666666-0000-0000-0000-000000000031"));
        await CashieringTests.SetUpAsync(l);

        (await Service(l).AnalyticsAsync(October, Today, default)).Billed.Should().Be(378m);
        var d = await Service(l).DetailsAsync(October, Today, default);
        (d.Makeup.Sum(m => m.Amount), d.Readings[^1].Read, d.Zones.Single().Owed).Should().Be((378m, 1, 478m));
    }
}
