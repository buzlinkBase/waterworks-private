using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using WaterWorks.Infrastructure;

namespace WaterWorks.Tests.TestSupport;

/// <summary>A tenant that can be switched mid-test, as a request for another location would.</summary>
public sealed class FakeTenantProvider(Guid tenantId) : ITenantProvider
{
    public Guid TenantId { get; private set; } = tenantId;
    public void SetTenantId(Guid id) => TenantId = id;
}

/// <summary>
/// One in-memory database shared by every context made from it, the way two requests share MySQL.
/// Contexts are built like the API builds them: the tenant stamp and soft-delete interceptors included.
/// </summary>
public class TestDatabase
{
    private readonly string _name = Guid.NewGuid().ToString();

    public virtual WaterWorksContext Create(ITenantProvider tenant)
    {
        var options = new DbContextOptionsBuilder<WaterWorksContext>()
            .UseInMemoryDatabase(_name)
            // In-memory EF has no transactions. What needs one is tested in UnitOfWorkTests.
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .AddWaterWorksInterceptors(tenant)
            .Options;
        return new WaterWorksContext(options, tenant);
    }
}
