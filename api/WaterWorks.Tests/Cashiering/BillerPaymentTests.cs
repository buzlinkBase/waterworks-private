using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Import;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Cashiering;

/// <summary>Payments from a payment app's file. The test clock is 2026-12-18; Ana owes 100.00 (October) and 378.00 (December).</summary>
public class BillerPaymentTests
{
    internal static MasterImportRow Row(int line, string? account, string? amount = "150", string? reference = null, string? app = "GCash", string? date = "2026-12-17", string? name = null, string? paidBy = null) =>
        new(line, new Dictionary<string, string?>
        {
            ["Payment app"] = app, ["Reference no."] = reference ?? $"REF-{line}", ["Payment date"] = date, ["Account no."] = account,
            ["Amount"] = amount, ["Consumer name"] = name, ["Paid by"] = paidBy,
        });

    internal static MasterImportRequest File(params MasterImportRow[] rows) => new(Guid.NewGuid().ToString(), "gcash.xlsx", false, rows);

    private static async Task<IReadOnlyList<ImportRowProblem>> ProblemsAsync(Location l, params MasterImportRow[] rows) => (await l.Billers.PreviewAsync(File(rows), default)).Problems;

    [Fact]
    public async Task TheTemplate_ListsTheActivePaymentApps_AndKeepsNumbersAsText()
    {
        await using var l = await Location.CreateAsync();
        var maya = (await l.Master.GetPaymentAppsAsync(default)).Single(a => a.Name == "Maya");
        await l.Master.SavePaymentAppAsync(maya.Id, new PaymentAppRequest(maya.Code, maya.Name, maya.SortOrder, IsActive: false), default);

        using var workbook = new XLWorkbook(new MemoryStream(await l.Billers.TemplateAsync(default)));

        var sheet = workbook.Worksheet(1);
        sheet.Row(1).CellsUsed().Select(c => c.GetString()).Should().Equal(BillerPaymentService.Headers);
        workbook.Worksheet("Lists").Column(1).CellsUsed().Select(c => c.GetString()).Should().Equal("GCash", "Bayad", "M Lhuillier");
        foreach (var header in new[] { "Account no.", "Reference no." })
            sheet.Row(1).CellsUsed().Single(c => c.GetString() == header).WorksheetColumn().Style.NumberFormat.Format.Should().Be("@", header);
    }

    [Fact]
    public async Task TheTemplate_OffersTheConsumers_AndFillsInTheNameOfTheAccount()
    {
        await using var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var (ben, ana, ana2, closed) = (await l.AddConsumerAsync("Ben Cruz", route), await l.AddConsumerAsync("Ana Reyes", route), await l.AddConsumerAsync("ANA REYES", route), await l.AddConsumerAsync("Closed Cora", route));
        (await l.Db.Consumers.SingleAsync(c => c.Id == closed.Id)).ConsumerState = ConsumerStatus.Closed;
        await l.Db.SaveChangesAsync();
        await using var other = await Location.CreateAsync();

        using var workbook = new XLWorkbook(new MemoryStream(await l.Billers.TemplateAsync(default)));
        var (sheet, lists) = (workbook.Worksheet(1), workbook.Worksheet("Lists"));
        string[] Column(int n) => lists.Column(n).CellsUsed().Select(c => c.GetString()).ToArray();

        sheet.DataValidations.Select(v => sheet.Cell(1, v.Ranges.First().FirstColumn().ColumnNumber()).GetString()).Should().BeEquivalentTo("Payment app", "Account no.", "Consumer name");
        sheet.DataValidations.Should().OnlyContain(v => v.Value.Length <= 255, "Excel refuses a longer one");
        Column(2).Should().Equal(ben.AccountNo, ana.AccountNo, ana2.AccountNo);
        Column(4).Should().HaveCount(2, "a name two consumers share is offered once").And.EndWith("Ben Cruz");
        Column(6).Should().Equal([ana.AccountNo, ana2.AccountNo, ben.AccountNo], "the accounts of one name sit together");

        sheet.Cell("C2").GetString().Should().BeEmpty();
        sheet.Cell("B2").SetValue(ben.AccountNo);
        sheet.Cell("B3").SetValue("999999");
        workbook.RecalculateAllFormulas();
        (sheet.Cell("C2").GetString(), sheet.Cell("C3").GetString()).Should().Be(("Ben Cruz", ""));
        sheet.Cell("B2").Clear(XLClearOptions.Contents); sheet.Cell("B3").Clear(XLClearOptions.Contents);
        WaterWorks.Tests.Import.TemplateCopy.Keep(workbook, "biller-payments");
    }

