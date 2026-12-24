using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>How money arrives: cash, check, and later gateway channels. Data, so a location can add its own.</summary>
[Audited]
public class PaymentChannel : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Counted in the cash session's expected amount.</summary>
    public bool IsCash { get; set; }

    /// <summary>
    /// A payment app or center where consumers pay the location as a biller (GCash, Bayad). Its payments are loaded
    /// from a file, never received at the counter.
    /// </summary>
    public bool IsBiller { get; set; }

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
