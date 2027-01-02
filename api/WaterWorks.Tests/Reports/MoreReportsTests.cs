using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Cashiering;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Reports;

/// <summary>Ana owes 478.00: 100.00 opening balance of October 31 and the December bill of 378.00, due December 20. Today is December 18, 2026.</summary>
public class MoreReportsTests
{
    private static readonly DateOnly First = new(2026, 12, 1), Last = new(2026, 12, 31);
    private static readonly ReportQuery December = new(From: First, To: Last);

    private static Task<ReportResult> RunAsync(CashieringTests.Counter c, string key, ReportQuery? q = null) => new ReportService(c.L.Uow, c.L.Time).RunAsync(key, q ?? December, default);
    private static ReceivePaymentRequest Pay(CashieringTests.Counter c, decimal amount, ChannelDto? channel = null, string? reference = null) =>
        new(c.Ana.Id, (channel ?? c.Cash).Id, amount, null, reference, null, Guid.NewGuid().ToString());
    private static object? At(ReportResult r, IReadOnlyList<object?> row, string column) => row[r.Columns.ToList().IndexOf(column)];

    private static void AddLine(CashieringTests.Counter c, BillLineKind kind, string description, decimal amount)
    {
        var bill = c.L.Db.Bills.Single(b => b.ConsumerId == c.Ana.Id);
        c.L.Db.BillLines.Add(new BillLine { Id = Guid.NewGuid(), BillId = bill.Id, Kind = kind, Description = description, Quantity = 1, Rate = amount, Amount = amount });
    }

