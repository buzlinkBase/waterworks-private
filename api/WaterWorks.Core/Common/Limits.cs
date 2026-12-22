namespace WaterWorks.Core.Common;

/// <summary>Checks shared by the setup of charges, penalties and discounts.</summary>
public static class Limits
{
    /// <summary>A floor and ceiling and a date window must make sense together.</summary>
    public static void Check(decimal? min, decimal? max, DateOnly? from, DateOnly? to)
    {
        if (min is < 0) throw new RuleException("The least amount can't be negative.");
        if (max is <= 0) throw new RuleException("The most amount must be more than 0, or left empty for no ceiling.");
        if (min is { } lo && max is { } hi && lo > hi) throw new RuleException("The least amount can't be more than the most.");
        if (from is { } f && to is { } t && f > t) throw new RuleException("The end date can't be before the start date.");
    }

    /// <summary>"Name (copy)", "Name (copy 2)", … the first one not taken.</summary>
    public static string CopyName(string name, ISet<string> taken)
    {
        var copy = $"{name} (copy)";
        for (var i = 2; taken.Contains(copy); i++) copy = $"{name} (copy {i})";
        return copy.Length <= 100 ? copy : copy[^100..];
    }
}
