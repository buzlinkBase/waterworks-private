using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Onepunch.Common.Lib.Subscriptions;
using WaterWorks.Api.Notifications;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Reports;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Maintenance;

public class InterruptionEmailTests
{
    private static InterruptionEmailService Emails(Location l) => new(l.Uow, l.Mailer, l.Time);
    private static Task<int> SendAsync(Location l) => Emails(l).SendDueAsync(TimeSpan.Zero, default);

    private static async Task<Guid> ConsumerAsync(Location l, string name, Core.Registry.RouteDto route, string? email, bool optedOut = false)
    {
        var id = (await l.AddConsumerAsync(name, route)).Id;
        var row = l.Db.Consumers.Single(c => c.Id == id);
        (row.Email, row.NoInterruptionEmails, row.ConsumerState) = (email, optedOut, ConsumerStatus.Active);
        await l.Db.SaveChangesAsync();
        return id;
    }

    private static InterruptionRequest Ask(Location l, params Guid[] zones) =>
        new(InterruptionKind.Planned, "Main <repair>", zones, l.Time.GetUtcNow().AddHours(2), l.Time.GetUtcNow().AddHours(6), Notes: "office only", EmailConsumers: true);

    private static async Task<(Core.Registry.RouteDto One, Core.Registry.RouteDto Two)> TownAsync(Location l)
    {
        var (one, two) = (await l.AddRouteAsync(), await l.AddRouteAsync("San Roque", "Zone 9", "Route Z"));
        await ConsumerAsync(l, "Ana", one, "Ana@example.com");
        await ConsumerAsync(l, "Ana's shop", one, "ana@example.com");
        await ConsumerAsync(l, "Ben", one, "ben@example.com", optedOut: true);
        await ConsumerAsync(l, "Cora", one, null);
        await ConsumerAsync(l, "Dan", two, "dan@example.com");
        return (one, two);
    }

    [Fact]
    public async Task OnlyTheWillingConsumersOfTheZones_AreTold_OnceEach()
    {
        await using var l = await Location.CreateAsync();
        var (one, _) = await TownAsync(l);
        (await Emails(l).ReachAsync([one.ZoneId], default)).Should().Be(new InterruptionReach(true, 4, 2, 1, 1));

        var i = await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId), default, "Town Water");
        (i.EmailConsumers, i.Emailed, i.IsEmailing).Should().Be((true, 0, true));
        (await SendAsync(l)).Should().Be(1);
        (await SendAsync(l)).Should().Be(0);

        var mail = l.Mailer.Sent.Single();
        (mail.To, mail.FromName, mail.Subject).Should().Be(("ana@example.com", "Town Water", "Water interruption notice · Town Water"));
        mail.Html.Should().Contain("Main &lt;repair&gt;").And.Contain("Zone 1").And.Contain("6:00 PM", "times are the location's own").And.NotContain("office only");
        mail.Text.Should().Contain("tell the office").And.NotContain("office only");
        i = await l.Interruptions.GetAsync(i.Id, default);
        (i.Emailed, i.IsEmailing).Should().Be((1, false));
    }

    [Fact]
    public async Task AMove_TellsThoseWhoKnow_AndTheNewZone_ButATypoDoesNot()
    {
        await using var l = await Location.CreateAsync();
        var (one, two) = await TownAsync(l);
        var ask = Ask(l, one.ZoneId);
        var i = await l.Interruptions.SaveAsync(null, ask, default);
        await SendAsync(l);

        await l.Interruptions.SaveAsync(i.Id, ask with { Reason = "Main repair", Notes = "x" }, default);
        (await SendAsync(l)).Should().Be(0);

        l.Mailer.Sent.Clear();
        await l.Interruptions.SaveAsync(i.Id, ask with { ZoneIds = [two.ZoneId] }, default);
        (await SendAsync(l)).Should().Be(2);
        l.Mailer.Sent.Select(m => (m.To, m.Subject)).Should().BeEquivalentTo(new[]
        {
            ("ana@example.com", "Water interruption changed · Water Works"), ("dan@example.com", "Water interruption notice · Water Works"),
        });
    }

    [Fact]
    public async Task TheEnd_IsToldOnlyToThoseWhoKnew_AndNotToWhoOptedOutSince()
    {
        await using var l = await Location.CreateAsync();
        var (one, _) = await TownAsync(l);
        await ConsumerAsync(l, "Eli", one, "eli@example.com");
        var i = await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId), default);
        await SendAsync(l);
        l.Mailer.Sent.Clear();
        await ConsumerAsync(l, "Late", one, "late@example.com");
        l.Db.ChangeTracker.Clear();
        l.Db.Consumers.Single(c => c.Email == "eli@example.com").NoInterruptionEmails = true;
        await l.Db.SaveChangesAsync();

        l.Time.Advance(TimeSpan.FromHours(3));
        await l.Interruptions.RestoreAsync(i.Id, new StepRequest(), default);
        await SendAsync(l);
        l.Mailer.Sent.Select(m => (m.To, m.Subject)).Should().Equal(("ana@example.com", "The water is back · Water Works"));
    }

    [Fact]
    public async Task CancelledBeforeAnyoneWasTold_SendsNothing()
    {
        await using var l = await Location.CreateAsync();
        var (one, _) = await TownAsync(l);
        var i = await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId), default);
        await l.Interruptions.CancelAsync(i.Id, new DecisionRequest("Not needed"), default);
        (await SendAsync(l)).Should().Be(0);
        (await l.Interruptions.GetAsync(i.Id, default)).IsEmailing.Should().BeFalse();
    }

    [Fact]
    public async Task WhatIsOver_OrTurnedOff_IsNotEmailed()
    {
        await using var l = await Location.CreateAsync();
        var (one, _) = await TownAsync(l);
        var now = l.Time.GetUtcNow();
        await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId) with { StartsAt = now.AddDays(-2), ExpectedEndAt = now.AddDays(-1) }, default);
        var i = await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId), default);
        await l.Interruptions.SaveAsync(i.Id, Ask(l, one.ZoneId) with { EmailConsumers = false }, default);
        (await SendAsync(l)).Should().Be(0);

        await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId), default);
        l.Time.Advance(TimeSpan.FromDays(1));
        (await SendAsync(l)).Should().Be(0, "the server was down until it was over");
    }

    [Fact]
    public async Task AfterAFailure_ItGoesOnWithoutRepeating()
    {
        await using var l = await Location.CreateAsync();
        var (one, _) = await TownAsync(l);
        await l.Interruptions.SaveAsync(null, Ask(l, one.ZoneId), default);
        l.Mailer.Fails = new InvalidOperationException("down");
        await ((Func<Task>)(() => SendAsync(l))).Should().ThrowAsync<InvalidOperationException>();
        l.Mailer.Fails = null;
        (await SendAsync(l)).Should().Be(0, "it waits a moment first");
        l.Time.Advance(TimeSpan.FromMinutes(3));
        (await SendAsync(l)).Should().Be(1);
        (await SendAsync(l)).Should().Be(0);
    }

    [Fact]
    public async Task AskingForEmails_WithoutAMailServer_IsRefused()
    {
        await using var l = await Location.CreateAsync();
        var (one, _) = await TownAsync(l);
        var service = new InterruptionService(l.Uow, l.Numbers, l.User, l.Time, l.Directory, new NoReportMailer());
        await ((Func<Task>)(() => service.SaveAsync(null, Ask(l, one.ZoneId), default))).Should().ThrowAsync<RuleException>();
        (await service.SaveAsync(null, Ask(l, one.ZoneId) with { EmailConsumers = false }, default)).EmailConsumers.Should().BeFalse();
    }

    [Fact]
    public async Task SavingAConsumer_WithoutTheChoice_KeepsIt()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var c = await l.AddConsumerAsync("Ana", route);
        c.NoInterruptionEmails.Should().BeTrue("nobody is emailed until the office turns it on for them");
        var ask = new Core.Registry.ConsumerRequest(c.AccountNo, "Ana", null, null, "ana@example.com", null, c.ClassificationId, route.Id, null, null, null, null);
        (await l.Consumers.UpdateAsync(c.Id, ask with { NoInterruptionEmails = false }, default)).NoInterruptionEmails.Should().BeFalse();
        (await l.Consumers.UpdateAsync(c.Id, ask, default)).NoInterruptionEmails.Should().BeFalse();
    }
}

