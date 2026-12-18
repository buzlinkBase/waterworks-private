namespace WaterWorks.Core.Common;

/// <summary>A business rule the caller broke (a duplicate code, a missing parent). Answered as 400 with its message.</summary>
public class RuleException(string message) : Exception(message);

/// <summary>Something the caller named does not exist in this location. Answered as 404.</summary>
public class NotFoundException(string what) : Exception($"{what} was not found.");

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class Text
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

    /// <summary>Codes are compared without case and kept upper case, so "res" and "RES" are one code.</summary>
    public static string Code(string? value, string label, int maxLength = 16) =>
        Required(value, label, maxLength).ToUpperInvariant();
}
