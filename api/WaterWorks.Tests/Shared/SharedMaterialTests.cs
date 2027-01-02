using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Shared;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Shared;

/// <summary>Materials are the company's shared items, and a crew's people its employees: both are kept in Admin.</summary>
public class SharedMaterialTests
{
    private static readonly Guid Meter = Guid.NewGuid(), Ben = Guid.NewGuid(), BenSignsInAs = Guid.NewGuid(), Tina = Guid.NewGuid();

    private static async Task<List<MasterRecordChanged>> NotedAsync(Location l) =>
        (await l.Db.SharedChanges.AsNoTracking().ToListAsync()).Select(x => JsonSerializer.Deserialize<MasterRecordChanged>(x.Message)!).OrderBy(m => m.Record.Kind).ToList();

    private static MasterRecordChanged From(MasterRecordKind kind, Guid id, string code, string name, Guid? unit = null, Guid? category = null, int minute = 5, params string[] changed) => new()
    {
        TenantId = Location.DefaultTenant, Source = MasterRecordSources.Admin, OccurredAtUtc = DateTime.UtcNow.AddMinutes(minute), Changed = changed.Length == 0 ? null : [.. changed],
        Record = new() { Id = id, Kind = kind, Code = code, Name = name, UnitId = unit, ParentId = category, Barcode = "480" },
    };

    private static SharedRecordLink Link(Location l) => new(l.Uow, l.Time);

    [Fact]
    public async Task AMaterialAddedHere_IsToldToAdmin_WithItsUnit_ButNotItsPrice()
    {
        await using var l = await Location.CreateAsync();
        var pipe = await l.AddMaterialAsync("pipe", "PVC pipe", "m", 45m);
        var noted = await NotedAsync(l);
        noted.Select(m => m.Record.Kind).Should().Equal(MasterRecordKind.Unit, MasterRecordKind.Item);
        noted[1].Record.Should().BeEquivalentTo(new { pipe.Id, Code = "PIPE", Name = "PVC pipe", pipe.UnitId });

        await l.Lists.SaveMaterialAsync(pipe.Id, new("PIPE", "PVC pipe", null, pipe.UnitId, 50m), default);
        (await NotedAsync(l)).Should().HaveCount(2, "the price is Water Works' own");
    }

    [Fact]
    public async Task AnItemFromAdmin_BecomesAMaterial_AndAChangeThereKeepsThePriceHere()
    {
        await using var l = await Location.CreateAsync();
        var (unit, group) = (Guid.NewGuid(), Guid.NewGuid());
        var early = () => Link(l).ApplyAsync(From(MasterRecordKind.Item, Meter, "MTR", "Water meter", unit, group), default);
        await early.Should().ThrowAsync<InvalidOperationException>("its unit is still on the way, so the message is tried again");
        l.Db.ChangeTracker.Clear();

        await Link(l).ApplyAsync(From(MasterRecordKind.Unit, unit, "pc", "Piece"), default);
        await Link(l).ApplyAsync(From(MasterRecordKind.ItemCategory, group, "MTR", "Meters"), default);
        await Link(l).ApplyAsync(From(MasterRecordKind.Item, Meter, "MTR", "Water meter", unit, group), default);
        (await l.Lists.GetMaterialsAsync(default)).Should().ContainSingle().Which.Should().Be(new MaterialDto(Meter, "MTR", "Water meter", group, "Meters", unit, "PC", 0m, true));

        await l.Lists.SaveMaterialAsync(Meter, new("MTR", "Water meter", group, unit, 900m), default);
        await Link(l).ApplyAsync(From(MasterRecordKind.Item, Meter, "X", "Water meter 1/2", unit, null, 9, "Name"), default);
        (await l.Lists.GetMaterialsAsync(default)).Single().Should().BeEquivalentTo(new { Code = "MTR", Name = "Water meter 1/2", Category = "Meters", UnitCost = 900m });
        (await NotedAsync(l)).Should().BeEmpty("what came from Admin is never sent back");
    }

