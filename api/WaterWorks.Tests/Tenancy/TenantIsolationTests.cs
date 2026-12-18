using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Tenancy;

public class TenantIsolationTests
{
    private static readonly Guid LocationA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid LocationB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    [Fact]
    public void EveryTenantEntity_HasTheTenantFilter_SoANewEntityCannotLeakAcrossLocations()
    {
        using var db = new TestDatabase().Create(new FakeTenantProvider(LocationA));

        var tenantEntities = db.Model.GetEntityTypes()
            .Where(e => typeof(IEntityTenant).IsAssignableFrom(e.ClrType))
            .ToList();

        tenantEntities.Should().NotBeEmpty();
        tenantEntities.Where(e => e.GetQueryFilter() is null)
            .Select(e => e.ClrType.Name)
            .Should().BeEmpty("every tenant-owned table must be filtered by TenantId");
    }

    [Fact]
    public void EveryEntityOfWaterWorks_IsATenantEntity_WithTimestamps()
    {
        using var db = new TestDatabase().Create(new FakeTenantProvider(LocationA));
        var waterWorks = db.Model.GetEntityTypes().Where(e => e.ClrType.Namespace == typeof(BaseEntity).Namespace);

        waterWorks.Should().OnlyContain(e =>
            typeof(IEntityTenant).IsAssignableFrom(e.ClrType) && typeof(ITimeStamp).IsAssignableFrom(e.ClrType));
    }

    [Fact]
    public async Task AQuery_SeesOnlyTheCallersLocation()
    {
        var database = new TestDatabase();
        var tenant = new FakeTenantProvider(LocationA);
        await using (var a = database.Create(tenant))
        {
            a.Classifications.Add(new Classification { Code = "RES", Name = "Residential A" });
            await a.SaveChangesAsync();
        }
        tenant.SetTenantId(LocationB);
        await using (var b = database.Create(tenant))
        {
            b.Classifications.Add(new Classification { Code = "RES", Name = "Residential B" });
            await b.SaveChangesAsync();
        }

        tenant.SetTenantId(LocationA);
        await using var asA = database.Create(tenant);
        (await asA.Classifications.Select(x => x.Name).ToListAsync()).Should().Equal("Residential A");

        tenant.SetTenantId(LocationB);
        await using var asB = database.Create(tenant);
        (await asB.Classifications.Select(x => x.Name).ToListAsync()).Should().Equal("Residential B");
    }

    [Fact]
    public async Task AnInsert_IsStampedWithTheCallersLocation()
    {
        var database = new TestDatabase();
        await using var db = database.Create(new FakeTenantProvider(LocationA));
        var row = new LocationSetting { Key = "k", Value = "v" };
        db.LocationSettings.Add(row);

        await db.SaveChangesAsync();

        row.TenantId.Should().Be(LocationA);
        row.CreatedAt.Should().NotBe(default);
    }

    [Fact]
    public async Task ADeletedRow_IsHidden_NotRemoved()
    {
        var database = new TestDatabase();
        var tenant = new FakeTenantProvider(LocationA);
        await using var db = database.Create(tenant);
        var row = new PaymentChannel { Code = "CASH", Name = "Cash" };
        db.PaymentChannels.Add(row);
        await db.SaveChangesAsync();

        db.PaymentChannels.Remove(row);
        await db.SaveChangesAsync();

        (await db.PaymentChannels.CountAsync()).Should().Be(0);
        (await db.PaymentChannels.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ACrossLocationRead_MustNameItsLocations()
    {
        var database = new TestDatabase();
        var tenant = new FakeTenantProvider(LocationA);
        await using (var a = database.Create(tenant))
        {
            a.Classifications.Add(new Classification { Code = "RES", Name = "A" });
            await a.SaveChangesAsync();
        }
        tenant.SetTenantId(LocationB);
        await using (var b = database.Create(tenant))
        {
            b.Classifications.Add(new Classification { Code = "RES", Name = "B" });
            await b.SaveChangesAsync();
        }

        await using var db = database.Create(tenant);
        (await db.Classifications.IgnoringTenants([LocationA, LocationB]).CountAsync()).Should().Be(2);
        (await db.Classifications.IgnoringTenants([LocationA]).Select(x => x.Name).ToListAsync()).Should().Equal("A");

        var empty = () => db.Classifications.IgnoringTenants([]);
        var blank = () => db.Classifications.IgnoringTenants([Guid.Empty]);
        empty.Should().Throw<InvalidOperationException>();
        blank.Should().Throw<InvalidOperationException>();
    }
}
