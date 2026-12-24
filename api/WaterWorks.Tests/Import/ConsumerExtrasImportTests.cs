using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.ConsumerCharges;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Import;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Import;

/// <summary>What consumers already have when a location moves in: discounts given and installments still being paid. Today is December 18, 2026.</summary>
public class ConsumerExtrasImportTests
{
    private static MasterImportRequest File(string kind, string?[][] lines, string key = "k1", bool skip = false) =>
        new(key, "file.xlsx", skip, lines.Select((cells, i) => new MasterImportRow(i + 2,
            MasterImportService.Headers[kind].Zip(cells).ToDictionary(p => p.First, p => p.Second))).ToList());

    private static string?[] L(params string?[] cells) => cells;

    private static async Task<Location> SetUpAsync()
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        foreach (var (name, no) in new[] { ("Ana Reyes", "A-1"), ("Ben Cruz", "A-2"), ("Cora Lim", "A-3"), ("Dan Uy", "A-4") }) await l.AddConsumerAsync(name, route, no);
        (await l.Db.Consumers.SingleAsync(c => c.AccountNo == "A-4")).ConsumerState = ConsumerStatus.Closed;
        await l.Db.SaveChangesAsync();
        await l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, ["Senior citizen ID", "Proof of residence"], 12, true, RequiresIdNumber: true), default);
        await l.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("OLD", "Old promo", DiscountMethod.Percent, 5m, null, [], 12, false), default);
        return l;
    }

    [Fact]
    public async Task Discounts_ComeInApproved_AndStayAsTheyAreWhenLoadedAgain()
    {
        await using var l = await SetUpAsync();
        var file = File(ImportKinds.ConsumerDiscounts, [
            L("a-1", "REYES, Ana", "Senior citizen", "S-100", "Lola Reyes", "all", "2026-03-01", null, "From the old list"),
            L("A-2", null, "SENIOR", "S-200", null, "Proof of residence, senior citizen id", null, "2027-05-31", null)]);

        var preview = await l.Masters.PreviewAsync(ImportKinds.ConsumerDiscounts, file, default);
        preview.Problems.Should().BeEmpty();
        (await l.Db.DiscountEnrollments.CountAsync()).Should().Be(0, "a check changes nothing");
        await l.Masters.CommitAsync(ImportKinds.ConsumerDiscounts, file, default);

        var ana = (await l.Discounts.SearchAsync(new(Search: "A-1"), default)).Items.Single();
        (ana.Status, ana.IdNumber, ana.BeneficiaryName, ana.ValidFrom, ana.ValidTo, ana.Notes).Should().Be(("Approved", "S-100", "Lola Reyes", new DateOnly(2026, 3, 1), new DateOnly(2027, 2, 28), "From the old list"));
        (ana.MissingDocuments.Count, ana.DecidedBy, ana.Approval).Should().Be((0, l.User.Name, null));
        var ben = (await l.Discounts.SearchAsync(new(Search: "A-2"), default)).Items.Single();
        (ben.ValidFrom, ben.ValidTo).Should().Be((new DateOnly(2026, 12, 18), new DateOnly(2027, 5, 31)));

        var again = await l.Masters.PreviewAsync(ImportKinds.ConsumerDiscounts, file, default);
        (again.Valid, again.Unchanged, again.Invalid).Should().Be((0, 2, 0));
    }

    [Fact]
    public async Task Discounts_FollowTheRulesOfEnrollingByHand()
    {
        await using var l = await SetUpAsync();
        var cora = await l.Db.Consumers.SingleAsync(c => c.AccountNo == "A-3");
        var senior = await l.Db.DiscountTypes.SingleAsync(t => t.Code == "SENIOR");
        await l.EnrollByClerkAsync(new EnrollRequest(cora.Id, senior.Id, null, null, "S-300"), default);

        var preview = await l.Masters.PreviewAsync(ImportKinds.ConsumerDiscounts, File(ImportKinds.ConsumerDiscounts, [
            L("A-1", null, "Senior citizen", "S-100", null, "All", null, null, null),
            L("A-1", null, "Senior", "S-101", null, "All", null, null, null),
            L("A-2", null, "Senior", "s-100", null, "All", null, null, null),
            L("A-2", null, "Senior", "S-300", null, "All", null, null, null),
            L("A-2", null, "Senior", null, null, "All", null, null, null),
            L("A-2", null, "Senior", "S-200", null, "Senior citizen ID", null, null, null),
            L("A-2", null, "Senior", "S-200", null, "All", "2025-01-01", null, null),
            L("A-2", null, "Senior", "S-200", null, "All", "2027-02-01", "2027-01-01", null),
            L("A-2", null, "Old promo", null, null, null, null, null, null),
            L("A-2", null, "Nothing", null, null, null, null, null, null),
            L("A-3", null, "Senior", "S-301", null, "All", null, null, null),
            L("A-4", null, "Senior", "S-400", null, "All", null, null, null),
            L("A-9", null, "Senior", "S-900", null, "All", null, null, null)]), default);

        preview.Valid.Should().Be(1);
        preview.Problems.Select(p => p.Errors.Single()).Should().Equal(
            "Senior citizen for account A-1 appears twice in the file.",
            "ID s-100 is already used for this discount on Ana Reyes (A-1).",
            "ID S-300 is already used for this discount on Cora Lim (A-3).",
            "Senior citizen needs the ID number of the person it is for.",
            "These documents are not on file yet: Proof of residence. If you have them, write All under Documents.",
            "The renewal date has already passed.",
            "The renewal date can't be before the start date.",
            "Old promo is not given any more.",
            "Unknown discount 'Nothing'. Add it under Charges first.",
            "Cora Lim is already waiting for approval of Senior citizen. Decide it on the Discounts page.",
            "This account is closed.",
            "There is no account A-9. Load the consumer first.");
    }

    [Fact]
    public async Task Installments_KeepOnlyTheBillsLeft_AndNeverStartOverWhenLoadedAgain()
    {
        await using var l = await SetUpAsync();
        var file = File(ImportKinds.ConsumerInstallments, [
            L("A-1", "Ana Reyes", "Connection fee", "1,250.50", "4", "2027-01-01", "12 in all, 8 paid"),
            L("A-1", null, "Promissory note", "100", "until stopped", null, null)]);
        await l.Masters.CommitAsync(ImportKinds.ConsumerInstallments, file, default);

        var ana = await l.Db.Consumers.SingleAsync(c => c.AccountNo == "A-1");
        var service = new ConsumerChargeService(l.Uow);
        var charges = await service.ListAsync(ana.Id, default);
        charges.Select(c => (c.Name, c.Amount, c.Bills, c.StartDate, c.IsActive, c.Notes)).Should().BeEquivalentTo(new[] {
            ("Connection fee", 1250.50m, (int?)4, new DateOnly(2027, 1, 1), true, (string?)"12 in all, 8 paid"),
            ("Promissory note", 100m, null, new DateOnly(2026, 12, 18), true, null) });

        await service.SetActiveAsync(charges[0].Id, false, default);
        var again = await l.Masters.PreviewAsync(ImportKinds.ConsumerInstallments, file, default);
        (again.Valid, again.Unchanged).Should().Be((0, 2), "one stopped here stays stopped");
    }

    [Fact]
    public async Task Installments_FollowTheRulesOfTheirForm()
    {
        await using var l = await SetUpAsync();
        var preview = await l.Masters.PreviewAsync(ImportKinds.ConsumerInstallments, File(ImportKinds.ConsumerInstallments, [
            L("A-1", null, "Repair", "100", null, null, null), L("A-1", null, "Repair", "100", "0", null, null), L("A-1", null, "Repair", "100", "2.5", null, null),
            L("A-1", null, "Repair", "0", "2", null, null), L("A-1", null, "Repair", "1.005", "2", null, null), L("A-1", null, null, "100", "2", null, null),
            L("A-1", null, "Repair", "100", "2", null, null), L("A-1", null, "repair", "50", "2", null, null), L("A-4", null, "Repair", "100", "2", null, null)]), default);

        preview.Valid.Should().Be(1);
        preview.Problems.Select(p => p.Row).Should().Equal(2, 3, 4, 5, 6, 7, 9, 10);
        preview.Problems[0].Errors.Single().Should().Be("Bills left is required. Write Until stopped if it has no end.");
    }

    [Fact]
    public async Task ANameThatIsNotTheAccounts_IsPointedOut_ButStillLoads()
    {
        await using var l = await SetUpAsync();
        var file = File(ImportKinds.ConsumerInstallments, [L("A-2", "Ana Reyes", "Repair", "100", "2", null, null)]);

        var preview = await l.Masters.PreviewAsync(ImportKinds.ConsumerInstallments, file, default);
        (preview.Valid, preview.Invalid).Should().Be((1, 0));
        preview.Problems.Single().Warnings.Should().Equal("Account A-2 belongs to Ben Cruz, not Ana Reyes.");
        (await l.Masters.CommitAsync(ImportKinds.ConsumerInstallments, file, default)).Skipped.Should().Be(0);
    }

    [Fact]
    public async Task AnAccountOfAnotherLocation_IsUnknownHere()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002"));
        await a.AddConsumerAsync("Ana", await a.AddRouteAsync(), "A-1");

        var preview = await b.Masters.PreviewAsync(ImportKinds.ConsumerInstallments, File(ImportKinds.ConsumerInstallments, [L("A-1", null, "Repair", "100", "2", null, null)]), default);

        preview.Problems.Single().Errors.Single().Should().Contain("no account A-1");
    }
}
