using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Shared;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Shared;

/// <summary>The consumers' basic details, kept the same here and in the Admin app.</summary>
public class SharedConsumerTests
{
    private static async Task<List<MasterRecordChanged>> NotedAsync(Location l) =>
        (await l.Db.SharedChanges.AsNoTracking().OrderBy(x => x.CreatedAt).ToListAsync()).Select(x => JsonSerializer.Deserialize<MasterRecordChanged>(x.Message)!).ToList();

    private static MasterRecordChanged Admin(MasterRecordData record, params string[] changed) => new()
    {
        TenantId = Location.DefaultTenant, Record = record, Changed = [.. changed], Source = MasterRecordSources.Admin, OccurredAtUtc = DateTime.UtcNow.AddMinutes(5),
    };

    [Fact]
    public async Task ANewConsumer_IsNoted_AndAdminsEditChangesOnlyItsDetails()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        (await NotedAsync(l)).Should().ContainSingle().Which.Record.Should().BeEquivalentTo(new { ana.Id, Kind = MasterRecordKind.Consumer, Code = ana.AccountNo, Name = "Ana", IsActive = true });

        var link = new SharedRecordLink(l.Uow, l.Time);
        await link.ApplyAsync(Admin(new() { Id = ana.Id, Kind = MasterRecordKind.Consumer, Code = "9", Name = "Ana Cruz", Phone = "0917", IsActive = false }, "Name", "Phone", "Code", "IsActive"), default);

        (await l.Consumers.GetAsync(ana.Id, false, default)).Should().BeEquivalentTo(new { ana.AccountNo, Name = "Ana Cruz", ContactNo = "0917", ana.Address, State = "Active" });
        (await NotedAsync(l)).Should().ContainSingle();
    }

    [Fact]
    public async Task AMessage_NeverAddsAConsumer()
    {
        await using var l = await Location.CreateAsync();
        await new SharedRecordLink(l.Uow, l.Time).ApplyAsync(Admin(new() { Id = Guid.NewGuid(), Kind = MasterRecordKind.Consumer, Name = "New" }, "Name"), default);
        (await l.Db.Consumers.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task TheFirstTime_EveryConsumerIsSent_Once()
    {
        await using var l = await Location.CreateAsync();
        await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        l.Db.SharedChanges.RemoveRange(await l.Db.SharedChanges.ToListAsync());
        await l.Db.SaveChangesAsync();
        var link = new SharedRecordLink(l.Uow, l.Time);
        await link.LinkAsync(_ => Task.CompletedTask, default);
        await link.LinkAsync(_ => Task.CompletedTask, default);
        (await NotedAsync(l)).Should().ContainSingle().Which.Replay.Should().BeTrue();
    }
}
