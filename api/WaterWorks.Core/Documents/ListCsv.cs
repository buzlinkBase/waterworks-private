using System.Globalization;
using System.Text;

namespace WaterWorks.Core.Documents;

/// <summary>A plain list as CSV: one header row, then the rows, dates as yyyy-MM-dd and numbers without separators. UTF-8 with a mark, so Excel reads the letters right.</summary>
public static class ListCsv
{
    public static byte[] Create(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        var text = new StringBuilder();
        void Line(IEnumerable<string> cells) => text.Append(string.Join(",", cells)).Append("\r\n");
        Line(headers.Select(Quote));
        foreach (var row in rows) Line(row.Select(Cell));
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Cell(object? value) => value switch
    {
        null => "",
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        decimal or int or long => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        _ => Quote(value.ToString() ?? ""),
    };

    /// <summary>A text that starts like a formula gets an apostrophe, so a spreadsheet never runs it.</summary>
    private static string Quote(string text)
    {
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r') text = "'" + text;
        return text.IndexOfAny([',', '"', '\r', '\n']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
    }
}
