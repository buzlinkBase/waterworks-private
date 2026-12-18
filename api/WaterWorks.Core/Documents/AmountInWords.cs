namespace WaterWorks.Core.Documents;

/// <summary>An amount as an official receipt writes it: "One thousand two hundred fifty pesos and 50/100 only".</summary>
public static class AmountInWords
{
    private static readonly string[] Ones =
    [
        "", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
        "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    private static readonly (long Value, string Name)[] Scales = [(1_000_000_000, "billion"), (1_000_000, "million"), (1_000, "thousand")];

    public static string Pesos(decimal amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "An amount in words can't be negative.");
        var whole = (long)Math.Truncate(amount);
        var centavos = (int)Math.Round((amount - whole) * 100, MidpointRounding.AwayFromZero);
        if (centavos == 100) { whole++; centavos = 0; }

        var words = whole == 0 ? "zero" : Say(whole);
        var text = $"{words} peso{(whole == 1 ? "" : "s")}";
        if (centavos > 0) text += $" and {centavos:00}/100";
        return char.ToUpperInvariant(text[0]) + text[1..] + " only";
    }

    private static string Say(long number)
    {
        var parts = new List<string>();
        foreach (var (value, name) in Scales)
        {
            if (number < value) continue;
            parts.Add($"{Below1000(number / value)} {name}");
            number %= value;
        }
        if (number > 0) parts.Add(Below1000(number));
        return string.Join(" ", parts);
    }

    private static string Below1000(long number)
    {
        var parts = new List<string>();
        if (number >= 100) { parts.Add($"{Ones[number / 100]} hundred"); number %= 100; }
        if (number >= 20) { parts.Add(Tens[number / 10] + (number % 10 > 0 ? "-" + Ones[number % 10] : "")); }
        else if (number > 0) parts.Add(Ones[number]);
        return string.Join(" ", parts);
    }
}
