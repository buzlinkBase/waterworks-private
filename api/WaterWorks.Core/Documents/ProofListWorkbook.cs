using ClosedXML.Excel;
using WaterWorks.Core.Billing;

namespace WaterWorks.Core.Documents;

/// <summary>The proof list as a spreadsheet: every bill with its figures and warnings, and who could not be billed and why.</summary>
public static class ProofListWorkbook
{
    public static byte[] Create(RunSummary run, IReadOnlyList<BillListItem> bills, IReadOnlyList<ExceptionDto> exceptions)
    {
        using var workbook = new XLWorkbook();

        var sheet = workbook.AddWorksheet("Bills");
        sheet.Cell(1, 1).Value = $"Proof list: {run.PeriodName} · {run.ScopeName} · {run.Status}";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        string[] headers = ["Bill no.", "Account no.", "Consumer", "Zone", "Route", "Previous reading", "Present reading", "Consumption (m³)", "Charges", "Previous balance", "Total due", "Advance left", "Status", "Warnings"];
        for (var i = 0; i < headers.Length; i++) sheet.Cell(3, i + 1).Value = headers[i];
        sheet.Range(3, 1, 3, headers.Length).Style.Font.Bold = true;
        sheet.Range(3, 1, 3, headers.Length).Style.Fill.BackgroundColor = XLColor.LightGray;

        var row = 4;
        foreach (var bill in bills)
        {
            sheet.Cell(row, 1).Value = bill.BillNumber ?? "";
            sheet.Cell(row, 2).Value = bill.AccountNo;
            sheet.Cell(row, 3).Value = bill.ConsumerName;
            sheet.Cell(row, 4).Value = bill.ZoneName;
            sheet.Cell(row, 5).Value = bill.RouteName;
            sheet.Cell(row, 6).Value = bill.PreviousReading;
            sheet.Cell(row, 7).Value = bill.CurrentReading;
            sheet.Cell(row, 8).Value = bill.Consumption;
            sheet.Cell(row, 9).Value = bill.CurrentCharges;
            sheet.Cell(row, 10).Value = bill.PreviousBalance;
            sheet.Cell(row, 11).Value = bill.TotalDue;
            sheet.Cell(row, 12).Value = bill.AdvanceLeft;
            sheet.Cell(row, 13).Value = bill.State;
            sheet.Cell(row, 14).Value = string.Join(", ", bill.Warnings);
            row++;
        }
        sheet.Cell(row, 8).Value = "Totals";
        sheet.Cell(row, 9).FormulaA1 = $"SUM(I4:I{Math.Max(4, row - 1)})";
        sheet.Cell(row, 11).FormulaA1 = $"SUM(K4:K{Math.Max(4, row - 1)})";
        sheet.Cell(row, 12).FormulaA1 = $"SUM(L4:L{Math.Max(4, row - 1)})";
        sheet.Range(row, 8, row, 12).Style.Font.Bold = true;
        sheet.Range(4, 9, row, 12).Style.NumberFormat.Format = "#,##0.00";
        sheet.Columns().AdjustToContents();

        var issues = workbook.AddWorksheet("Exceptions");
        string[] issueHeaders = ["Account no.", "Consumer", "Route", "Problem", "Details", "Billed with"];
        for (var i = 0; i < issueHeaders.Length; i++) issues.Cell(1, i + 1).Value = issueHeaders[i];
        issues.Range(1, 1, 1, issueHeaders.Length).Style.Font.Bold = true;
        issues.Range(1, 1, 1, issueHeaders.Length).Style.Fill.BackgroundColor = XLColor.LightGray;
        var line = 2;
        foreach (var e in exceptions)
        {
            issues.Cell(line, 1).Value = e.AccountNo;
            issues.Cell(line, 2).Value = e.ConsumerName;
            issues.Cell(line, 3).Value = e.RouteName;
            issues.Cell(line, 4).Value = e.Kind;
            issues.Cell(line, 5).Value = e.Message;
            issues.Cell(line, 6).Value = e.BilledWith ?? "";
            line++;
        }
        issues.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
