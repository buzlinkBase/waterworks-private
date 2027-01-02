using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Api.Notifications;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Reports;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Api;
using WaterWorks.Tests.Cashiering;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Reports;

public sealed class FakeMailer : IReportMailer
{
    public List<ReportEmail> Sent { get; } = [];
    public Exception? Fails { get; set; }

    public Task SendAsync(IReadOnlyList<ReportEmail> emails, CancellationToken token)
    {
        if (Fails is not null) throw Fails;
        Sent.AddRange(emails);
        return Task.CompletedTask;
    }
}

public class ReportTimesTests
{
    private static ReportSchedule Of(ReportFrequency f, DayOfWeek? week = null, int? month = null, int hour = 7) => new() { Frequency = f, DayOfWeek = week, DayOfMonth = month, Hour = hour };
    private static DateTime At(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0);

    [Fact]
    public void TheNextTime_IsAlwaysLater_AndTheLatestIsNot()
    {
        var daily = Of(ReportFrequency.Daily);
        ReportTimes.Next(daily, At(12, 18, 6, 59)).Should().Be(At(12, 18, 7));
        ReportTimes.Next(daily, At(12, 18, 7)).Should().Be(At(12, 19, 7));
        ReportTimes.Latest(daily, At(12, 18, 7)).Should().Be(At(12, 18, 7));
        ReportTimes.Latest(daily, At(12, 18, 6)).Should().Be(At(12, 17, 7));

        // December 18, 2026 is a Friday.
        var weekly = Of(ReportFrequency.Weekly, DayOfWeek.Friday);
        ReportTimes.Next(weekly, At(12, 18, 8)).Should().Be(At(12, 25, 7));
        ReportTimes.Latest(weekly, At(12, 18, 6)).Should().Be(At(12, 11, 7));

        var monthly = Of(ReportFrequency.Monthly, month: 28);
        ReportTimes.Next(monthly, At(1, 28, 7)).Should().Be(At(2, 28, 7));
        ReportTimes.Latest(monthly, At(3, 28, 6)).Should().Be(At(2, 28, 7));
    }

    [Fact]
    public void ItIsAboutTheDaysThatEndedBefore()
    {
        ReportTimes.Covers(ReportFrequency.Daily, new(2026, 3, 1)).Should().Be((new DateOnly(2026, 2, 28), new DateOnly(2026, 2, 28)));
        ReportTimes.Covers(ReportFrequency.Weekly, new(2026, 12, 14)).Should().Be((new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)));
        ReportTimes.Covers(ReportFrequency.Monthly, new(2027, 1, 5)).Should().Be((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));
    }
}

public class ListCsvTests
{
    [Fact]
    public void Values_AreQuotedWhenNeeded_AndNeverRunAsFormulas()
    {
        var file = ListCsv.Create(["Name", "Amount", "Date"], [["Reyes, \"Ana\"", -12.50m, new DateOnly(2026, 12, 18)], ["=HYPERLINK(1)", null, "@x"], ["Peña", 1234567.5m, "+63"]]);
        file.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        Encoding.UTF8.GetString(file, 3, file.Length - 3).Should().Be("Name,Amount,Date\r\n\"Reyes, \"\"Ana\"\"\",-12.50,2026-12-18\r\n'=HYPERLINK(1),,'@x\r\nPeña,1234567.5,'+63\r\n");
    }
}

/// <summary>It is Friday, December 18, 2026, 4 pm in the Philippines (8:00 UTC).</summary>
public class ReportScheduleTests
{
    private static readonly Guid Maria = Guid.Parse("10000000-0000-0000-0000-000000000001"), Jose = Guid.Parse("10000000-0000-0000-0000-000000000002"), Clerk = Guid.Parse("10000000-0000-0000-0000-000000000003");

    private static Member Person(Guid id, string name, params string[] permissions) => new(id, name, $"{name.ToLowerInvariant()}@example.com", [], permissions);

    private static void Staff(Location l) => l.Directory.Members.AddRange([Person(Maria, "Maria", ReportScheduleService.Permission), Person(Jose, "Jose", ReportScheduleService.Permission), Person(Clerk, "Clerk", "waterworks:Water Reports:View")]);

    private static ReportScheduleService Service(Location l, FakeMailer mailer)
    {
        var reports = new ReportService(l.Uow, l.Time);
        return new(l.Uow, reports, new ReportFiles(reports, new BillSettingsService(l.Uow), l.Time), l.Directory, mailer, l.User, l.Time, NullLogger<ReportScheduleService>.Instance);
    }

    private static ReportScheduleRequest Daily(string key = "consumer-list", int hour = 17, params Guid[] to) => new(key, ReportFormat.Csv, ReportFrequency.Daily, null, null, hour, to.Length == 0 ? [Maria, Jose] : to);

    [Fact]
    public async Task ItIsSentOnce_WhenItsTimeComes()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        Staff(l);
        var mailer = new FakeMailer();
        var service = Service(l, mailer);
        var saved = await service.SaveAsync(null, Daily(), "JDA <Water>", default);
        (saved.NextAt, saved.LastSentAt, saved.RecipientNames.Count).Should().Be((new DateTime(2026, 12, 18, 9, 0, 0), null, 2));

