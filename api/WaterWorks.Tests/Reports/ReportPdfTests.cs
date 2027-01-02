using System.Net;
using System.Text;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Reports;
using WaterWorks.Tests.Api;
using WaterWorks.Tests.Cashiering;

namespace WaterWorks.Tests.Reports;

public class ReportPdfTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);
    private static readonly BillDocumentOptions Options = new("JDA Water District", "Poblacion, Sample City", null);

    private static void ShouldBeAPdf(byte[] file, string name)
    {
        Encoding.ASCII.GetString(file, 0, 5).Should().Be("%PDF-", name);
        // Set WATERWORKS_PDF_DIR to keep the files and look at them.
        if (Environment.GetEnvironmentVariable("WATERWORKS_PDF_DIR") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, $"{name}.pdf"), file);
    }

    [Fact]
    public async Task EveryListedReport_PrintsAsAPdf_WithRowsOrWithout()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 500m, null, null, null, Guid.NewGuid().ToString()), default);
        var service = new ReportService(c.L.Uow, c.L.Time);
        var query = new ReportQuery(c.L.Db.BillingPeriods.Single().Id, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), c.Ana.Id);

        foreach (var info in service.Catalog)
        {
            var report = await service.RunAsync(info.Key, query, default);
            ShouldBeAPdf(ReportPdf.Render(report, Today, Options), info.Key);
            ShouldBeAPdf(ReportPdf.Render(report with { Rows = [] }, Today, Options), $"{info.Key}-empty");
        }
    }

    [Fact]
    public void AWideReport_WithLargeAmountsAndLongNames_FitsThePage_OverManyPages()
    {
        string[] columns = ["Period", "Bill no.", "Meter no.", "Present reading", "Consumption (m³)", "Water charge", "Maintenance fee", "E-VAT", "Other surcharges", "Early payment discount", "Other discounts", "Penalty", "Current charges", "Previous balance", "Total due", "Advance left", "Due date", "Date paid", "Amount paid", "OR no.", "Balance left"];
        IReadOnlyList<object?> Row(int i) => [$"September {2000 + i % 30}", $"B-{i:00000000}", "2024-09210634", 12345.5m, 1234m, 123456.78m, 25m, 14814.81m, 0m, 5m, 0m, 9.96m, 138297.59m, 1426.57m, 139724.16m, 0m, Today, Today, 139724.16m, "OR-00092375, OR-00094981", 0m];
        var rows = Enumerable.Range(1, 2000).Select(Row).ToList();

        ShouldBeAPdf(ReportPdf.Render(new ReportResult("wide", "Consumer ledger", "000001 · Maria Concepcion de los Santos-Villanueva", columns, rows, Row(0)), Today, Options), "wide");
    }
}

public class ReportPdfApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public ReportPdfApiTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task ThePdf_NeedsTheExportPermission_AndAKnownReport()
    {
        var tenant = Guid.NewGuid();
        var viewer = _factory.ClientFor(tenant, "waterworks:Water Reports:View");
        var exporter = _factory.ClientFor(tenant, "waterworks:Water Reports:View", "waterworks:Water Reports:Export");

        (await viewer.GetAsync("/api/v1/reports/consumer-list/pdf")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await exporter.GetAsync("/api/v1/reports/nothing/pdf")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var file = await exporter.GetAsync("/api/v1/reports/consumer-list/pdf");
        (file.StatusCode, file.Content.Headers.ContentType!.MediaType).Should().Be((HttpStatusCode.OK, "application/pdf"));
    }
}
