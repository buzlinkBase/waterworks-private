using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

public class ConsumerMapTests
{
    private static async Task PlaceAsync(Location l, Guid id, int sequence, decimal? latitude, decimal? longitude, ConsumerStatus state = ConsumerStatus.Active)
    {
        var c = l.Db.Consumers.Single(x => x.Id == id);
        (c.Sequence, c.Latitude, c.Longitude, c.ConsumerState) = (sequence, latitude, longitude, state);
        await l.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task TheMap_ListsConsumersInWalkingOrder_WithTheirRoutes_AndLeavesOutClosedAccounts()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddRouteAsync("Poblacion", "Zone 2", "Empty route");
        var last = await l.AddConsumerAsync("Last", route);
        var first = await l.AddConsumerAsync("First", route);
        var closed = await l.AddConsumerAsync("Closed", route);
        await PlaceAsync(l, last.Id, 20, 10.3157m, 123.8854m);
        await PlaceAsync(l, first.Id, 10, 10.3160m, 123.8860m);
        await PlaceAsync(l, closed.Id, 30, 10.3m, 123.8m, ConsumerStatus.Closed);

        var map = await new ConsumerMapService(l.Uow).GetAsync(default);

        map.Consumers.Select(c => c.Name).Should().Equal("First", "Last");
        map.Consumers[0].Latitude.Should().Be(10.3160m);
        var residential = await l.ResidentialAsync();
        map.Consumers.Should().OnlyContain(c => c.ClassificationId == residential.Id);
        map.Classifications.Select(c => c.Name).Should().Equal("Residential", "Commercial", "Industrial", "Government");
        map.Routes.Should().ContainSingle().Which.Should().Be(new MapRoute(route.Id, "Route A", route.ZoneId, "Zone 1", route.BarangayId, "Poblacion"));
    }

    [Fact]
    public async Task PlacingAConsumer_ChangesOnlyItsLocation()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        var map = new ConsumerMapService(l.Uow);

        await map.PlaceAsync(ana.Id, new PlaceConsumerRequest(10.31570049m, 123.8854m), default);

        var placed = await l.Consumers.GetAsync(ana.Id, includeBalance: false, default);
        (placed.Latitude, placed.Longitude).Should().Be((10.3157m, 123.8854m));
        (placed.Name, placed.AccountNo, placed.RouteId, placed.Sequence, placed.Address).Should().Be((ana.Name, ana.AccountNo, ana.RouteId, ana.Sequence, ana.Address));
    }

    [Fact]
    public async Task APlace_NeedsBothCoordinates_InRange_AndAConsumer()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        var map = new ConsumerMapService(l.Uow);
        Func<Task> Place(Guid id, decimal? latitude, decimal? longitude) => () => map.PlaceAsync(id, new PlaceConsumerRequest(latitude, longitude), default);

        await Place(ana.Id, 10, null).Should().ThrowAsync<RuleException>().WithMessage("*both*");
        await Place(ana.Id, 91, 123).Should().ThrowAsync<RuleException>().WithMessage("*Latitude*");
        await Place(ana.Id, 10, 181).Should().ThrowAsync<RuleException>().WithMessage("*Longitude*");
        await Place(Guid.NewGuid(), 10, 123).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task HalfAPlace_OrZeroZero_CountsAsNoPlace()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var half = await l.AddConsumerAsync("Half", route);
        var zero = await l.AddConsumerAsync("Zero", route);
        await PlaceAsync(l, half.Id, 10, 10.3m, null);
        await PlaceAsync(l, zero.Id, 20, 0, 0);

        var map = await new ConsumerMapService(l.Uow).GetAsync(default);

        map.Consumers.Should().HaveCount(2).And.OnlyContain(c => c.Latitude == null && c.Longitude == null);
        (await l.Structure.GetRouteWalkAsync(route.Id, default)).Stops.Should().HaveCount(2).And.OnlyContain(s => s.Latitude == null && s.Longitude == null);
    }

    [Fact]
    public async Task ARoutesWalk_TellsWhereEachConsumerIs()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana", route);
        await PlaceAsync(l, ana.Id, 10, 10.3157m, 123.8854m);

        var stop = (await l.Structure.GetRouteWalkAsync(route.Id, default)).Stops.Single();

        (stop.Latitude, stop.Longitude).Should().Be((10.3157m, 123.8854m));
    }
}
