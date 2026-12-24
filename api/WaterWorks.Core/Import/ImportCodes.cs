using System.Text;
using System.Text.RegularExpressions;

namespace WaterWorks.Core.Import;

/// <summary>Codes for imported records that come with a name only.</summary>
internal static partial class ImportCodes
{
    /// <summary>"Brgy. San Jose 2" becomes "BRGYSANJOSE2": letters and digits, upper case, at most 12 characters.</summary>
    public static string Slug(string name)
    {
        var letters = NonAlphanumeric().Replace(name.Normalize(NormalizationForm.FormD), "").ToUpperInvariant();
        return letters.Length == 0 ? "X" : letters[..Math.Min(12, letters.Length)];
    }

    /// <summary>A code from the name that is not taken yet; it is added to <paramref name="taken"/>.</summary>
    public static string Unique(string name, HashSet<string> taken)
    {
        var baseCode = Slug(name);
        var code = baseCode;
        for (var n = 2; !taken.Add(code); n++) code = baseCode[..Math.Min(baseCode.Length, 16 - n.ToString().Length)] + n;
        return code;
    }

    [GeneratedRegex("[^A-Za-z0-9]")]
    private static partial Regex NonAlphanumeric();
}