    [Fact]
    public async Task ALocationThatAlreadySharesItsConsumers_SharesItsMaterialsOnce_AndAsksForTheCompanysItems()
    {
        await using var l = await Location.CreateAsync();
        await l.AddMaterialAsync("PIPE", "PVC pipe", "m", 45m);
        l.Db.SharedChanges.RemoveRange(await l.Db.SharedChanges.ToListAsync());
        (await l.Db.LocationProfiles.SingleAsync()).SharedLinkedAt = DateTime.UtcNow;
        await l.Db.SaveChangesAsync();
        var asked = new List<MasterRecordsRequested>();
        for (var i = 0; i < 2; i++) await Link(l).LinkAsync(r => { asked.Add(r); return Task.CompletedTask; }, default);

        asked.Should().ContainSingle().Which.Kinds.Should().Equal(MasterRecordKind.Unit, MasterRecordKind.ItemCategory, MasterRecordKind.Item);
        (await NotedAsync(l)).Should().HaveCount(2).And.OnlyContain(m => m.Replay);
    }

    [Fact]
    public async Task TheUnitOfAMaterial_IsChosenOnce()
    {
        await using var l = await Location.CreateAsync();
        var pipe = await l.AddMaterialAsync("PIPE", "PVC pipe", "m", 45m);
        var roll = await l.Lists.AddUnitAsync(new("roll", "Roll"), default);
        await FluentActions.Awaiting(() => l.Lists.SaveMaterialAsync(pipe.Id, new("PIPE", "PVC pipe", null, roll.Id, 45m), default)).Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task ACrewsPeople_AreAdminsEmployees_AndFollowThem()
    {
        await using var l = await Location.CreateAsync();
        l.Employees.People.AddRange([new(Ben, "E-1", "Ben Cruz", false, BenSignsInAs), new(Guid.NewGuid(), "E-2", "Old Hand", true, null)]);
        l.Directory.Members.AddRange([new Member(BenSignsInAs, "Ben", "ben@example.com", [], [MaintenanceListService.Execute]), new Member(Tina, "Tina", "tina@example.com", [], [MaintenanceListService.Execute])]);

        (await l.Lists.SearchCandidatesAsync(null, default)).People.Should().Equal([new(Ben, BenSignsInAs, "Ben Cruz", "E-1"), new(null, Tina, "Tina", null)], "each person is offered once, and no one who left");
        var crew = await l.Lists.SaveCrewAsync(null, new("Team A", null, true, [new(Ben, null, "Someone else", true, 90m), new(null, Tina, null, false, 80m)]), default);
        crew.Members.Should().Equal(new CrewMemberDto(Ben, BenSignsInAs, "Ben Cruz", true, 90m), new CrewMemberDto(null, Tina, "Tina", false, 80m));

        await Link(l).ApplyAsync(new EmployeeUpdate(Ben, "Benjamin Cruz", true, DateTime.UtcNow), default);
        await Link(l).ApplyAsync(new EmployeeUpdate(Ben, "Ben Cruz", false, DateTime.UtcNow.AddHours(-1)), default);
        var after = (await l.Lists.GetCrewsAsync(default)).Single();
        after.Members[0].Should().Be(new CrewMemberDto(Ben, BenSignsInAs, "Benjamin Cruz", true, 90m, true));

        // Admin can't be read: who is already in the crew can still be saved, and members can still be found.
        l.Employees.Refusal = "Not now";
        (await l.Lists.SaveCrewAsync(crew.Id, new("Team A", "Day shift", true, after.Members), default)).Members.Should().Equal(after.Members);
        (await l.Lists.SearchCandidatesAsync(null, default)).Note.Should().Be("Not now");
    }

    [Fact]
    public async Task ANameTypedIn_IsRefused_UnlessItWasInTheCrewBefore()
    {
        await using var l = await Location.CreateAsync();
        var typed = new CrewMemberDto(null, null, "Mang Pedro", false, 50m);
        await FluentActions.Awaiting(() => l.Lists.SaveCrewAsync(null, new("Team A", null, true, [typed]), default)).Should().ThrowAsync<RuleException>().WithMessage("*added in Admin*");

        var crew = await l.Lists.SaveCrewAsync(null, new("Team A", null, true, []), default);
        l.Db.CrewMembers.Add(new() { Id = Guid.NewGuid(), CrewId = crew.Id, Name = "Mang Pedro", HourlyRate = 50m });
        await l.Db.SaveChangesAsync();
        (await l.Lists.SaveCrewAsync(crew.Id, new("Team A", null, true, [typed with { HourlyRate = 60m }]), default)).Members.Should().Equal(typed with { HourlyRate = 60m });
    }
}
