using System.Text.RegularExpressions;
using WaterWorks.Core.Common;

namespace WaterWorks.Core.Billing;

/// <summary>
/// The text of a bill line, from a template the location wrote: "{name} on bill {bill} ({basis})". Only the
/// tokens a kind of charge offers are allowed, so a typo is caught when the template is saved, not on a bill.
/// </summary>
public static partial class LabelTemplate
{
    public const int MaxLength = 200;

    public static readonly IReadOnlyList<string> PenaltyTokens = ["name", "bill", "basis"];
    public static readonly IReadOnlyList<string> DiscountTokens = ["name", "code", "value"];

    [GeneratedRegex(@"\{([^{}]*)\}")]
    private static partial Regex Token();

    /// <summary>Cleans a template (empty becomes null) and throws a <see cref="RuleException"/> naming any token that isn't offered.</summary>
    public static string? Clean(string? template, IReadOnlyList<string> allowed)
    {
        var text = Text.Clean(template);
        if (text is null) return null;
        if (text.Length > MaxLength) throw new RuleException($"The bill text can be at most {MaxLength} characters.");
        var withoutTokens = Token().Replace(text, m =>
        {
            if (!allowed.Contains(m.Groups[1].Value))
                throw new RuleException($"{{{m.Groups[1].Value}}} isn't something the bill text can show. Use: {string.Join(", ", allowed.Select(a => "{" + a + "}"))}.");
            return string.Empty;
        });
        if (withoutTokens.Contains('{') || withoutTokens.Contains('}')) throw new RuleException("The bill text has an unmatched brace.");
        return text;
    }

    public static string Apply(string template, IReadOnlyDictionary<string, string> values) =>
        Token().Replace(template, m => values.GetValueOrDefault(m.Groups[1].Value, string.Empty)).Trim();
}
