using Microsoft.EntityFrameworkCore;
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
    public async Task PaymentApps_AreAnOptionalStep_CountingOnlyTheActiveApps()
    {
        await using var l = await Location.CreateAsync();
        var apps = await l.Db.PaymentChannels.Where(c => c.IsBiller).ToListAsync();
        apps[0].IsActive = false;
        await l.Db.SaveChangesAsync();

        var step = (await Service(l).GetAsync(default)).Steps.Single(s => s.Key == "payment-apps");
        (step.Done, step.Required, step.Count).Should().Be((true, false, apps.Count - 1));

        apps.ForEach(a => a.IsActive = false);
        await l.Db.SaveChangesAsync();
        (await Service(l).GetAsync(default)).Steps.Single(s => s.Key == "payment-apps").Done.Should().BeFalse();
    }

    [Fact]
    public async Task InstallmentsAndDiscounts_AreOptionalSteps_BeforeTheFirstMonth()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana", await l.AddRouteAsync());
        var type = new WaterWorks.Domain.Entities.DiscountType { Id = Guid.CreateVersion7(), Code = "SENIOR", Name = "Senior citizen", Value = 5, ValidityMonths = 12 };
        l.Db.DiscountTypes.Add(type);
        l.Db.ConsumerCharges.Add(new() { ConsumerId = ana.Id, Name = "Connection fee", Amount = 100, Bills = 3, StartDate = new DateOnly(2026, 12, 1) });
        l.Db.DiscountEnrollments.Add(new() { ConsumerId = ana.Id, DiscountTypeId = type.Id, EnrollmentState = WaterWorks.Domain.Entities.EnrollmentStatus.Approved, ValidFrom = new(2025, 1, 1), ValidTo = new(2025, 12, 31) });
        await l.Db.SaveChangesAsync();

        var steps = (await Service(l).GetAsync(default)).Steps;
        steps.Select(s => s.Key).Should().EndWith(["balances", "installments", "discounts", "deposits", "periods"]);
        steps.Single(s => s.Key == "installments").Should().Match<MigrationStep>(s => s.Done && !s.Required && s.Count == 1);
        steps.Single(s => s.Key == "discounts").Should().Match<MigrationStep>(s => !s.Done && !s.Required, "an expired one gives no discount");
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