/// <summary>The worker on the real API's services.</summary>
public class InterruptionEmailApiTests(ReportScheduleApiTests.Factory factory) : IClassFixture<ReportScheduleApiTests.Factory>
{
    [Fact]
    public async Task TheWorker_RunsForTheLocation_ExceptWhereThePlanLapsed()
    {
        const string manage = "waterworks:Maintenance:Manage";
        factory.Entitlements.Snapshot = null;
        var tenant = Guid.NewGuid();
        (await factory.ClientFor(tenant, "waterworks:Maintenance:View").GetAsync($"/api/v1/maintenance/interruptions/email-reach?zoneIds={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var client = factory.ClientFor(tenant, manage);
        (await client.GetStringAsync($"/api/v1/maintenance/interruptions/email-reach?zoneIds={Guid.NewGuid()}&zoneIds={Guid.NewGuid()}")).Should().Contain("\"canSend\":true");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<BuzlinkRepository.ITenantProvider>().SetTenantId(tenant);
            var db = scope.ServiceProvider.GetRequiredService<WaterWorks.Infrastructure.WaterWorksContext>();
            var barangay = new Barangay { Id = Guid.NewGuid(), Code = "P", Name = "Poblacion" };
            var zone = new Zone { Id = Guid.NewGuid(), Code = "Z", Name = "Zone 1", BarangayId = barangay.Id };
            db.AddRange(barangay, zone, new Consumer { Id = Guid.NewGuid(), AccountNo = "1", Name = "Ana", Email = "ana@example.com", NoInterruptionEmails = false, ZoneId = zone.Id, BarangayId = barangay.Id });
            await db.SaveChangesAsync();
            var body = new { kind = "Planned", reason = "Repair", zoneIds = new[] { zone.Id }, startsAt = factory.Time.GetUtcNow().AddHours(1), expectedEndAt = factory.Time.GetUtcNow().AddHours(5), emailConsumers = true };
            (await client.PostAsJsonAsync("/api/v1/maintenance/interruptions", body)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var worker = new InterruptionEmailWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<InterruptionEmailWorker>.Instance);
        factory.Entitlements.Snapshot = EntitlementSnapshot.Unrestricted(tenant) with { AccessMode = SubscriptionAccessMode.ReadOnly };
        await worker.SweepAsync(TimeSpan.Zero, default);
        factory.Mailer.Sent.Should().BeEmpty();
        factory.Entitlements.Snapshot = null;
        await worker.SweepAsync(TimeSpan.Zero, default);
        await worker.SweepAsync(TimeSpan.Zero, default);
        factory.Mailer.Sent.Should().ContainSingle(m => m.To == "ana@example.com");
    }
}
