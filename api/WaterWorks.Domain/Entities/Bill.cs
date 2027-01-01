using BuzlinkRepository;
using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>Draft bills can still change (regenerate); a posted bill is final; released bills have been handed out.</summary>
public enum BillStatus
{
    Draft = 0,
    Posted = 1,
    Released = 2,
}

public enum BillLineKind
{
    /// <summary>The water charge of the consumption, one line per step of the tariff.</summary>
    Water = 0,

    /// <summary>What the consumer already owed (or was owed) when the bill was made. Not a charge of this bill.</summary>
    PreviousBalance = 1,

    /// <summary>A discount off the water charge. The amount is negative.</summary>
    Discount = 2,

    /// <summary>A late-payment penalty on an overdue earlier bill. It is a charge of this bill.</summary>
    Penalty = 3,

    /// <summary>A fixed add-on charge (garbage, sewer, maintenance). It is a charge of this bill.</summary>
    Surcharge = 4,

    /// <summary>A charge set for one consumer (an installment, a promissory note). It is a charge of this bill.</summary>
    ConsumerCharge = 5,

    /// <summary>An incentive for an earlier bill that was paid early. The amount is negative.</summary>
    EarlyPayment = 6,
}

/// <summary>How wide a bill run reaches.</summary>
public enum BillRunScope
{
    Location = 0,
    Barangay = 1,
    Zone = 2,
    Route = 3,
}

public enum BillExceptionKind
{
    NoReading = 0,
    ReadingNotApproved = 1,
    NotRead = 2,
    ReadingRejected = 3,
    NoMeter = 4,
    NoSchedule = 5,
    NoRate = 6,
}

/// <summary>
/// A bill run: one billing period for one scope (the whole location, a barangay, a zone or a route).
/// The run keeps no status of its own: it is what its bills are (draft, posted, released). Generating
/// again replaces the drafts and adds bills for consumers who became billable; posted bills stay. Removing
/// a run is a real delete, so the same place and period can be billed anew.
/// </summary>
[Audited]
public class BillRun : BaseEntity, IDisableSoftDelete
{
    public Guid BillingPeriodId { get; set; }
    public virtual BillingPeriod BillingPeriod { get; set; } = null!;
    public BillRunScope Scope { get; set; }
    public Guid? ScopeId { get; set; }

    public DateTime GeneratedAt { get; set; }
    public Guid? GeneratedBy { get; set; }
}

/// <summary>
/// One consumer's bill for a period. The consumer's name, address, meter and the rate used are copied
/// onto it, so a bill reads the same years later whatever has changed since. Drafts are replaced when a
/// run is generated again (a real delete); a posted bill goes only when its whole run is
/// removed, which cancels it in the ledger first.
/// </summary>
[Audited]
public class Bill : BaseEntity, IDisableSoftDelete
{
    public Guid BillRunId { get; set; }
    public virtual BillRun BillRun { get; set; } = null!;
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public Guid BillingPeriodId { get; set; }
    public virtual BillingPeriod BillingPeriod { get; set; } = null!;
    /// <summary>The reading the bill is made from. Null for a flat-rate bill, which has no reading.</summary>
    public Guid? ReadingId { get; set; }

    /// <summary>Taken from the bill series when the bill is posted.</summary>
    public string? BillNumber { get; set; }

    public BillStatus BillState { get; set; } = BillStatus.Draft;

    // What the bill says about the consumer, as it was.
    public string AccountNo { get; set; } = string.Empty;
    public string ConsumerName { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string Classification { get; set; } = string.Empty;
    public string RouteName { get; set; } = string.Empty;
    public string ZoneName { get; set; } = string.Empty;
    public string BarangayName { get; set; } = string.Empty;
    public string? MeterNo { get; set; }

    public decimal PreviousReading { get; set; }
    public decimal CurrentReading { get; set; }
    public decimal Consumption { get; set; }
    public DateOnly? ReadOn { get; set; }

    /// <summary>Null for a flat-rate bill.</summary>
    public Guid? RateSetId { get; set; }
    public string RateSetName { get; set; } = string.Empty;

    public DateOnly BillDate { get; set; }
    public DateOnly DueDate { get; set; }
    public DateOnly PenaltyDate { get; set; }
    public DateOnly DisconnectionDate { get; set; }

    /// <summary>The charges of this bill (the water charge), which is what the ledger is debited.</summary>
    public decimal CurrentCharges { get; set; }

    /// <summary>The ledger balance before this bill (negative: the consumer was in credit). Fixed at posting.</summary>
    public decimal PreviousBalance { get; set; }

    public decimal TotalDue { get; set; }

    /// <summary>Things worth a look that did not stop the bill: no use, high use, a credit balance.</summary>
    public string? Warnings { get; set; }

    public DateTime? PostedAt { get; set; }
    public Guid? PostedBy { get; set; }
    public DateTime? ReleasedAt { get; set; }

    public virtual ICollection<BillLine> Lines { get; set; } = [];

    /// <summary>Earlier months this bill also charges, because they were never billed. Empty for the usual bill.</summary>
    public virtual ICollection<BillCoveredMonth> CoveredMonths { get; set; } = [];
}

/// <summary>An earlier month a bill caught up on. While that bill is posted, the month is not billed again.</summary>
public class BillCoveredMonth : BaseEntity, IDisableSoftDelete
{
    public Guid BillId { get; set; }
    public virtual Bill Bill { get; set; } = null!;
    public Guid ConsumerId { get; set; }
    public Guid BillingPeriodId { get; set; }
    public virtual BillingPeriod BillingPeriod { get; set; } = null!;

    /// <summary>That month's own reading. Null when the meter was not read: its water is then a share of the later reading.</summary>
    public Guid? ReadingId { get; set; }
    public decimal Usage { get; set; }
}

/// <summary>One line of a bill: what was charged, for how much, at what rate. Together they explain the total.</summary>
public class BillLine : BaseEntity, IDisableSoftDelete
{
    public Guid BillId { get; set; }
    public virtual Bill Bill { get; set; } = null!;
    public int SortOrder { get; set; }
    public BillLineKind Kind { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }

    /// <summary>For a penalty or an early payment incentive: the ledger entry (the earlier bill) it is for.</summary>
    public Guid? SourceLedgerEntryId { get; set; }

    /// <summary>For a penalty: the penalty type that charged it. Once-only and the cap are counted per type.</summary>
    public Guid? PenaltyRuleId { get; set; }

    /// <summary>For a consumer charge: the charge that made the line. Counting the lines of posted bills tells how many installments were billed.</summary>
    public Guid? ConsumerChargeId { get; set; }
}

/// <summary>A consumer a run could not bill, and why: the exceptions of the proof list.</summary>
public class BillException : BaseEntity, IDisableSoftDelete
{
    public Guid BillRunId { get; set; }
    public virtual BillRun BillRun { get; set; } = null!;
    public Guid ConsumerId { get; set; }
    public string AccountNo { get; set; } = string.Empty;
    public string ConsumerName { get; set; } = string.Empty;
    public string RouteName { get; set; } = string.Empty;
    public BillExceptionKind Kind { get; set; }
    public string Message { get; set; } = string.Empty;
}
