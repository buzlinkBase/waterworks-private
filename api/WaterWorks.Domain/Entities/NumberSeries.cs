using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// The next number of one kind of document (account, official receipt, bill ...). Take numbers only
/// through the number-series service, so a number is never handed out twice.
/// </summary>
[Audited]
public class NumberSeries : BaseEntity
{
    /// <summary>What it numbers, e.g. "account", "official-receipt" (see <c>NumberSeriesCodes</c>).</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string Prefix { get; set; } = string.Empty;
    public int Padding { get; set; } = 6;
    public long NextNumber { get; set; } = 1;

    /// <summary>Guards the counter against two requests taking the same number.</summary>
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
}

public static class NumberSeriesCodes
{
    public const string Account = "account";
    public const string OfficialReceipt = "official-receipt";
    /// <summary>Payments made through payment apps. Apart from the official receipts, so those stay unbroken.</summary>
    public const string ElectronicPayment = "electronic-payment";
    public const string Bill = "bill";
    public const string CreditMemo = "credit-memo";
    public const string DebitMemo = "debit-memo";
    public const string ServiceApplication = "service-application";
    public const string WorkOrder = "work-order";
    public const string Transfer = "transfer";
    public const string ServiceRequest = "service-request";
    public const string JobOrder = "job-order";
    public const string Interruption = "interruption";
}
