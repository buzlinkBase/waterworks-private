namespace WaterWorks.Domain.Setup;

/// <summary>Where "Set up this location" stands. Stored as text so the values read well in the database.</summary>
public enum LocationSetupState
{
    NotStarted = 0,
    Running = 1,
    Completed = 2,
    Failed = 3,
}

/// <summary>The steps of the setup, in order. Each one is safe to run again.</summary>
public static class LocationSetupSteps
{
    public const string Profile = "profile";
    public const string Settings = "settings";
    public const string Classifications = "classifications";
    public const string NumberSeries = "number-series";
    public const string PaymentChannels = "payment-channels";
    public const string Done = "done";

    public static readonly IReadOnlyList<string> All = [Profile, Settings, Classifications, NumberSeries, PaymentChannels];
}
