using WaterWorks.Domain.Entities;

namespace WaterWorks.Domain.Setup;

/// <summary>
/// What a new location starts with. All of it is data the location manager edits afterwards, so these
/// are starting points, not rules. Bump <see cref="Version"/> when a release adds defaults.
/// </summary>
public static class SeedDefaults
{
    public const int Version = 8;

    public static readonly IReadOnlyList<(string Code, string Name)> Classifications =
    [
        ("RES", "Residential"),
        ("COM", "Commercial"),
        ("IND", "Industrial"),
        ("GOV", "Government"),
    ];

    public const string RateSetName = "Starting water rates";

    /// <summary>
    /// A price list per classification, for the whole usage at the rate of the tier it falls in: a minimum charge up to
    /// 10 m³, then a price per m³. An example to replace with the location's approved tariff. Residential is the tariff of
    /// the earlier system; government pays the same, commercial and industrial twice as much.
    /// </summary>
    public static readonly IReadOnlyList<(string Classification, decimal? UpTo, decimal Rate, decimal FixedAmount)> RateTiers =
    [
        ("RES", 10m, 0m, 100m), ("RES", 20m, 16.67m, 0m), ("RES", 30m, 21.09m, 0m), ("RES", null, 45m, 0m),
        ("COM", 10m, 0m, 200m), ("COM", 20m, 33.34m, 0m), ("COM", 30m, 42.18m, 0m), ("COM", null, 90m, 0m),
        ("IND", 10m, 0m, 200m), ("IND", 20m, 33.34m, 0m), ("IND", 30m, 42.18m, 0m), ("IND", null, 90m, 0m),
        ("GOV", 10m, 0m, 100m), ("GOV", 20m, 16.67m, 0m), ("GOV", 30m, 21.09m, 0m), ("GOV", null, 45m, 0m),
    ];

    /// <summary>What new connections are usually charged for. The location gives each its amount in the fee schedule.</summary>
    public static readonly IReadOnlyList<(string Code, string Name, bool IsDeposit)> FeeTypes =
    [
        ("CONN", "Connection fee", false),
        ("METER", "Water meter", false),
        ("INSTALL", "Installation fee", false),
        ("INSPECT", "Inspection fee", false),
        ("DEPOSIT", "Meter deposit", true),
    ];

    public static readonly IReadOnlyList<(string Code, string Name, string Prefix, int Padding)> NumberSeries =
    [
        (NumberSeriesCodes.Account, "Account number", string.Empty, 6),
        (NumberSeriesCodes.OfficialReceipt, "Official receipt", string.Empty, 8),
        (NumberSeriesCodes.ElectronicPayment, "Payment app payment", "EP-", 6),
        (NumberSeriesCodes.Bill, "Bill number", "B-", 8),
        (NumberSeriesCodes.CreditMemo, "Credit memo", "CM-", 6),
        (NumberSeriesCodes.DebitMemo, "Debit memo", "DM-", 6),
        (NumberSeriesCodes.ServiceApplication, "Service application", "SA-", 6),
        (NumberSeriesCodes.WorkOrder, "Work order", "WO-", 6),
        (NumberSeriesCodes.Transfer, "Connection transfer", "TR-", 6),
        (NumberSeriesCodes.ServiceRequest, "Service request", "SR-", 6),
        (NumberSeriesCodes.JobOrder, "Job order", "JO-", 6),
        (NumberSeriesCodes.Interruption, "Water interruption", "WI-", 6),
    ];

    /// <summary>Hours to start and to finish, for an emergency, high, normal and low priority.</summary>
    private static readonly (int, int)[] Urgent = [(1, 8), (4, 24), (24, 72), (48, 168)], Ordinary = [(2, 24), (8, 48), (24, 120), (72, 240)];

    /// <summary>The problems a water works is usually called about, with the usual targets and checks. All of it is the location's to edit.</summary>
    public static readonly IReadOnlyList<(string Code, string Name, MaintenancePriority Priority, bool IsLeak, (int Response, int Repair)[] Hours, string[] Checklist)> ProblemTypes =
    [
        ("MAINLEAK", "Main line leak", MaintenancePriority.High, true, Urgent, ["Close the nearest valve", "Repair or replace the pipe", "Flush the line", "Check for leaks under pressure", "Backfill and clean the site"]),
        ("SVCLEAK", "Service line leak", MaintenancePriority.Normal, true, Ordinary, ["Close the service valve", "Repair the line", "Check for leaks under pressure", "Backfill and clean the site"]),
        ("NOWATER", "No water", MaintenancePriority.High, false, Urgent, ["Check the valves", "Check the service line and meter", "Confirm the water is back"]),
        ("LOWPRES", "Low pressure", MaintenancePriority.Normal, false, Ordinary, ["Measure the pressure", "Check the valves and strainer", "Measure the pressure again"]),
        ("DIRTY", "Dirty or smelly water", MaintenancePriority.High, false, Urgent, ["Flush the line", "Check the chlorine", "Take a sample if it stays dirty"]),
        ("METER", "Faulty meter", MaintenancePriority.Normal, false, Ordinary, ["Check the meter", "Repair or replace it", "Check for leaks", "Put the seal back"]),
        ("VALVE", "Valve repair", MaintenancePriority.Normal, false, Ordinary, ["Open and close the valve fully", "Repair or replace the parts", "Check for leaks"]),
        ("HYDRANT", "Hydrant repair", MaintenancePriority.High, false, Ordinary, ["Open and flush the hydrant", "Repair or replace the parts", "Check for leaks"]),
        ("PUMP", "Pump or motor", MaintenancePriority.High, false, Urgent, ["Lock out the power", "Check the motor, seals and bearings", "Run it and check the pressure"]),
        ("ILLEGAL", "Illegal connection", MaintenancePriority.Normal, false, Ordinary, ["Confirm the connection", "Disconnect and seal it", "Write down the findings"]),
        ("OTHER", "Other", MaintenancePriority.Normal, false, Ordinary, []),
    ];

