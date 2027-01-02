using WaterWorks.Core.Approvals;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Notifications;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Notifications;

public class NotificationTests
{
    private static readonly Guid Maria = Guid.Parse("10000000-0000-0000-0000-000000000001"), Pedro = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static NotificationService For(Location l, Guid user) => new(l.Uow, new Location.FakeUser { UserId = user }, l.Time);

    [Fact]
    public async Task EachPersonSeesOnlyTheirOwn_AndReadingClearsTheCount()
    {
        await using var l = await Location.CreateAsync();
        var now = l.Time.GetUtcNow().UtcDateTime;
        Notify.Add(l.Db, now, Maria, NotificationKind.Approval, "Disconnection: needs your approval", "Asked by Ana", "/approvals/inbox");
        Notify.Add(l.Db, now, Maria, NotificationKind.Approval, "Disconnection: needs your approval", "Asked by Ana", "/approvals/inbox");
        Notify.Add(l.Db, now.AddMinutes(1), Maria, NotificationKind.Job, "Job", null, "/my-jobs");
        Notify.Add(l.Db, now, Pedro, NotificationKind.Job, "Job", null, "/my-jobs");
        await l.Db.SaveChangesAsync();

        var list = await For(l, Maria).GetAsync(default);
        (list.Unread, list.Items.Count, list.Items[0].Title, list.Items[1].Count).Should().Be((2, 2, "Job", 2));
        (await For(l, Maria).MarkReadAsync(new MarkReadRequest([list.Items[0].Id]), default)).Unread.Should().Be(1);
        (await For(l, Maria).MarkReadAsync(new MarkReadRequest(), default)).Should().Match<NotificationList>(x => x.Unread == 0 && x.Items.Count == 2);
        (await For(l, Pedro).GetAsync(default)).Unread.Should().Be(1);
    }

    [Fact]
    public async Task AnInterruption_RingsTheBellOfMaintenanceStaff_ButNotOfWhoAnnouncedIt()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        l.Directory.Members.AddRange([
            new Member(Maria, "Maria", "maria@example.com", [], ["waterworks:Maintenance:View"]),
            new Member(Pedro, "Pedro", "pedro@example.com", [], ["waterworks:Cashiering:View"]),
            new Member(l.User.UserId!.Value, "Me", "me@example.com", ["Owner"], []),
        ]);
        var start = l.Time.GetUtcNow();
        await l.Interruptions.SaveAsync(null, new InterruptionRequest(InterruptionKind.Planned, "Main repair", [route.ZoneId], start.AddHours(2), start.AddHours(6)), default);
        l.Db.UserNotifications.Select(n => n.UserId).Should().Equal(Maria);
        l.Db.UserNotifications.Single().Title.Should().Be("Water interruption WI-000001: announced");
    }

    [Fact]
    public async Task AJob_TellsTheCrewItIsGivenTo_Once()
    {
        await using var l = await Location.CreateAsync();
        l.Directory.Members.Add(new Member(Maria, "Maria", "maria@example.com", [], [MaintenanceListService.Execute]));
        var type = (await l.Lists.GetProblemTypesAsync(default)).First(t => t.IsActive);
        var job = await l.Jobs.CreateAsync(new JobOrderRequest(type.Id, JobOrderKind.Corrective, MaintenancePriority.Normal, "Leak", Address: "Rizal St."), default);
        l.Db.UserNotifications.Should().BeEmpty();
        await l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, Maria, null), default);
        await l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, Maria, new DateOnly(2026, 12, 20)), default);
        l.Db.UserNotifications.Single().Should().Match<UserNotification>(n => n.UserId == Maria && n.Path == "/my-jobs");
    }
}
