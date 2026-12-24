using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Cashiering;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlBillerPaymentTests
{
    [Fact]
    public async Task TwoPeopleUploadingTheSamePayments_PostThemOnce()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var tenant = Guid.Parse("eeeeeeee-0000-0000-0000-00000000000f");
        await using var a = await Location.CreateAsync(database, tenant);
        await using var b = await Location.CreateAsync(database, tenant, setUp: false);
        var c = await CashieringTests.SetUpAsync(a);
        var rows = Enumerable.Range(2, 300).Select(i => BillerPaymentTests.Row(i, c.Ana.AccountNo, "1.50", $"R{i}")).ToArray();

        async Task<int> Post(Location l)
        {
            try { return (await l.Billers.CommitAsync(BillerPaymentTests.File(rows), default)).Imported; }
            catch (RuleException) { return 0; }
        }
        var posted = await Task.WhenAll(Post(a), Post(b));

        posted.Should().BeEquivalentTo([300, 0]);
        a.Db.ChangeTracker.Clear();
        (await a.Db.Payments.CountAsync(), await a.Db.Payments.SumAsync(p => p.Amount)).Should().Be((300, 450m));
        (await a.Receivables.GetDueAsync(c.Ana.Id, default)).Balance.Should().Be(28m);

        // Reversal and the reports, on the real server.
        var one = (await a.Cashiering.SearchPaymentsAsync(new PaymentQuery(Search: "R200"), false, default)).Items.Single();
        await a.Cashiering.ReverseAsync(one.Id, new ReversePaymentRequest("Wrong account"), default);
        (await a.Billers.CommitAsync(BillerPaymentTests.File(rows[198]), default)).FirstNumber.Should().Be("EP-000301");
        (await a.Cashiering.GetCollectionsAsync(new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 17), default)).Total.Should().Be(450m);
    }
}
