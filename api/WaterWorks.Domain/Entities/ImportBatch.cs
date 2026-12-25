using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// One run of the import. The caller's <see cref="Key"/> makes it idempotent: sending the same file
/// again (a retry, a second click) returns the earlier result and loads nothing twice.
/// </summary>
[Audited]
public class ImportBatch : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? FileName { get; set; }
    public int RowsTotal { get; set; }
    public int RowsImported { get; set; }
    public int RowsSkipped { get; set; }

    /// <summary>The result the caller was given, as JSON, so a repeat answers the same.</summary>
    public string? ResultJson { get; set; }
}

public static class ImportKinds
{
    public const string Consumers = "consumers";
    public const string ConsumerMeters = "consumer-meters";
    public const string ConsumerBalances = "consumer-balances";
    public const string Structure = "structure";
    public const string Classifications = "classifications";
    public const string MeterBrands = "meter-brands";
    public const string Meters = "meters";
    public const string Surcharges = "surcharges";
    public const string Penalties = "penalties";
    public const string Discounts = "discounts";
    /// <summary>Consumers who were already given a discount before Water Works.</summary>
    public const string ConsumerDiscounts = "consumer-discounts";
    /// <summary>Installments and promissory notes consumers were still paying.</summary>
    public const string ConsumerInstallments = "consumer-installments";
    /// <summary>Deposits the location already held from its consumers.</summary>
    public const string ConsumerDeposits = "consumer-deposits";
    /// <summary>Payments made through payment apps.</summary>
    public const string BillerPayments = "biller-payments";
    /// <summary>A template only: the file fills in the new rate set form, which saves it.</summary>
    public const string Rates = "rates";
}
