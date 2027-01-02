using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Shared;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Shared;

/// <summary>Assets are listed in Admin with their basic details, where Accounting finds them; the rest stays here.</summary>
public class SharedAssetTests
{
    private static readonly AssetRequest Pump = new("pmp-01", "Pump", AssetKind.Pump, AssetCondition.Good, Address: "Zone 3", Specification: "5 HP", Manufacturer: "Ebara", SerialNo: "S-1", Cost: 60_000m);

    private static async Task<List<MasterRecordChanged>> NotedAsync(Location l) =>
        (await l.Db.SharedChanges.AsNoTracking().OrderBy(x => x.CreatedAt).ToListAsync()).Select(x => JsonSerializer.Deserialize<MasterRecordChanged>(x.Message)!).ToList();

    private static SharedRecordLink Link(Location l) => new(l.Uow, l.Time);

    private static MasterRecordChanged FromAdmin(MasterRecordData record, int minute, params string[] changed) =>
        new() { TenantId = Location.DefaultTenant, Source = MasterRecordSources.Admin, OccurredAtUtc = DateTime.UtcNow.AddMinutes(minute), Changed = [.. changed], Record = record };

    [Fact]
    public async Task AnAssetAddedHere_IsToldToAdmin_ButNotItsConditionOrPrice()
    {
        await using var l = await Location.CreateAsync();
        var pump = await l.Assets.SaveAsync(null, Pump, default);
        (await NotedAsync(l)).Should().ContainSingle().Which.Record.Should().BeEquivalentTo(
            new MasterRecordData { Id = pump.Id, Kind = MasterRecordKind.Asset, Code = "PMP-01", Name = "Pump", Address = "Zone 3", Description = "5 HP", Brand = "Ebara" });

        await l.Assets.SaveAsync(pump.Id, Pump with { Condition = AssetCondition.Poor, Cost = 1m, Notes = "Noisy" }, default);
        (await NotedAsync(l)).Should().HaveCount(1, "none of that is shared");
        await l.Assets.SaveAsync(pump.Id, Pump with { IsActive = false }, default);
        (await NotedAsync(l)).Should().HaveCount(2).And.ContainSingle(m => m.Changed != null).Which.Changed.Should().Equal("IsActive");
    }

    [Fact]
    public async Task AdminsEdit_ChangesTheBasicDetailsOnly_AndNeverAddsOrRetiresOne()
    {
        await using var l = await Location.CreateAsync();
        var pump = await l.Assets.SaveAsync(null, Pump, default);
        var edit = new MasterRecordData { Id = pump.Id, Kind = MasterRecordKind.Asset, Code = "X", Name = "Booster pump", Address = "Zone 4", Description = "7.5 HP", Brand = "Grundfos", IsActive = false };
        await Link(l).ApplyAsync(FromAdmin(edit, 5, "Code", "Name", "Address", "Description", "Brand", "IsActive"), default);
        await Link(l).ApplyAsync(FromAdmin(edit with { Name = "Older" }, 3, "Name"), default);
        await Link(l).ApplyAsync(FromAdmin(edit with { Id = Guid.NewGuid() }, 6, "Name"), default);

        (await l.Db.Assets.AsNoTracking().ToListAsync()).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Code = "PMP-01", Name = "Booster pump", Address = "Zone 4", Specification = "7.5 HP", Manufacturer = "Grundfos", SerialNo = "S-1", Cost = 60_000m, IsActive = true });
        (await NotedAsync(l)).Should().ContainSingle("what came from Admin is never sent back");
    }

    [Fact]
    public async Task ALocationThatAlreadySharesTheRest_SharesItsAssetsOnce()
    {
        await using var l = await Location.CreateAsync();
        await l.Assets.SaveAsync(null, Pump, default);
        l.Db.SharedChanges.RemoveRange(await l.Db.SharedChanges.ToListAsync());
        var profile = await l.Db.LocationProfiles.SingleAsync();
        profile.SharedLinkedAt = profile.ItemsLinkedAt = DateTime.UtcNow;
        await l.Db.SaveChangesAsync();

        for (var i = 0; i < 2; i++) await Link(l).LinkAsync(_ => throw new InvalidOperationException("nothing to ask for"), default);
        (await NotedAsync(l)).Should().ContainSingle().Which.Should().BeEquivalentTo(new { Replay = true, Record = new { Name = "Pump" } });
    }
}