        await service.RunDueAsync(default);
        mailer.Sent.Should().BeEmpty("it is not yet 5 pm");
        l.Time.Advance(TimeSpan.FromMinutes(62));
        await service.RunDueAsync(default);
        await service.RunDueAsync(default);

        mailer.Sent.Select(e => e.To).Should().BeEquivalentTo("maria@example.com", "jose@example.com");
        var mail = mailer.Sent[0];
        mail.Html.Should().Contain("JDA &lt;Water&gt;").And.NotContain("<Water>");
        (mail.File!.ContentType, mail.File.FileName).Should().Be(("text/csv", "consumer-list-20261218.csv"));
        Encoding.UTF8.GetString(mail.File.Content).Should().Contain("Ana Reyes");
        var after = (await service.GetAsync(default)).Single();
        (after.NextAt, after.LastSentAt, after.LastError).Should().Be((new DateTime(2026, 12, 19, 9, 0, 0), new DateTime(2026, 12, 18, 9, 2, 0), null));
    }

    [Fact]
    public async Task AfterDaysOfStanding_OnlyTheLatestIsSent()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        Staff(l);
        var mailer = new FakeMailer();
        var service = Service(l, mailer);
        await service.SaveAsync(null, Daily("collections-by-cashier", to: Maria), null, default);
        l.Time.Advance(TimeSpan.FromDays(4) + TimeSpan.FromHours(2));
        await service.RunDueAsync(default);
        mailer.Sent.Should().ContainSingle().Which.Text.Should().Contain("21", "sent for December 22, it is about the 21st");
        (await service.GetAsync(default)).Single().NextAt.Should().Be(new DateTime(2026, 12, 23, 9, 0, 0));
    }

    [Fact]
    public async Task OnlyMembersWhoMayExport_ReceiveIt_AndThatIsAskedAgainEachTime()
    {
        await using var l = await Location.CreateAsync();
        Staff(l);
        var mailer = new FakeMailer();
        var service = Service(l, mailer);
        (await service.GetRecipientsAsync(default)).Select(r => r.Name).Should().Equal("Jose", "Maria");
        foreach (var stranger in new[] { Clerk, Guid.NewGuid() })
        {
            var act = () => service.SaveAsync(null, Daily(to: [Maria, stranger]), null, default);
            await act.Should().ThrowAsync<RuleException>().WithMessage("*may export*");
        }

        await service.SaveAsync(null, Daily(), null, default);
        l.Directory.Members.RemoveAll(m => m.UserId == Jose);
        l.Time.Advance(TimeSpan.FromHours(2));
        await service.RunDueAsync(default);
        mailer.Sent.Select(e => e.To).Should().Equal("maria@example.com");

        l.Directory.Members.RemoveAll(m => m.UserId == Maria);
        l.Time.Advance(TimeSpan.FromDays(1));
        await service.RunDueAsync(default);
        mailer.Sent.Should().HaveCount(1);
        var row = (await service.GetAsync(default)).Single();
        row.LastError.Should().Contain("Nobody");
        row.NextAt.Should().Be(new DateTime(2026, 12, 20, 9, 0, 0), "trying again would not help");
    }

    [Fact]
    public async Task AFailureOnTheWay_IsTriedAgain_AfterAWhile()
    {
        await using var l = await Location.CreateAsync();
        Staff(l);
        var mailer = new FakeMailer { Fails = new TimeoutException() };
        var service = Service(l, mailer);
        await service.SaveAsync(null, Daily(to: Maria), null, default);
        l.Time.Advance(TimeSpan.FromHours(2));
        await service.RunDueAsync(default);
        (await service.GetAsync(default)).Single().LastError.Should().Contain("tried again");

        mailer.Fails = null;
        await service.RunDueAsync(default);
        mailer.Sent.Should().BeEmpty("it waits before trying again");
        l.Time.Advance(TimeSpan.FromMinutes(16));
        await service.RunDueAsync(default);
        mailer.Sent.Should().ContainSingle();
        (await service.GetAsync(default)).Single().LastError.Should().BeNull();
    }

    [Fact]
    public async Task SendNow_LeavesTheScheduleAsItIs_AndAnInactiveOneNeverRuns()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        Staff(l);
        var mailer = new FakeMailer();
        var service = Service(l, mailer);
        var saved = await service.SaveAsync(null, Daily(to: Maria) with { IsActive = false }, null, default);
        saved.NextAt.Should().BeNull();
        l.Time.Advance(TimeSpan.FromDays(3));
        await service.RunDueAsync(default);
        mailer.Sent.Should().BeEmpty();

        (await service.SendNowAsync(saved.Id, default)).Should().Be(1);
        mailer.Sent.Should().ContainSingle();
        (await service.GetAsync(default)).Single().LastSentAt.Should().BeNull();
        await service.DeleteAsync(saved.Id, default);
        (await service.GetAsync(default)).Should().BeEmpty();
    }

    [Fact]
    public async Task IncompleteSchedules_AndReportsOfOneConsumer_AreRefused()
    {
        await using var l = await Location.CreateAsync();
        Staff(l);
        var service = Service(l, new FakeMailer());
        var ok = Daily(to: Maria);
        foreach (var bad in new[]
        {
            ok with { ReportKey = "nothing" }, ok with { ReportKey = "consumer-ledger" }, ok with { ReportKey = "ledger" }, ok with { Hour = 24 }, ok with { RecipientIds = [] },
            ok with { Frequency = ReportFrequency.Weekly }, ok with { Frequency = ReportFrequency.Monthly, DayOfMonth = 29 }, ok with { Format = (ReportFormat)9 },
        })
        {
            var act = () => service.SaveAsync(null, bad, null, default);
            await act.Should().ThrowAsync<RuleException>(bad.ToString());
        }
        // The web page leaves out exactly the reports about one consumer.
        new ReportService(l.Uow, l.Time).Catalog.Where(r => r.NeedsConsumer).Select(r => r.Key).Should().BeEquivalentTo("consumer-ledger", "ledger");
    }

    [Fact]
    public async Task EveryOtherReport_CanBeSent()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        Staff(l);
        var mailer = new FakeMailer();
        var service = Service(l, mailer);
        l.Time.Advance(TimeSpan.FromDays(20));
        foreach (var info in new ReportService(l.Uow, l.Time).Catalog.Where(r => !r.NeedsConsumer))
        {
            var saved = await service.SaveAsync(null, new ReportScheduleRequest(info.Key, ReportFormat.Csv, ReportFrequency.Monthly, null, 1, 7, [Maria]), null, default);
            (await service.SendNowAsync(saved.Id, default)).Should().Be(1, info.Key);
        }
        mailer.Sent.Should().OnlyContain(e => e.File != null);
    }
}

