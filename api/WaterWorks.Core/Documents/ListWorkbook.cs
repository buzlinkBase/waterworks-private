using ClosedXML.Excel;

namespace WaterWorks.Core.Documents;

/// <summary>A plain list as a spreadsheet: a title, a header row and the rows. Text is always written as text, so a value that starts with = never runs as a formula.</summary>
public static class ListWorkbook
{
    public static byte[] Create(string sheetName, string title, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(sheetName.Length > 31 ? sheetName[..31] : sheetName);
        sheet.Cell(1, 1).Value = title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        for (var i = 0; i < headers.Count; i++) sheet.Cell(3, i + 1).Value = headers[i];
        sheet.Range(3, 1, 3, headers.Count).Style.Font.Bold = true;
        sheet.Range(3, 1, 3, headers.Count).Style.Fill.BackgroundColor = XLColor.LightGray;

        var r = 4;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Count; c++)
            {
                var cell = sheet.Cell(r, c + 1);
                switch (row[c])
                {
                    case null: break;
                    case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0.00"; break;
                    case int n: cell.Value = n; break;
                    case DateOnly date: cell.Value = date.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "yyyy-mm-dd"; break;
                    case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm"; break;
                    default: cell.SetValue(row[c]!.ToString() ?? ""); break;
                }
            }
            r++;
        }
        sheet.SheetView.FreezeRows(3);
        sheet.Columns().AdjustToContents(1, Math.Min(r, 200));
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

}
