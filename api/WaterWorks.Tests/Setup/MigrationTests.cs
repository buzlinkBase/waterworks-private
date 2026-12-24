using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Setup;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Setup;

public class MigrationTests
{
    private static MigrationService Service(Location l) => new(l.Uow, l.User, l.Time);

    [Fact]
    public async Task TheSteps_AreCountedFromTheLocationsData()
    {
        await using var l = await Location.CreateAsync();
        await l.AddConsumerAsync("Ana", await l.AddRouteAsync());

        var status = await Service(l).GetAsync(default);

        status.CompletedAt.Should().BeNull();
        status.Steps.Single(s => s.Key == "consumers").Should().Match<MigrationStep>(s => s.Done && s.Count == 1);
        status.Steps.Single(s => s.Key == "readings").Should().Match<MigrationStep>(s => !s.Done && s.Missing == 1);
        status.Steps.Single(s => s.Key == "rates").Done.Should().BeFalse();
    }

    [Fact]
    public async Task OnlyADeclaration_CompletesIt_AndItCanBeReopened()
    {
        await using var l = await Location.CreateAsync();

        var done = await Service(l).CompleteAsync(default);
        (done.CompletedAt, done.CompletedBy).Should().Be((l.Time.GetUtcNow().UtcDateTime, l.User.Name));

        (await Service(l).ReopenAsync(default)).CompletedAt.Should().BeNull();
    }

    [Fact]
    public async Task ALocationNotSetUp_CannotDeclareIt()
    {
        await using var l = await Location.CreateAsync(setUp: false);

        var complete = () => Service(l).CompleteAsync(default);

        await complete.Should().ThrowAsync<RuleException>();
    }
}