    public static readonly IReadOnlyList<(string Code, string Name, bool IsCash, bool IsBiller)> PaymentChannels =
    [
        ("CASH", "Cash", true, false),
        ("CHECK", "Check", false, false),
        ("GCASH", "GCash", false, true),
        ("MAYA", "Maya", false, true),
        ("BAYAD", "Bayad", false, true),
        ("MLHUILLIER", "M Lhuillier", false, true),
    ];

    /// <summary>The VAT every bill carries: a percentage of the water charge after discounts. The location may change the rate or turn it off.</summary>
    public const string VatName = "E-VAT";
    public const decimal VatPercent = 12m;

    /// <summary>The charge for paying late: a percentage of what is unpaid of the overdue bill, once, on the next bill.</summary>
    public const string LateChargeName = "Late payment charge";
    public const decimal LateChargePercent = 5m;

    /// <summary>The discount for paying early: a percentage of the water charge after discounts, taken off the next bill.</summary>
    public const string EarlyDiscountName = "Early payment discount";
    public const decimal EarlyDiscountPercent = 5m;

    /// <summary>How many days before the due date the bill must be paid in full to earn the early payment discount.</summary>
    public const int EarlyDiscountDays = 5;

    /// <summary>Key, value, what it does.</summary>
    public static readonly IReadOnlyList<(string Key, string Value, string Description)> Settings =
    [
        (SettingKeys.PhotosEnabled, "false", "Reading photos on or off. Off until the location turns it on."),
        (SettingKeys.AllocationOrder, "oldest-first", "How a payment is applied to open bills."),
        (SettingKeys.EstimateMaxConsecutive, "3", "Most consecutive estimated bills for one consumer."),
        (SettingKeys.DisconnectionMinAmount, "0", "A consumer is listed for disconnection only when the overdue amount is at least this. 0 = any overdue amount."),
        (SettingKeys.ReconnectionFee, "0", "The fee charged when a disconnected consumer asks to be reconnected. 0 = none."),
        (SettingKeys.OwnerAdminOverride, "false", "Owners and Admins may decide any approval step, including their own requests."),
        (SettingKeys.ApprovalReminderHours, "48", "Hours a request may wait before it is shown as overdue in the approvals inbox."),
        (SettingKeys.BackdatingMaxDays, "0", "How many days back a payment's transaction date may be set. 0 = today only."),
    ];
}

public static class SettingKeys
{
    public const string PhotosEnabled = "photos.enabled";
    public const string AllocationOrder = "payments.allocation-order";
    public const string EstimateMaxConsecutive = "readings.estimate-max-consecutive";
    public const string BackdatingMaxDays = "payments.backdating-max-days";
    public const string DisconnectionMinAmount = "disconnection.min-amount";
    public const string ReconnectionFee = "disconnection.reconnection-fee";
    public const string DisputeHoldPenalty = "disputes.hold-penalty";
    public const string DisputeHoldDisconnection = "disputes.hold-disconnection";
    public const string AgingBuckets = "aging.buckets";
    public const string BillNotice = "bill.notice";
    public const string DisconnectionNoticeDays = "disconnection.notice-days";
    public const string DisconnectionPromiseDays = "disconnection.promise-days";
    public const string DisconnectionNoDays = "disconnection.no-disconnect-days";
    public const string OwnerAdminOverride = "approvals.owner-admin-override";
    public const string ApprovalReminderHours = "approvals.reminder-hours";
    public const string ChargePresetsSeeded = "charges.presets-seeded";
    public const string TransferInspection = "transfers.inspection";
    public const string TransferApproval = "transfers.approval";
    public const string TransferUnpaid = "transfers.unpaid-balance";
    public const string TransferAllowException = "transfers.allow-exception";
    public const string TransferPayFirst = "transfers.pay-charges-first";
    public const string TransferRelocationFee = "transfers.relocation-fee";
    public const string TransferFee = "transfers.transfer-fee";
    public const string TransferAllowDisconnected = "transfers.allow-disconnected";
    public const string TransferChargeUsage = "transfers.charge-usage-at-move";
    public const string TransferDocuments = "transfers.documents";
    public const string TransferDocumentsRequired = "transfers.documents-required";
    public const string MaintenanceApprovalFrom = "maintenance.approval-from";
    public const string MaintenanceEmergencyFirst = "maintenance.emergency-starts-first";
    public const string MaintenanceSeparateVerifier = "maintenance.separate-verifier";
    public const string MaintenanceChecklistRequired = "maintenance.checklist-required";
    public const string MaintenanceHoldPauses = "maintenance.hold-pauses-target";
    public const string MaintenanceSoonHours = "maintenance.soon-hours";
    public const string MaintenanceNearbyMeters = "maintenance.nearby-meters";
    public const string MaintenanceRepeatDays = "maintenance.repeat-days";
    public const string MaintenanceCauses = "maintenance.causes";
    public const string MaintenanceWaterCost = "maintenance.water-cost";
    public const string CatchUp = "billing.catch-up";
    public const string CatchUpPricing = "billing.catch-up-pricing";
    public const string LabelPenalty = "labels.penalty";
    public const string LabelDiscount = "labels.discount";
    public const string LabelSurcharge = "labels.surcharge";
}
