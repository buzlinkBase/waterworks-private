using ClosedXML.Excel;

namespace WaterWorks.Core.Import;

/// <summary>
/// A blank file to fill in: the headers on the first sheet (the one an import reads) and the choices of its
/// dropdowns on a hidden second one.
/// </summary>
internal sealed class TemplateWorkbook : IDisposable
{
    private readonly XLWorkbook _workbook = new();
    private readonly IXLWorksheet _sheet, _lists;
    private readonly List<string> _headers;
    private int _nextList = 1;

    /// <param name="text">Columns kept as text, so Excel does not turn 000123 into 123, or the size 1/2 into a date.</param>
    public TemplateWorkbook(string name, IReadOnlyList<string> headers, params string[] text)
    {
        _headers = headers.ToList();
        _sheet = _workbook.Worksheets.Add(name);
        _lists = _workbook.Worksheets.Add("Lists");
        for (var i = 0; i < _headers.Count; i++)
        {
            _sheet.Cell(1, i + 1).Value = _headers[i];
            _sheet.Column(i + 1).Width = 18;
            if (text.Contains(_headers[i])) _sheet.Column(i + 1).Style.NumberFormat.Format = "@";
        }
        _sheet.Row(1).Style.Font.Bold = true;
        _sheet.SheetView.FreezeRows(1);
    }

    private string Letter(string header) => _sheet.Column(_headers.IndexOf(header) + 1).ColumnLetter();

    public void Set(int row, string header, string value) => _sheet.Cell(row, Letter(header)).SetValue(value);

    /// <param name="strict">Only what the list holds. Otherwise a new name may be typed, and the import can add it.</param>
    public void Choice(string header, IReadOnlyList<string> values, bool strict = true)
    {
        if (!_headers.Contains(header) || values.Count == 0) return;
        var column = Fill(values);
        Dropdown(header, $"Lists!${column}$1:${column}${values.Count}", strict);
    }

    /// <summary>
    /// Choices that follow what the row says in other columns. Pairs of one key must sit together: the dropdown
    /// takes that block. A key over several columns joins them with "|".
    /// </summary>
    public void Dependent(string header, string[] keyHeaders, IReadOnlyList<(string Key, string Value)> pairs)
    {
        if (!_headers.Contains(header) || pairs.Count == 0) return;
        var keys = Fill(pairs.Select(p => p.Key).ToList());
        var values = Fill(pairs.Select(p => p.Value).ToList());
        var key = string.Join("&\"|\"&", keyHeaders.Select(h => $"${Letter(h)}2"));
        Dropdown(header, $"OFFSET(Lists!${values}$1,MATCH({key},Lists!${keys}:${keys},0)-1,0,COUNTIF(Lists!${keys}:${keys},{key}),1)", strict: false);
    }

    /// <summary>How many lines fill in the name by themselves. Further lines still have the dropdowns.</summary>
    public const int LookupRows = 2_000;

    /// <summary>
    /// An account and its owner's name, each with a dropdown. Choosing the account fills in the name; choosing the name
    /// first leaves only the accounts of that name to choose from. Other values may be typed: the upload checks them.
    /// </summary>
    public void AccountAndName(string accountHeader, string nameHeader, IReadOnlyList<(string Account, string Name)> consumers)
    {
        if (consumers.Count == 0) return;
        var byAccount = consumers.OrderBy(c => c.Account, StringComparer.OrdinalIgnoreCase).ToList();
        // Grouped as Excel compares, ignoring case, so the accounts of one name sit together.
        var byName = consumers.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
        var accounts = Fill(byAccount.Select(c => c.Account).ToList());
        var owners = Fill(byAccount.Select(c => c.Name).ToList());
        var names = Fill(byName.Select(g => g.Key).ToList());
        var groupNames = Fill(byName.SelectMany(g => g.Select(_ => g.Key)).ToList());
        var groupAccounts = Fill(byName.SelectMany(g => g.Select(c => c.Account)).ToList());

        var (account, name) = (Letter(accountHeader), Letter(nameHeader));
        // Once an account is chosen the whole list is back, so it can be changed.
        Dropdown(accountHeader, $"IF(OR(${name}2=\"\",${account}2<>\"\",COUNTIF(Lists!${groupNames}:${groupNames},${name}2)=0),Lists!${accounts}$1:${accounts}${consumers.Count},"
            + $"OFFSET(Lists!${groupAccounts}$1,MATCH(${name}2,Lists!${groupNames}:${groupNames},0)-1,0,COUNTIF(Lists!${groupNames}:${groupNames},${name}2),1))", strict: false,
            "This account was not in your list when the template was made. Keep it if you are sure.");
        Dropdown(nameHeader, $"Lists!${names}$1:${names}${byName.Count}", strict: false, message: null);
        for (var row = 2; row <= LookupRows + 1; row++)
            _sheet.Cell(row, name).FormulaA1 = $"IF(${account}{row}=\"\",\"\",IFERROR(INDEX(Lists!${owners}$1:${owners}${consumers.Count},MATCH(${account}{row},Lists!${accounts}$1:${accounts}${consumers.Count},0)),\"\"))";
        _sheet.Column(name).Width = 32;
        _workbook.FullCalculationOnLoad = true;
    }

    private string Fill(IReadOnlyList<string> values)
    {
        var column = _lists.Column(_nextList++).ColumnLetter();
        for (var i = 0; i < values.Count; i++) _lists.Cell(i + 1, column).SetValue(values[i]);
        return column;
    }

    private const string NewName = "Not in your setup yet. Keep it to add it when you import.";

    /// <param name="message">What to say about a value that is not in the list, when it may be kept. Null: nothing.</param>
    private void Dropdown(string header, string source, bool strict, string? message = NewName)
    {
        var letter = Letter(header);
        var rule = _sheet.Range($"{letter}2:{letter}{ConsumerImportService.MaxRows + 1}").CreateDataValidation();
        rule.List(source, true);
        rule.IgnoreBlanks = true;
        rule.ShowErrorMessage = strict || message is not null;
        rule.ErrorStyle = strict ? XLErrorStyle.Stop : XLErrorStyle.Information;
        rule.ErrorTitle = header;
        rule.ErrorMessage = strict ? "Choose from the list." : message ?? string.Empty;
    }

    public byte[] Save()
    {
        _lists.Hide();
        using var stream = new MemoryStream();
        _workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public void Dispose() => _workbook.Dispose();
}