    [Fact]
    public async Task AnUpload_PaysTheOldestFirst_WithItsOwnNumbers_AndNoCashSession()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        var file = File(Row(2, c.Ana.AccountNo, "400", date: "2026-12-17", paidBy: "Ben"), Row(3, c.Ana.AccountNo, "150.00", date: "12/16/2026"));

        var preview = await l.Billers.PreviewAsync(file, default);

        (preview.Valid, preview.Invalid, preview.PaymentTotal).Should().Be((2, 0, 550m));
        preview.ByApp.Should().Equal(new AppTotal("GCash", 2, 550m));
        preview.Payments.Select(p => (p.Row, p.BalanceBefore, p.BalanceAfter, p.Advance)).Should().Equal((3, 478m, 328m, 0m), (2, 328m, -72m, 72m));
        (await l.Db.Payments.CountAsync()).Should().Be(0, "checking saves nothing");

        var result = await l.Billers.CommitAsync(file, default);

        (result.Imported, result.PaymentTotal, result.FirstNumber, result.LastNumber).Should().Be((2, 550m, "EP-000001", "EP-000002"));
        var payments = (await l.Cashiering.SearchPaymentsAsync(new PaymentQuery(), false, default)).Items;
        var first = payments.Single(p => p.ReceiptNumber == "EP-000001");
        (first.TransactionDate, first.Amount, first.ChannelName, first.Reference, first.IsBiller).Should().Be((new DateOnly(2026, 12, 16), 150m, "GCash", "REF-3", true));
        first.Allocations.Select(a => a.Amount).Should().BeEquivalentTo([100m, 50m]);
        payments.Single(p => p.ReceiptNumber == "EP-000002").Should().Match<PaymentDto>(p => p.AdvanceAmount == 72m && p.PayorName == "Ben");
        (await l.Receivables.GetDueAsync(c.Ana.Id, default)).Should().Match<Core.Billing.ConsumerDue>(d => d.Balance == -72m && d.AdvanceCredit == 72m);
        (await l.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Payment && e.Credit > 0)).Should().Be(2);

        // The counter's receipts go on as if nothing happened.
        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        (await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 10m, null, null, null, "k"), default)).ReceiptNumber.Should().Be("00000001");
    }

    [Fact]
    public async Task TheAccountNumberTypedAsTheReference_IsStopped()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());

        (await ProblemsAsync(l, Row(2, ana.AccountNo, reference: ana.AccountNo)))
            .Should().ContainSingle().Which.Errors.Should().ContainSingle().Which.Should().StartWith("Reference no. is the same as the account number.");
    }

    [Theory]
    [InlineData("Payment app", null, "Choose the payment app.")]
    [InlineData("Payment app", "PayPal", "Unknown payment app 'PayPal'*")]
    [InlineData("Payment app", "Cash", "Unknown payment app 'Cash'*")]
    [InlineData("Reference no.", null, "Reference no. is required.")]
    [InlineData("Reference no.", "1.02346E+12", "Excel shortened*")]
    [InlineData("Payment date", null, "Payment date is required.")]
    [InlineData("Payment date", "yesterday", "Payment date 'yesterday' is not a date.")]
    [InlineData("Payment date", "2026-12-19", "The payment date is in the future.")]
    [InlineData("Payment date", "2026-11-30", "November 2026 is locked*")]
    [InlineData("Account no.", null, "Account no. is required.")]
    [InlineData("Account no.", "999999", "No consumer has account no. 999999.")]
    [InlineData("Amount", null, "Amount is required.")]
    [InlineData("Amount", "abc", "Amount 'abc' is not a number.")]
    [InlineData("Amount", "0", "The amount must be more than 0.")]
    [InlineData("Amount", "-5", "The amount must be more than 0.")]
    [InlineData("Amount", "10.005", "The amount can have at most two decimals.")]
    public async Task ARowThatCantPost_SaysWhy(string column, string? value, string message)
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        l.Db.BillingPeriods.Add(new BillingPeriod { Year = 2026, Month = 11, IsLocked = true });
        await l.Db.SaveChangesAsync();
        var row = Row(2, ana.AccountNo);
        var cells = new Dictionary<string, string?>(row.Cells) { [column] = value };

        var problems = await ProblemsAsync(l, row with { Cells = cells });

        problems.Should().ContainSingle().Which.Errors.Should().ContainSingle().Which.Should().Match(message);
        var act = () => l.Billers.CommitAsync(File(row with { Cells = cells }), default);
        await act.Should().ThrowAsync<RuleException>().WithMessage("1 row(s) have problems*");
    }

    [Fact]
    public async Task AnInactiveApp_IsRefused()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var gcash = (await l.Master.GetPaymentAppsAsync(default)).Single(a => a.Name == "GCash");
        await l.Master.SavePaymentAppAsync(gcash.Id, new PaymentAppRequest(gcash.Code, gcash.Name, 1, false), default);

        (await ProblemsAsync(l, Row(2, ana.AccountNo))).Single().Errors.Single().Should().StartWith("GCash is inactive");
    }

    [Theory]
    [InlineData("REYES, ANA", false)]
    [InlineData("Ana M. Reyés", false)]
    [InlineData("Ben Cruz", true)]
    [InlineData("Ana Cruz", true)]
    public async Task ADifferentName_IsAWarning_NotAnError(string name, bool warned)
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());

        var preview = await l.Billers.PreviewAsync(File(Row(2, ana.AccountNo, name: name)), default);

        (preview.Valid, preview.Problems.Count).Should().Be((1, warned ? 1 : 0));
        if (warned) preview.Problems[0].Warnings.Single().Should().Contain("belongs to Ana Reyes");
    }

    [Fact]
    public async Task AReference_PostsOncePerApp_InTheFileAndAcrossFiles()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());

        // The same number typed with spaces is the same number; another app may use it too.
        var twice = await ProblemsAsync(l, Row(2, ana.AccountNo, reference: "1023456789"), Row(3, ana.AccountNo, reference: "1023 456 789"), Row(4, ana.AccountNo, reference: "1023456789", app: "Maya"));
        twice.Should().ContainSingle(p => p.Errors.Count > 0).Which.Should().Match<ImportRowProblem>(p => p.Row == 3 && p.Errors[0].EndsWith("is also on line 2."));

        await l.Billers.CommitAsync(File(Row(2, ana.AccountNo, reference: "1023456789")), default);
        var again = await l.Billers.PreviewAsync(File(Row(2, ana.AccountNo, reference: "1023456789"), Row(3, ana.AccountNo)), default);
        (again.Valid, again.Invalid).Should().Be((1, 1));
        again.Problems.Single().Errors.Single().Should().EndWith("is already posted as EP-000001.");
    }

    [Fact]
    public async Task TheSameUploadSentAgain_PostsNothing_AndAnswersAsTheFirstTime()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var file = File(Row(2, ana.AccountNo));

        var first = await l.Billers.CommitAsync(file, default);
        var again = await l.Billers.CommitAsync(file, default);

        again.Should().BeEquivalentTo(first with { Repeated = true });
        (await l.Db.Payments.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task GoodRowsCanPost_WhileTheProblemRowsAreLeftOut()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());

        var result = await l.Billers.CommitAsync(File(Row(2, ana.AccountNo), Row(3, "nobody")) with { SkipInvalid = true }, default);

        (result.Imported, result.Skipped, result.PaymentTotal).Should().Be((1, 1, 150m));
        var nothing = () => l.Billers.CommitAsync(File(Row(3, "nobody")) with { SkipInvalid = true }, default);
        await nothing.Should().ThrowAsync<RuleException>().WithMessage("There is no payment to post.");
    }

    [Fact]
    public async Task AReversedUpload_NeedsNoSession_AndItsReferenceCanBeUploadedForTheRightAccount()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        var ben = await l.AddConsumerAsync("Ben Cruz", await l.AddRouteAsync());
        await l.Billers.CommitAsync(File(Row(2, c.Ana.AccountNo, reference: "X1")), default);
        var posted = (await l.Cashiering.SearchPaymentsAsync(new PaymentQuery(Search: "X1"), true, default)).Items.Single();

        (await l.Cashiering.ReverseAsync(posted.Id, new ReversePaymentRequest("Wrong account"), default)).Status.Should().Be("Reversed");

        (await l.Receivables.GetDueAsync(c.Ana.Id, default)).Balance.Should().Be(478m);
        await l.Billers.CommitAsync(File(Row(2, ben.AccountNo, reference: "X1")), default);
        (await l.Receivables.GetDueAsync(ben.Id, default)).Balance.Should().Be(-150m);
        var twice = () => l.Cashiering.ReverseAsync(posted.Id, new ReversePaymentRequest("Again"), default);
        await twice.Should().ThrowAsync<RuleException>().WithMessage("EP-000001 was already reversed.");

        // The reference now pays Ben's account: it can't pay Ana's too.
        var undo = () => l.Cashiering.UndoReversalAsync(posted.Id, new UndoReversalRequest("Oops"), default);
        await undo.Should().ThrowAsync<RuleException>().WithMessage("*was uploaded again as EP-000002*");
        var bens = (await l.Cashiering.SearchPaymentsAsync(new PaymentQuery(Search: "EP-000002"), true, default)).Items.Single();
        await l.Cashiering.ReverseAsync(bens.Id, new ReversePaymentRequest("It was Ana's"), default);
        (await undo()).Status.Should().Be("Posted");
        (await l.Receivables.GetDueAsync(c.Ana.Id, default)).Balance.Should().Be(328m);
        var again = () => l.Billers.CommitAsync(File(Row(2, ben.AccountNo, reference: "X1")), default);
        await again.Should().ThrowAsync<RuleException>("the reference is taken again");
    }

    [Fact]
    public async Task UploadsStayOutOfTheDrawer_ShowInCollections_AndOnlyToTheirUploaderAndManagers()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(500m), default);
        await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 100m, null, null, null, "k"), default);

        await l.Billers.CommitAsync(File(Row(2, c.Ana.AccountNo, "200", date: "2026-12-18")), default);

        (await l.Cashiering.GetMySessionAsync(default))!.Should().Match<SessionDto>(s => s.ExpectedCash == 600m && s.Payments == 1);
        var today = new DateOnly(2026, 12, 18);
        var report = await l.Cashiering.GetCollectionsAsync(today, today, default);
        report.Rows.Should().BeEquivalentTo([new CollectionRow(today, "Cash", "cashier@example.com", 1, 100m), new CollectionRow(today, "GCash", "cashier@example.com", 1, 200m)]);
        (await l.Cashiering.SearchPaymentsAsync(new PaymentQuery(), false, default)).Total.Should().Be(2);
        l.User.UserId = Guid.NewGuid();
        (await l.Cashiering.SearchPaymentsAsync(new PaymentQuery(), false, default)).Total.Should().Be(0);
        (await l.Cashiering.SearchPaymentsAsync(new PaymentQuery(), true, default)).Total.Should().Be(2);
    }

    [Fact]
    public async Task ThePaymentApps_AreNotTakenAtTheCounter()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var l = c.L;
        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var gcash = (await l.Cashiering.GetChannelsAsync(default)).Single(x => x.Name == "GCash");

        var act = () => l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, gcash.Id, 10m, null, "1", null, "k"), default);

        gcash.IsBiller.Should().BeTrue();
        await act.Should().ThrowAsync<RuleException>().WithMessage("GCash payments are uploaded*");
    }

    [Fact]
    public async Task AnotherLocationsAccounts_AreNotFound_AndItsReferencesDontClash()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database);
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002"));
        var ana = await a.AddConsumerAsync("Ana Reyes", await a.AddRouteAsync(), "A-1");
        var ben = await b.AddConsumerAsync("Ben Cruz", await b.AddRouteAsync(), "B-1");

        (await ProblemsAsync(b, Row(2, "A-1"))).Single().Errors.Single().Should().StartWith("No consumer has account");
        await a.Billers.CommitAsync(File(Row(2, ana.AccountNo, reference: "X1")), default);
        (await b.Billers.CommitAsync(File(Row(2, ben.AccountNo, reference: "X1")), default)).Imported.Should().Be(1);
        (await a.Db.Payments.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task IfTheSaveFails_NothingIsPosted()
    {
        using var database = new SqliteTestDatabase();
        await using var l = await Location.CreateAsync(database);
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var file = File(Row(2, ana.AccountNo), Row(3, ana.AccountNo));

        database.FailOnSave = 1;
        var act = () => l.Billers.CommitAsync(file, default);
        await act.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();

        await using var fresh = await Location.CreateAsync(database, setUp: false);
        (await fresh.Db.Payments.CountAsync() + await fresh.Db.LedgerEntries.CountAsync() + await fresh.Db.ImportBatches.CountAsync()).Should().Be(0);
        (await fresh.Billers.CommitAsync(file, default)).FirstNumber.Should().Be("EP-000001");
    }

    [Fact]
    public async Task ALocationSetUpBeforeTheSeriesExisted_GetsItOnTheFirstUpload()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        l.Db.NumberSeries.RemoveRange(l.Db.NumberSeries.Where(s => s.Code == NumberSeriesCodes.ElectronicPayment));
        await l.Db.SaveChangesAsync();

        (await l.Billers.CommitAsync(File(Row(2, ana.AccountNo), Row(3, ana.AccountNo)), default)).LastNumber.Should().Be("EP-000002");
    }

    [Fact]
    public async Task PaymentApps_CanBeAdded_ButNotUnderANameInUse()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());

        await l.Master.SavePaymentAppAsync(null, new PaymentAppRequest("PALAWAN", "Palawan Express", 9), default);

        (await l.Billers.PreviewAsync(File(Row(2, ana.AccountNo, app: "palawan express")), default)).Valid.Should().Be(1);
        var code = () => l.Master.SavePaymentAppAsync(null, new PaymentAppRequest("CASH", "Other", 9), default);
        await code.Should().ThrowAsync<RuleException>().WithMessage("CASH is already used.");
        var name = () => l.Master.SavePaymentAppAsync(null, new PaymentAppRequest("GC2", "GCash", 9), default);
        await name.Should().ThrowAsync<RuleException>().WithMessage("GCash is already used.");
        var cash = await l.Db.PaymentChannels.SingleAsync(x => x.Code == "CASH");
        var notAnApp = () => l.Master.SavePaymentAppAsync(cash.Id, new PaymentAppRequest("CASH", "Cash", 1), default);
        await notAnApp.Should().ThrowAsync<NotFoundException>();
    }
}
