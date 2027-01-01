using WaterWorks.Domain.Entities;

namespace WaterWorks.Domain.Setup;

/// <summary>
/// What a new location starts with. All of it is data the location manager edits afterwards, so these
/// are starting points, not rules. Bump <see cref="Version"/> when a release adds defaults.
/// </summary>
public static class SeedDefaults
{
    public const int Version = 4;

    public static readonly IReadOnlyList<(string Code, string Name)> Classifications =
    [
        ("RES", "Residential"),
        ("COM", "Commercial"),
        ("GOV", "Government"),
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
    public const string CatchUp = "billing.catch-up";
    public const string CatchUpPricing = "billing.catch-up-pricing";
    public const string LabelPenalty = "labels.penalty";
    public const string LabelDiscount = "labels.discount";
    public const string LabelSurcharge = "labels.surcharge";
}
