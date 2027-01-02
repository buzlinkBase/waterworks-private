using System.Text.RegularExpressions;

namespace WaterWorks.Core.Common;

/// <summary>A business rule the caller broke (a duplicate code, a missing parent). Answered as 400 with its message.</summary>
public class RuleException(string message) : Exception(message);

/// <summary>Something the caller named does not exist in this location. Answered as 404.</summary>
public class NotFoundException(string what) : Exception($"{what} was not found.");

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static partial class Text
{
    /// <summary>Trims, and turns blank into null.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>A required text: trimmed, and the rule broken when blank or too long.</summary>
    public static string Required(string? value, string label, int maxLength)
    {
        var text = Clean(value) ?? throw new RuleException($"{label} is required.");
        if (text.Length > maxLength) throw new RuleException($"{label} can be at most {maxLength} characters.");
        return text;
    }

    public static string? Optional(string? value, string label, int maxLength)
    {
        var text = Clean(value);
        if (text is not null && text.Length > maxLength) throw new RuleException($"{label} can be at most {maxLength} characters.");
        return text;
    }

    public const int EmailLength = 200;

    /// <summary>An email address someone can be written to, or null when blank.</summary>
    public static string? Email(string? value)
    {
        var text = Optional(value, "Email", EmailLength);
        return text is null || IsEmail(text) ? text : throw new RuleException("The email is not valid. Enter one address, like name@example.com.");
    }

    public static bool IsEmail(string? value) => value is not null && EmailShape().IsMatch(value);

    // The same shape the consumer form asks for.
    [GeneratedRegex(@"^(?!\.)(?!.*\.\.)[A-Za-z0-9_'+\-.]*[A-Za-z0-9_+\-]@([A-Za-z0-9][A-Za-z0-9\-]*\.)+[A-Za-z]{2,}\z")]
    private static partial Regex EmailShape();

    /// <summary>Codes are compared without case and kept upper case, so "res" and "RES" are one code.</summary>
    public static string Code(string? value, string label, int maxLength = 16) =>
        Required(value, label, maxLength).ToUpperInvariant();
}