/// <summary>The worker on the real API's services, with a fake mailer and members.</summary>
public class ReportScheduleApiTests(ReportScheduleApiTests.Factory factory) : IClassFixture<ReportScheduleApiTests.Factory>
{
    private static readonly Guid Maria = Guid.Parse("10000000-0000-0000-0000-000000000001");

    public sealed class Factory : ApiFactory
    {
        public FakeMailer Mailer { get; } = new();
        public Location.FakeDirectory Members { get; } = new();
        public Location.Clock Time { get; } = new(DateTimeOffset.Parse("2026-12-18T08:00:00Z"));

        protected override void ConfigureMore(IServiceCollection services)
        {
            services.RemoveAll<IReportMailer>(); services.AddSingleton<IReportMailer>(Mailer);
            services.RemoveAll<IMemberDirectory>(); services.AddSingleton<IMemberDirectory>(Members);
            services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(Time);
        }
    }

    [Fact]
    public async Task TheWorker_SendsForEachLocation_ExceptWhereThePlanLapsed()
    {
        factory.Members.Members.Add(new Member(Maria, "Maria", "maria@example.com", [], [ReportScheduleService.Permission]));
        var body = new { reportKey = "consumer-list", format = "Csv", frequency = "Weekly", dayOfWeek = "Friday", hour = 17, recipientIds = new[] { Maria }, isActive = true };
        factory.Entitlements.Snapshot = null;
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        (await factory.ClientFor(first, "waterworks:Water Reports:View").GetAsync("/api/v1/report-schedules")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        foreach (var tenant in new[] { first, second })
            (await factory.ClientFor(tenant, ReportScheduleService.Permission).PostAsJsonAsync("/api/v1/report-schedules", body)).StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await factory.ClientFor(first, ReportScheduleService.Permission).GetStringAsync("/api/v1/report-schedules");
        list.Should().Contain("\"Friday\"").And.Contain("\"Csv\"").And.Contain("2026-12-18T09:00:00Z", "the browser needs to know it is UTC");

        factory.Time.Advance(TimeSpan.FromHours(2));
        var worker = new ScheduledReportWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(), factory.Time, NullLogger<ScheduledReportWorker>.Instance);
        factory.Entitlements.Snapshot = EntitlementSnapshot.Unrestricted(first) with { AccessMode = SubscriptionAccessMode.ReadOnly };
        await worker.SweepAsync(default);
        factory.Mailer.Sent.Should().BeEmpty();

        factory.Entitlements.Snapshot = null;
        await worker.SweepAsync(default);
        await worker.SweepAsync(default);
        factory.Mailer.Sent.Should().HaveCount(2, "one for each location, once");
    }

    [Fact]
    public async Task TheCsv_NeedsTheExportPermission()
    {
        factory.Entitlements.Snapshot = null;
        var tenant = Guid.NewGuid();
        (await factory.ClientFor(tenant, "waterworks:Water Reports:View").GetAsync("/api/v1/reports/consumer-list/csv")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var file = await factory.ClientFor(tenant, ReportScheduleService.Permission).GetAsync("/api/v1/reports/consumer-list/csv");
        (file.StatusCode, file.Content.Headers.ContentType!.MediaType).Should().Be((HttpStatusCode.OK, "text/csv"));
    }
}
