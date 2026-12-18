using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

public class StructureTests
{
    [Fact]
    public async Task ABarangayZoneAndRoute_AreCreated_AndListedWithTheirParents()
    {
        await using var l = await Location.CreateAsync();

        var route = await l.AddRouteAsync("Poblacion", "Zone 1", "Route A");

        route.ZoneName.Should().Be("Zone 1");
        route.BarangayName.Should().Be("Poblacion");
        (await l.Structure.GetBarangaysAsync(default)).Single().ZoneCount.Should().Be(1);
        (await l.Structure.GetZonesAsync(null, default)).Single().RouteCount.Should().Be(1);
    }

    [Fact]
    public async Task ACode_IsUpperCased_AndUniquePerParent()
    {
        await using var l = await Location.CreateAsync();
        var barangay = await l.Structure.SaveBarangayAsync(null, new BarangayRequest(" pob ", "Poblacion"), default);
        barangay.Code.Should().Be("POB");

        var duplicate = () => l.Structure.SaveBarangayAsync(null, new BarangayRequest("Pob", "Other"), default);
        await duplicate.Should().ThrowAsync<RuleException>().WithMessage("*already exists*");

        // The same zone code is fine under another barangay.
        var other = await l.Structure.SaveBarangayAsync(null, new BarangayRequest("SJ", "San Jose"), default);
        await l.Structure.SaveZoneAsync(null, new ZoneRequest(barangay.Id, "Z1", "Zone 1"), default);
        await l.Structure.SaveZoneAsync(null, new ZoneRequest(other.Id, "Z1", "Zone 1"), default);
        var sameParent = () => l.Structure.SaveZoneAsync(null, new ZoneRequest(barangay.Id, "z1", "Again"), default);
        await sameParent.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task NameAndCode_AreRequired()
    {
        await using var l = await Location.CreateAsync();

        var noName = () => l.Structure.SaveBarangayAsync(null, new BarangayRequest("A", " "), default);
        var noCode = () => l.Structure.SaveBarangayAsync(null, new BarangayRequest(null, "Name"), default);

        await noName.Should().ThrowAsync<RuleException>().WithMessage("Name is required.");
        await noCode.Should().ThrowAsync<RuleException>().WithMessage("Code is required.");
    }

    [Fact]
    public async Task APlaceWithActiveChildren_CannotBeMadeInactive_AndNothingIsAddedUnderAnInactiveOne()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var zone = (await l.Structure.GetZonesAsync(null, default)).Single();
        var barangay = (await l.Structure.GetBarangaysAsync(default)).Single();

        var barangayOff = () => l.Structure.SaveBarangayAsync(barangay.Id, new BarangayRequest(barangay.Code, barangay.Name, false), default);
        await barangayOff.Should().ThrowAsync<RuleException>().WithMessage("*active zones*");

        await l.Structure.SaveRouteAsync(route.Id, new RouteRequest(zone.Id, route.Code, route.Name, false), default);
        await l.Structure.SaveZoneAsync(zone.Id, new ZoneRequest(barangay.Id, zone.Code, zone.Name, false), default);
        await l.Structure.SaveBarangayAsync(barangay.Id, new BarangayRequest(barangay.Code, barangay.Name, false), default);

        var underInactive = () => l.Structure.SaveZoneAsync(null, new ZoneRequest(barangay.Id, "NEW", "New zone"), default);
        await underInactive.Should().ThrowAsync<RuleException>().WithMessage("*inactive*");
    }

    [Fact]
    public async Task ARouteWithConsumers_CannotBeMadeInactive_OrMovedToAnotherZone()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddConsumerAsync("Ana", route);
        var otherZone = await l.Structure.SaveZoneAsync(null, new ZoneRequest((await l.Structure.GetBarangaysAsync(default)).Single().Id, "Z2", "Zone 2"), default);

        var off = () => l.Structure.SaveRouteAsync(route.Id, new RouteRequest(route.ZoneId, route.Code, route.Name, false), default);
        var move = () => l.Structure.SaveRouteAsync(route.Id, new RouteRequest(otherZone.Id, route.Code, route.Name), default);

        await off.Should().ThrowAsync<RuleException>().WithMessage("*still has consumers*");
        await move.Should().ThrowAsync<RuleException>().WithMessage("*cannot be moved*");
    }

    [Fact]
    public async Task TwoLocations_CanUseTheSameCodes_WithoutSeeingEachOther()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));

        await a.AddRouteAsync("Poblacion", "Zone 1", "Route A");
        await b.AddRouteAsync("Poblacion", "Zone 1", "Route A");

        (await a.Structure.GetBarangaysAsync(default)).Should().ContainSingle();
        (await b.Structure.GetRoutesAsync(null, default)).Should().ContainSingle();
    }

    [Fact]
    public async Task Classifications_AndMeterBrands_FollowTheSameRules()
    {
        await using var l = await Location.CreateAsync();
        var seeded = await l.Master.GetClassificationsAsync(default);
        seeded.Select(x => x.Code).Should().Contain(["RES", "COM", "GOV"]);

        var brand = await l.Master.SaveMeterBrandAsync(null, new MeterBrandRequest("itron", "Itron"), default);
        brand.Code.Should().Be("ITRON");
        var duplicate = () => l.Master.SaveMeterBrandAsync(null, new MeterBrandRequest("ITRON", "Other"), default);
        await duplicate.Should().ThrowAsync<RuleException>();

        var route = await l.AddRouteAsync();
        await l.AddConsumerAsync("Ana", route);
        var residential = seeded.Single(x => x.Code == "RES");
        var off = () => l.Master.SaveClassificationAsync(residential.Id, new ClassificationRequest("RES", residential.Name, residential.SortOrder, false), default);
        await off.Should().ThrowAsync<RuleException>().WithMessage("*still use*");
    }
}
