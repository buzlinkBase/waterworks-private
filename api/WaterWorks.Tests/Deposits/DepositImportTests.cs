using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Import;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Deposits;

/// <summary>Deposits held from before Water Works. Today is December 18, 2026.</summary>
public class DepositImportTests
{
    private const string Kind = ImportKinds.ConsumerDeposits;

    private static MasterImportRequest File(params string?[][] lines) => new(Guid.NewGuid().ToString(), "file.xlsx", false,
        lines.Select((cells, i) => new MasterImportRow(i + 2, MasterImportService.Headers[Kind].Zip(cells).ToDictionary(p => p.First, p => p.Second))).ToList());

    private static string?[] L(string account, string? what, string? amount, string? date = null, string? receipt = null) => [account, null, what, amount, date, receipt, null];

    private static async Task<(Location L, Guid Ana, DepositService Deposits)> SetUpAsync()
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", route, "A-1");
        await l.AddConsumerAsync("Ben Cruz", route, "A-2");
        var closed = await l.AddConsumerAsync("Dan Uy", route, "A-4");
        (await l.Db.Consumers.SingleAsync(c => c.Id == closed.Id)).ConsumerState = ConsumerStatus.Closed;
        await l.Db.SaveChangesAsync();
        return (l, ana.Id, new DepositService(l.Uow, l.Time));
    }

    [Fact]
    public async Task TheyAreHeld_ChargeNothing_AndLoadOnlyOnce()
    {
        var (l, ana, deposits) = await SetUpAsync();
        await using var _ = l;
        var file = File(L("a-1", null, "500", "2019-03-04", "000123"), L("A-2", "Guaranty deposit", "1,200.50"));

        (await l.Masters.PreviewAsync(Kind, file, default)).Should().Match<MasterImportPreview>(p => p.Valid == 2 && p.Problems.Count == 0);
        (await l.Db.ConsumerDeposits.CountAsync()).Should().Be(0, "a check changes nothing");
        await l.Masters.CommitAsync(Kind, file, default);

        var report = await deposits.GetAsync(default);
        (report.TotalHeld, report.TotalNotPaid).Should().Be((1700.50m, 0m));
        report.Rows.Single(r => r.ConsumerId == ana).Should().Match<DepositRow>(r => r.Status == "Held" && r.Held == 500 && r.Description == "Meter deposit"
            && r.ReceiptNo == "000123" && r.ApplicationNumber == null && r.ChargedOn == new DateOnly(2019, 3, 4));
        (await l.Db.LedgerEntries.CountAsync()).Should().Be(0);
        (await deposits.ExportAsync(default)).Should().NotBeEmpty();

        (await l.Masters.PreviewAsync(Kind, file, default)).Should().Match<MasterImportPreview>(p => p.Valid == 0 && p.Unchanged == 2 && p.Invalid == 0);
    }

    [Fact]
    public async Task RowsThatCannotBeRight_AreRefused()
    {
        var (l, _, _) = await SetUpAsync();
        await using var __ = l;
        await l.Masters.CommitAsync(Kind, File(L("A-1", null, "500")), default);

        var preview = await l.Masters.PreviewAsync(Kind, File(L("X-9", null, "5"), L("A-4", null, "5"), L("A-2", null, null), L("A-2", null, "0"), L("A-2", null, "1.005"),
            L("A-2", null, "5", "2026-12-19"), L("A-1", "meter deposit", "600"), L("A-2", "Other", "5"), L("A-2", "OTHER", "5")), default);

        preview.Problems.Select(p => (p.Row, p.Errors.Single())).Should().SatisfyRespectively(
            p => p.Item2.Should().Contain("no account X-9"), p => p.Item2.Should().Contain("closed"), p => p.Item2.Should().Contain("required"),
            p => p.Item2.Should().Contain("more than 0"), p => p.Item2.Should().Contain("two decimals"), p => p.Item2.Should().Contain("future"),
            p => p.Item2.Should().Contain("already here with 500.00"), p => p.Item2.Should().Contain("twice"));
        preview.Valid.Should().Be(1);
    }

    [Fact]
    public async Task ClosingTheAccount_UsesAndGivesBackAllOfThem_AndTheRowsAddUp()
    {
        var (l, ana, deposits) = await SetUpAsync();
        await using var _ = l;
        await l.Masters.CommitAsync(Kind, File(L("A-1", "Meter deposit", "300"), L("A-1", "Guaranty deposit", "500")), default);
        await l.Consumers.AddOpeningBalanceAsync(ana, new OpeningBalanceRequest(new DateOnly(2026, 12, 18), 420m, null), default);

        (await l.Closures.PreviewAsync(ana, default)).Should().Match<ClosurePreview>(p => p.DepositHeld == 800 && p.DepositApplied == 420 && p.DepositRefund == 380 && p.CanClose);
        await l.Closures.CloseAsync(ana, new CloseAccountRequest("Moved away", null, null, false), default);

        var report = await deposits.GetAsync(default);
        report.TotalHeld.Should().Be(0);
        (report.Rows.Sum(r => r.Applied), report.Rows.Sum(r => r.Refunded)).Should().Be((420m, 380m));
        report.Rows.Should().HaveCount(2).And.OnlyContain(r => r.Status == "Returned" && r.Applied + r.Refunded == r.Amount);
        await deposits.Invoking(d => d.RemoveAsync(report.Rows[0].Id, default)).Should().ThrowAsync<RuleException>().WithMessage("*already returned*");
    }

    [Fact]
    public async Task AWrongOne_IsRemoved_AndCanBeLoadedAgain()
    {
        var (l, ana, deposits) = await SetUpAsync();
        await using var _ = l;
        await l.Masters.CommitAsync(Kind, File(L("A-1", null, "5000")), default);

        await deposits.RemoveAsync((await deposits.GetAsync(default)).Rows.Single().Id, default);
        (await l.Closures.PreviewAsync(ana, default)).DepositHeld.Should().Be(0);
        await l.Masters.CommitAsync(Kind, File(L("A-1", null, "500")), default);
        (await deposits.GetAsync(default)).TotalHeld.Should().Be(500);
    }
}
