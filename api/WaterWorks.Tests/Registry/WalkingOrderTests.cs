using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Api;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

public class WalkingOrderTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 10)]
    [InlineData(10, 20)]
    [InlineData(57, 60)]
    [InlineData(60, 70)]
    public void TheNextNumber_IsTheNextTen(int highest, int next) => WalkingOrder.Next(highest).Should().Be(next);

    [Fact]
    public async Task NewZonesAndRoutes_GoLast_AndANumberPutsThemBetweenOthers()
    {
        await using var l = await Location.CreateAsync();
        var b = await l.Structure.SaveBarangayAsync(null, new BarangayRequest("POB", "Poblacion"), default);
        var z = await l.Structure.SaveZoneAsync(null, new ZoneRequest(b.Id, "Z", "Zulu"), default);
        var a = await l.Structure.SaveZoneAsync(null, new ZoneRequest(b.Id, "A", "Alpha"), default);
        await l.Structure.SaveZoneAsync(null, new ZoneRequest(b.Id, "M", "Mike", SortOrder: 15), default);
        (z.SortOrder, a.SortOrder).Should().Be((10, 20));
        (await l.Structure.GetZonesAsync(null, default)).Select(x => x.Name).Should().Equal("Zulu", "Mike", "Alpha");

        await l.Structure.SaveRouteAsync(null, new RouteRequest(z.Id, "R2", "Route 2"), default);
        var first = await l.Structure.SaveRouteAsync(null, new RouteRequest(z.Id, "R1", "Route 1"), default);
        (await l.Structure.GetRoutesAsync(z.Id, default)).Select(x => x.Name).Should().Equal("Route 2", "Route 1");

        // Saved without a number, it keeps its place; with one, it moves.
        (await l.Structure.SaveRouteAsync(first.Id, new RouteRequest(z.Id, "R1", "Renamed"), default)).SortOrder.Should().Be(20);
        await l.Structure.SaveRouteAsync(first.Id, new RouteRequest(z.Id, "R1", "Renamed", SortOrder: 5), default);
        (await l.Structure.GetRoutesAsync(z.Id, default)).Select(x => x.Name).Should().Equal("Renamed", "Route 2");

        var zero = () => l.Structure.SaveZoneAsync(z.Id, new ZoneRequest(b.Id, "Z", "Zulu", SortOrder: 0), default);
        await zero.Should().ThrowAsync<RuleException>().WithMessage("The order must be from 1*");
    }

    [Fact]
    public async Task Consumers_AreListedByZoneOrder_ThenRouteOrder_ThenWalkingOrder()
    {
        await using var l = await Location.CreateAsync();
        var zulu = await l.AddRouteAsync("Poblacion", "Zulu", "Route B");
        var zuluA = await l.AddRouteAsync("Poblacion", "Zulu", "Route A");
        var alpha = await l.AddRouteAsync("Poblacion", "Alpha", "Route A");
        await l.AddConsumerAsync("In alpha", alpha);
        await l.AddConsumerAsync("In zulu A", zuluA);
        await l.AddConsumerAsync("In zulu B", zulu);

        (await l.Consumers.SearchAsync(new ConsumerQuery(), false, default)).Items.Select(c => c.Name).Should().Equal("In zulu B", "In zulu A", "In alpha");
    }

    [Fact]
    public async Task ArrangingARoute_NumbersItsConsumersInTens_InTheOrderGiven()
    {
        await using var l = await Location.CreateAsync();
        await CheckArrangeAsync(l);
    }

    private static async Task CheckArrangeAsync(Location l)
    {
        var route = await l.AddRouteAsync();
        var (ana, ben, cora) = (await l.AddConsumerAsync("Ana", route), await l.AddConsumerAsync("Ben", route), await l.AddConsumerAsync("Cora", route));
        var closed = await l.AddConsumerAsync("Closed", route);
        var row = await l.Db.Consumers.SingleAsync(c => c.Id == closed.Id);
        row.ConsumerState = ConsumerStatus.Closed;
        await l.Db.SaveChangesAsync();

        var walk = await l.Structure.ArrangeRouteAsync(route.Id, new ArrangeRouteRequest([cora.Id, ana.Id, ben.Id]), default);

        walk.Stops.Select(s => (s.Name, s.Sequence)).Should().Equal(("Cora", 10), ("Ana", 20), ("Ben", 30));
        (walk.Name, walk.ZoneName, walk.BarangayName).Should().Be(("Route A", "Zone 1", "Poblacion"));
        (await l.Consumers.GetAsync(closed.Id, false, default)).Sequence.Should().Be(40, "a closed account is not walked to");
        (await l.AddConsumerAsync("Dan", route)).Sequence.Should().Be(50);
    }

    private static async Task<ConsumerDetail> AddAfterAsync(Location l, string name, RouteDto route, Guid after) =>
        await l.Consumers.CreateAsync(new ConsumerRequest(null, name, null, null, null, null, (await l.ResidentialAsync()).Id, route.Id, null, null, null, null, AfterConsumerId: after), default);

    private static async Task<IEnumerable<(string, int)>> StopsAsync(Location l, RouteDto route) =>
        (await l.Structure.GetRouteWalkAsync(route.Id, default)).Stops.Select(s => (s.Name, s.Sequence));

    [Fact]
    public async Task AConsumerAddedAfterANeighbor_GoesBetweenThemAndTheNext()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var (ana, ben) = (await l.AddConsumerAsync("Ana", route), await l.AddConsumerAsync("Ben", route));

        (await AddAfterAsync(l, "Cora", route, ana.Id)).Sequence.Should().Be(15);
        (await AddAfterAsync(l, "Dan", route, ben.Id)).Sequence.Should().Be(30, "after the last one is last");
        (await StopsAsync(l, route)).Should().Equal(("Ana", 10), ("Cora", 15), ("Ben", 20), ("Dan", 30));
    }

    [Fact]
    public async Task WithNoRoomAfterTheNeighbor_TheRouteIsNumberedAgain_InTheSameOrder()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var people = new List<ConsumerDetail>();
        foreach (var name in new[] { "Ana", "Ben", "Cora" }) people.Add(await l.AddConsumerAsync(name, route));
        // As a route numbered 1, 2, 2 before the tens.
        foreach (var (p, n) in people.Zip([1, 2, 2])) (await l.Db.Consumers.SingleAsync(c => c.Id == p.Id)).Sequence = n;
        await l.Db.SaveChangesAsync();

        (await AddAfterAsync(l, "Dan", route, people[1].Id)).Sequence.Should().Be(30);
        (await StopsAsync(l, route)).Should().Equal(("Ana", 10), ("Ben", 20), ("Dan", 30), ("Cora", 40));
    }

    [Fact]
    public async Task ANeighborOnAnotherRoute_OrClosed_IsRefused()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var elsewhere = await l.AddConsumerAsync("Eve", await l.AddRouteAsync(route: "Route B"));
        var closed = await l.AddConsumerAsync("Closed", route);
        (await l.Db.Consumers.SingleAsync(c => c.Id == closed.Id)).ConsumerState = ConsumerStatus.Closed;
        await l.Db.SaveChangesAsync();

        foreach (var id in new[] { elsewhere.Id, closed.Id, Guid.NewGuid() })
        {
            var add = () => AddAfterAsync(l, "Dan", route, id);
            await add.Should().ThrowAsync<RuleException>().WithMessage("Choose the neighbor*");
        }
    }

    [Fact]
    public async Task AnOldList_ARepeatedConsumer_OrOneFromAnotherRoute_ChangesNothing()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var (ana, ben) = (await l.AddConsumerAsync("Ana", route), await l.AddConsumerAsync("Ben", route));
        var elsewhere = await l.AddConsumerAsync("Eve", await l.AddRouteAsync(route: "Route B"));

        foreach (var ids in new Guid[][] { [ben.Id], [ben.Id, ben.Id], [ben.Id, elsewhere.Id], [ben.Id, ana.Id, elsewhere.Id], [] })
        {
            var arrange = () => l.Structure.ArrangeRouteAsync(route.Id, new ArrangeRouteRequest(ids), default);
            await arrange.Should().ThrowAsync<RuleException>();
        }
        (await l.Structure.GetRouteWalkAsync(route.Id, default)).Stops.Select(s => (s.Name, s.Sequence)).Should().Equal(("Ana", 10), ("Ben", 20));
        var missing = () => l.Structure.ArrangeRouteAsync(Guid.NewGuid(), new ArrangeRouteRequest([]), default);
        await missing.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Arranging_NeedsConsumerEdit()
    {
        factory.Entitlements.Snapshot = null;
        var path = $"/api/v1/structure/routes/{Guid.NewGuid()}/walk";
        var tenant = Guid.NewGuid();
        (await factory.ClientFor(tenant, "waterworks:Structure:Edit").GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.ClientFor(tenant, "waterworks:Consumer:View").GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.ClientFor(tenant, "waterworks:Consumer:View").PutAsJsonAsync(path, new { consumerIds = Array.Empty<Guid>() })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.ClientFor(tenant, "waterworks:Consumer:Edit").PutAsJsonAsync(path, new { consumerIds = Array.Empty<Guid>() })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OnMySql_TheUpgradeKeepsTheOrderByName_AndArrangingWorks()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("77777777-0000-0000-0000-000000000051"));
        await CheckArrangeAsync(l);
        var onRoute = await l.AddRouteAsync();
        var first = (await l.Structure.GetRouteWalkAsync(onRoute.Id, default)).Stops[0];
        for (var i = 0; i < 5; i++) await AddAfterAsync(l, $"New {i}", onRoute, first.Id);
        (await StopsAsync(l, onRoute)).Select(s => s.Item1).Should().Equal("Cora", "New 4", "New 3", "New 2", "New 1", "New 0", "Ana", "Ben", "Dan");
        await l.AddRouteAsync(zone: "Zone 3", route: "Route C");
        await l.AddRouteAsync(zone: "Zone 2", route: "Route Z");
        await l.AddRouteAsync(zone: "Zone 2", route: "Route B");
        (await l.Structure.GetZonesAsync(null, default)).Select(z => z.Name).Should().Equal("Zone 1", "Zone 3", "Zone 2");

        // Back to the version without numbers, and up again: the lists come out by name, as they did before.
        var migrator = l.Db.GetService<IMigrator>();
        await migrator.MigrateAsync("PaymentPromises");
        await migrator.MigrateAsync();
        (await l.Structure.GetZonesAsync(null, default)).Select(z => (z.Name, z.SortOrder)).Should().Equal(("Zone 1", 10), ("Zone 2", 20), ("Zone 3", 30));
        (await l.Structure.GetRoutesAsync(null, default)).Select(r => (r.Name, r.SortOrder)).Should().Equal(("Route A", 10), ("Route B", 10), ("Route Z", 20), ("Route C", 10));
    }
}