    [Fact]
    public async Task EveryListedReport_Runs_AndItsRowsAndTotalsFitItsColumns()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await RunAllAsync(c);
    }

    /// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
    [Fact]
    public async Task EveryListedReport_Runs_OnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("99999999-0000-0000-0000-000000000009"));
        await RunAllAsync(await CashieringTests.SetUpAsync(l));
    }

    private static async Task RunAllAsync(CashieringTests.Counter c)
    {
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 500m), default);
        AddLine(c, BillLineKind.Surcharge, "E-VAT (12%)", 45m);
        AddLine(c, BillLineKind.Discount, "Senior citizen", -3m);
        await c.L.Db.SaveChangesAsync();
        var service = new ReportService(c.L.Uow, c.L.Time);

        service.Catalog.Select(i => i.Key).Should().OnlyHaveUniqueItems();
        foreach (var info in service.Catalog)
        {
            var r = await service.RunAsync(info.Key, new ReportQuery(c.L.Db.BillingPeriods.Single().Id, First, Last, c.Ana.Id), default);
            (r.Key, r.Title).Should().Be((info.Key, info.Title));
            r.Rows.Where(row => row.Count != r.Columns.Count).Should().BeEmpty(info.Key);
            if (r.Totals is not null) r.Totals.Should().HaveCount(r.Columns.Count, info.Key);
            info.Group.Should().NotBeEmpty();
        }
    }

    /// <summary>Opens every link of every report, and of the reports those open.</summary>
    [Fact]
    public async Task EveryLink_OpensSomethingThatExists()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 500m), default);
        var wrong = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Keyed twice"), default);
        AddLine(c, BillLineKind.Surcharge, "E-VAT (12%)", 45m);
        AddLine(c, BillLineKind.Discount, "Senior citizen", -3m);
        c.L.Db.Adjustments.Add(new Adjustment { Id = Guid.NewGuid(), ConsumerId = c.Ana.Id, BillId = c.L.Db.Bills.Single().Id, Kind = MemoKind.Credit, Amount = 5m, Reason = "Goodwill", RequestedBy = "Staff" });
        await c.L.Db.SaveChangesAsync();
        var memo = c.L.Db.Adjustments.Single();
        memo.CreatedAt = new DateTime(2026, 12, 10);
        await c.L.Db.SaveChangesAsync();
        var service = new ReportService(c.L.Uow, c.L.Time);

        var waiting = new Queue<(string From, string Key, ReportQuery Query)>(service.Catalog.Select(i => ("menu", i.Key, new ReportQuery(c.L.Db.BillingPeriods.Single().Id, First, Last, c.Ana.Id))));
        var seen = new HashSet<(string, ReportQuery)>();
        var kinds = new HashSet<string>();
        while (waiting.TryDequeue(out var next))
        {
            if (!seen.Add((next.Key, next.Query))) continue;
            var r = await service.RunAsync(next.Key, next.Query, default);
            if (next.From != "menu") r.Rows.Should().NotBeEmpty($"{next.From} opens {next.Key} with {next.Query}");
            if (r.Links is null) continue;
            r.Links.Should().HaveCount(r.Rows.Count, next.Key);
            foreach (var (row, links) in r.Rows.Zip(r.Links))
                foreach (var (column, link) in links)
                {
                    column.Should().BeInRange(0, r.Columns.Count - 1, next.Key);
                    if (row[column] is null or "" or 0 or 0m) continue;   // the page shows no link there
                    kinds.Add(link.Kind);
                    switch (link.Kind)
                    {
                        case "consumer": c.L.Db.Consumers.Any(x => x.Id == link.Id).Should().BeTrue(next.Key); break;
                        case "bill": c.L.Db.Bills.Any(x => x.Id == link.Id).Should().BeTrue(next.Key); break;
                        case "receipt": c.L.Db.Payments.Any(x => x.Id == link.Id).Should().BeTrue(next.Key); break;
                        default: waiting.Enqueue((next.Key, link.Report!, link.Query!)); break;
                    }
                }
        }
        kinds.Should().BeEquivalentTo("consumer", "bill", "receipt", "report");
    }

    [Fact]
    public async Task AFigure_OpensAListThatAddsUpToIt()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 60m, c.Check, "CHK-1"), default);
        var wrong = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Keyed twice"), default);
        AddLine(c, BillLineKind.Surcharge, "Environmental fee (21 m³ × 0.5)", 10.5m);
        AddLine(c, BillLineKind.Surcharge, "E-VAT (12%)", 45m);
        await c.L.Db.SaveChangesAsync();
        var service = new ReportService(c.L.Uow, c.L.Time);
        var month = new ReportQuery(c.L.Db.BillingPeriods.Single().Id, First, Last);

        foreach (var (key, figure, column) in new[]
        {
            ("collections", "Collected", "Amount"), ("collections", "Reversed amount", "Amount"), ("collections-by-cashier", "Collected", "Amount"), ("collections-by-cashier", "Reversed amount", "Amount"),
            ("surcharges", "Amount", "Amount"), ("bill-summary", "Charges", "Current charges"), ("revenue-by-class", "Current charges", "Current charges"),
            ("receivable-summary", "Ending balance", "Ending balance"), ("ending-balances", "Ending balance", "Balance"), ("consumer-list", "Balance", "Balance"),
        })
        {
            var r = await service.RunAsync(key, month, default);
            var at = r.Columns.ToList().IndexOf(figure);
            r.Rows.Should().NotBeEmpty(key);
            foreach (var (row, links) in r.Rows.Zip(r.Links!))
            {
                var opened = await service.RunAsync(links[at].Report!, links[at].Query!, default);
                At(opened, opened.Totals!, column).Should().Be(row[at], $"{key}: {figure}");
            }
        }
    }

    [Fact]
    public async Task ANarrowedReport_LeavesOutTheRest_AndSaysSo()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var period = c.L.Db.BillingPeriods.Single().Id;

        var here = await RunAsync(c, "proof-list", new ReportQuery(period, Classification: "Residential", Status: "Posted"));
        here.Rows.Should().ContainSingle();
        here.Subtitle.Should().EndWith(" · Residential · Posted");
        (await RunAsync(c, "proof-list", new ReportQuery(period, Status: "Draft"))).Rows.Should().BeEmpty();
        (await RunAsync(c, "proof-list", new ReportQuery(period, Zone: "Elsewhere"))).Rows.Should().BeEmpty();
        (await RunAsync(c, "ending-balances", December with { Zone = "Elsewhere" })).Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task TheReceivableSummary_StartsAtWhatWasOwed_AndEndsAtWhatIsOwed()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);
        var wrong = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Keyed twice"), default);

        foreach (var key in new[] { "receivable-summary", "ending-balances" })
        {
            var r = await RunAsync(c, key);
            foreach (var (column, amount) in new[] { ("Opening balance", 100m), ("Bills posted", 378m), ("Penalties", 0m), ("Other charges", 0m), ("Payments received", 250m), ("Credits", 0m), ("Reversals", 50m), ("Ending balance", 278m) })
            {
                At(r, r.Rows.Single(), column).Should().Be(amount, $"{key}: {column}");
                At(r, r.Totals!, column).Should().Be(amount, $"{key}: {column}");
            }
        }
    }

    [Fact]
    public async Task ABalanceHeldInAdvance_IsNotTakenOffWhatOthersOwe()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var berto = await c.L.AddConsumerAsync("Berto Lim", await c.L.AddRouteAsync());
        await c.L.Consumers.AddOpeningBalanceAsync(berto.Id, new WaterWorks.Core.Registry.OpeningBalanceRequest(new DateOnly(2026, 12, 2), 70m, "Opening balance"), default);
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 500m), default);

        var r = await RunAsync(c, "receivable-summary");
        (At(r, r.Totals!, "Ending balance"), At(r, r.Totals!, "Owed"), At(r, r.Totals!, "Held in advance"), At(r, r.Totals!, "Other charges")).Should().Be((48m, 70m, 22m, 70m));
        var advance = await RunAsync(c, "advance-payments");
        (At(advance, advance.Rows.Single(), "Paid on charges"), At(advance, advance.Rows.Single(), "Advance")).Should().Be((478m, 22m));
    }

    [Fact]
    public async Task ABillIsDelinquent_OnlyAfterItsDueDate()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var before = await RunAsync(c, "delinquent");   // the bill is due in two days; the opening balance has been late since November 1
        var row = before.Rows.Single();
        (At(before, row, "Overdue bills"), At(before, row, "Overdue on bills"), At(before, row, "Other overdue"), At(before, row, "Days late"), At(before, row, "Balance")).Should().Be((0, 0m, 100m, 48, 478m));

        c.L.Db.Bills.Single().DueDate = new DateOnly(2026, 12, 17);
        await c.L.Db.SaveChangesAsync();
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 150m), default);   // settles the opening balance first
        var after = await RunAsync(c, "delinquent");
        row = after.Rows.Single();
        (At(after, row, "Overdue bills"), At(after, row, "Total overdue"), At(after, row, "Other overdue"), At(after, row, "Days late")).Should().Be((1, 328m, 0m, 1));

        await c.L.Cashiering.ReceiveAsync(Pay(c, 328m), default);
        (await RunAsync(c, "delinquent")).Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task DelinquentConsumers_CanBeNarrowedToAZoneOrARoute()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var routeA = await c.L.AddRouteAsync();
        var routeB = await c.L.AddRouteAsync(route: "Route B");
        var sameName = await c.L.AddRouteAsync(barangay: "San Jose");   // another Zone 1 and Route A, in another barangay
        foreach (var (name, route, owed) in new[] { ("Ben Cruz", routeB, 20m), ("Cora Diaz", sameName, 3m) })
            await c.L.Consumers.AddOpeningBalanceAsync((await c.L.AddConsumerAsync(name, route)).Id, new(new DateOnly(2026, 10, 31), owed, "Opening balance"), default);

        async Task<(string Names, object? Overdue, string Subtitle)> For(Guid? zone, Guid? route)
        {
            var r = await RunAsync(c, "delinquent", new ReportQuery(ZoneId: zone, RouteId: route));
            return (string.Join(", ", r.Rows.Select(row => At(r, row, "Consumer")).Order()), At(r, r.Totals!, "Total overdue"), r.Subtitle);
        }

        (await For(null, null)).Should().Be(("Ana Reyes, Ben Cruz, Cora Diaz", 123m, "As of 2026-12-18 · 3 consumers"));
        (await For(routeA.ZoneId, null)).Should().Be(("Ana Reyes, Ben Cruz", 120m, "As of 2026-12-18 · 2 consumers · Zone 1"));
        (await For(routeA.ZoneId, routeB.Id)).Should().Be(("Ben Cruz", 20m, "As of 2026-12-18 · 1 consumer · Zone 1 · Route B"));
        (await For(null, sameName.Id)).Should().Be(("Cora Diaz", 3m, "As of 2026-12-18 · 1 consumer · Route A"));
        var unknown = () => For(Guid.NewGuid(), null);
        await unknown.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task DailyCash_ExpectsWhatTheCashierScreenExpects()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var session = await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(500m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);
        var wrong = await c.L.Cashiering.ReceiveAsync(Pay(c, 40m), default);
        await c.L.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Keyed twice"), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 60m, c.Check, "CHK-1"), default);

        var open = await RunAsync(c, "daily-cash");
        var row = open.Rows.Single();
        At(open, row, "Expected cash").Should().Be((await c.L.Cashiering.GetMySessionAsync(default))!.ExpectedCash).And.Be(600m);
        (At(open, row, "Cash received"), At(open, row, "Cash handed back"), At(open, row, "Other channels"), At(open, row, "Counted cash")).Should().Be((140m, 40m, 60m, null));

        await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(590m, "Ten short"), default);
        var closed = await RunAsync(c, "daily-cash");
        At(closed, closed.Rows.Single(), "Over or short").Should().Be(-10m);

        var byCashier = await RunAsync(c, "collections-by-cashier");
        byCashier.Rows.Should().HaveCount(2).And.OnlyContain(r => (string)r[0]! == session.CashierName);
        (At(byCashier, byCashier.Totals!, "Collected"), At(byCashier, byCashier.Totals!, "Reversed amount")).Should().Be((160m, 40m));
    }

    [Fact]
    public async Task Surcharges_AreAddedUpByName_WhateverTheBillAddsToIt()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        AddLine(c, BillLineKind.Surcharge, "Environmental fee (21 m³ × 0.5)", 10.5m);
        AddLine(c, BillLineKind.Surcharge, "Environmental fee (10 m³ × 0.5)", 5m);
        AddLine(c, BillLineKind.Surcharge, "E-VAT (exempt)", 0m);
        AddLine(c, BillLineKind.Surcharge, "Fee (old town)", 7m);
        AddLine(c, BillLineKind.ConsumerCharge, "Installment (3 of 6)", 50m);
        AddLine(c, BillLineKind.Discount, "Senior citizen", -3m);
        await c.L.Db.SaveChangesAsync();

        var r = await RunAsync(c, "surcharges");
        r.Rows.Select(x => (x[0], x[1], x[2], x[3], x[4])).Should().BeEquivalentTo(new (object?, object?, object?, object?, object?)[]
        {
            ("Surcharge", "Environmental fee", 1, 0, 15.5m), ("Surcharge", "E-VAT", 0, 1, 0m), ("Surcharge", "Fee (old town)", 1, 0, 7m), ("Add-on", "Installment", 1, 0, 50m),
        });
        At(r, r.Totals!, "Amount").Should().Be(72.5m);
        var discounts = await RunAsync(c, "discounts");
        At(discounts, discounts.Totals!, "Amount").Should().Be(3m);
    }

    [Fact]
    public async Task TheProofList_AndTheConsumerList_ShowWhatIsOwed()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var proof = await RunAsync(c, "proof-list", new ReportQuery(c.L.Db.BillingPeriods.Single().Id));
        (At(proof, proof.Totals!, "Water charge"), At(proof, proof.Totals!, "Current charges"), At(proof, proof.Totals!, "Previous balance"), At(proof, proof.Totals!, "Total due")).Should().Be((378m, 378m, 100m, 478m));

        var list = await RunAsync(c, "consumer-list");
        (At(list, list.Rows.Single(), "Meter no."), At(list, list.Rows.Single(), "Status"), At(list, list.Rows.Single(), "Balance")).Should().Be(("M-1", "Active", 478m));
        At(list, list.Rows.Single(), "Email").Should().Be("", "none was given");
        At(list, list.Totals!, "Balance").Should().Be(478m);

        const string email = "maria.concepcion.delossantos-villanueva@mail.example.com";
        c.L.Db.Consumers.Single().Email = email;
        await c.L.Db.SaveChangesAsync();
        list = await RunAsync(c, "consumer-list");
        At(list, list.Rows.Single(), "Email").Should().Be(email);
        list.Links!.Single()[list.Columns.ToList().IndexOf("Balance")].Report.Should().Be("ledger");
        var pdf = Core.Documents.ReportPdf.Render(list, new DateOnly(2026, 12, 18), new Core.Documents.BillDocumentOptions("Water Works", null, null));
        if (Environment.GetEnvironmentVariable("WATERWORKS_PDF_DIR") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, "consumer-list-email.pdf"), pdf);
    }
}
