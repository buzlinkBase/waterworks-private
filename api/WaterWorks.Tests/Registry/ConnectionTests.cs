using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

/// <summary>An owner with several connections: one account each, linked.</summary>
public class ConnectionTests
{
    [Fact]
    public async Task LinkedAccounts_ListEachOther_WithTheirOwnBalance()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var home = await l.AddConsumerAsync("Ana", route);
        var shop = await l.AddConsumerAsync("Ana", route);
        await l.Consumers.AddOpeningBalanceAsync(shop.Id, new OpeningBalanceRequest(new DateOnly(2026, 12, 1), 250, null), default);

        var linked = await l.Consumers.LinkConnectionAsync(home.Id, shop.Id, default);

        linked.Balance.Should().Be(0);
        var other = linked.Connections.Should().ContainSingle().Subject;
        (other.AccountNo, other.Balance).Should().Be((shop.AccountNo, 250m));
        (await l.Consumers.GetAsync(shop.Id, false, default)).Connections.Should().ContainSingle(c => c.Id == home.Id && c.Balance == null);
    }

    [Fact]
    public async Task LinkingTwoOwnersGroups_MakesThemOne()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var a = await l.AddConsumerAsync("A", route);
        var b = await l.AddConsumerAsync("B", route);
        var c = await l.AddConsumerAsync("C", route);
        var d = await l.AddConsumerAsync("D", route);
        await l.Consumers.LinkConnectionAsync(a.Id, b.Id, default);
        await l.Consumers.LinkConnectionAsync(c.Id, d.Id, default);

        var merged = await l.Consumers.LinkConnectionAsync(a.Id, c.Id, default);

        merged.Connections!.Select(x => x.Id).Should().BeEquivalentTo([b.Id, c.Id, d.Id]);
    }

    [Fact]
    public async Task Unlinking_KeepsTheOthersTogether_AndLeavesNoGroupOfOne()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var a = await l.AddConsumerAsync("A", route);
        var b = await l.AddConsumerAsync("B", route);
        var c = await l.AddConsumerAsync("C", route);
        await l.Consumers.LinkConnectionAsync(a.Id, b.Id, default);
        await l.Consumers.LinkConnectionAsync(a.Id, c.Id, default);

        (await l.Consumers.UnlinkConnectionAsync(a.Id, default)).Connections.Should().BeEmpty();
        (await l.Consumers.GetAsync(b.Id, false, default)).Connections.Should().ContainSingle(x => x.Id == c.Id);

        await l.Consumers.UnlinkConnectionAsync(b.Id, default);
        l.Db.Consumers.Should().OnlyContain(x => x.OwnerGroupId == null);
    }

    [Fact]
    public async Task ANewConsumer_CanStartLinked()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var home = await l.AddConsumerAsync("Ana", route);

        var shop = await l.Consumers.CreateAsync(new ConsumerRequest(null, "Ana", "Store", null, null, null, home.ClassificationId, route.Id, null, null, null, null, ConnectionOfId: home.Id), default);

        shop.AccountNo.Should().NotBe(home.AccountNo);
        shop.Connections.Should().ContainSingle(c => c.Id == home.Id);
    }

    [Fact]
    public async Task AnAccount_CannotBeLinkedToItself_OrTwice()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var a = await l.AddConsumerAsync("A", route);
        var b = await l.AddConsumerAsync("B", route);
        await l.Consumers.LinkConnectionAsync(a.Id, b.Id, default);

        var itself = () => l.Consumers.LinkConnectionAsync(a.Id, a.Id, default);
        var twice = () => l.Consumers.LinkConnectionAsync(b.Id, a.Id, default);
        var alone = async () => { await l.Consumers.UnlinkConnectionAsync(a.Id, default); await l.Consumers.UnlinkConnectionAsync(a.Id, default); };

        await itself.Should().ThrowAsync<RuleException>().WithMessage("Choose another account*");
        await twice.Should().ThrowAsync<RuleException>().WithMessage("*already linked*");
        await alone.Should().ThrowAsync<RuleException>().WithMessage("*not linked*");
    }
}
