using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Maintenance;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Maintenance;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlInterruptionEmailTests
{
    [Fact]
    public async Task TwoServersAtOnce_TellEveryoneOnce_AndTheEndFollows()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var tenant = Guid.NewGuid();
        await using var l = await Location.CreateAsync(database, tenant);
        var route = await l.AddRouteAsync();
        for (var n = 0; n < 12; n++) await l.AddConsumerAsync($"Consumer {n}", route);
        foreach (var (c, n) in l.Db.Consumers.ToList().Select((c, n) => (c, n))) (c.Email, c.NoInterruptionEmails, c.ConsumerState) = ($"c{n}@example.com", false, ConsumerStatus.Active);
        await l.Db.SaveChangesAsync();
        var now = l.Time.GetUtcNow();
        var i = await l.Interruptions.SaveAsync(null, new InterruptionRequest(InterruptionKind.Planned, "Repair", [route.ZoneId], now.AddHours(1), now.AddHours(5), EmailConsumers: true), default);

        await using var other = await Location.CreateAsync(database, tenant, setUp: false);
        Task<int> Run(Location x) => new InterruptionEmailService(x.Uow, x.Mailer, x.Time).SendDueAsync(TimeSpan.Zero, default);
        await Task.WhenAll(Task.Run(() => Run(l)), Task.Run(() => Run(other)));
        l.Time.Advance(TimeSpan.FromMinutes(3));
        await Run(l);
        l.Mailer.Sent.Concat(other.Mailer.Sent).Select(m => m.To).Should().OnlyHaveUniqueItems().And.HaveCount(12);
        (await l.Interruptions.GetAsync(i.Id, default)).Should().Match<InterruptionDto>(x => x.Emailed == 12 && !x.IsEmailing);
        (await l.Interruptions.SearchAsync(new InterruptionQuery(), default)).Items.Single().Emailed.Should().Be(12);

        l.Mailer.Sent.Clear();
        await l.Interruptions.CancelAsync(i.Id, new DecisionRequest("Not needed"), default);
        (await Run(l)).Should().Be(12);
    }
}
