using Onepunch.AuditEngine;
using WaterWorks.Domain.Setup;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// One row per location (tenant): whether Water Works has been set up for it, and the Water Works
/// side of its identity. The company's name, address, time zone and currency stay in Admin's company
/// details and are never copied here.
/// </summary>
[Audited]
public class LocationProfile : BaseEntity
{
    public LocationSetupState SetupState { get; set; } = LocationSetupState.NotStarted;

    /// <summary>The step the setup is on, or reached before it stopped (see <see cref="LocationSetupSteps"/>).</summary>
    public string? SetupStep { get; set; }

    public string? SetupError { get; set; }
    public DateTime? SetupStartedAt { get; set; }
    public DateTime? SetupCompletedAt { get; set; }

    /// <summary>When the location declared its records moved in (null while the migration is going on), and who did.</summary>
    public DateTime? MigrationCompletedAt { get; set; }
    public string? MigrationCompletedBy { get; set; }

    /// <summary>The seed version applied, so a later release can add defaults to existing locations.</summary>
    public int SeedVersion { get; set; }

    /// <summary>When its consumers were first shared with the Admin app.</summary>
    public DateTime? SharedLinkedAt { get; set; }

    /// <summary>When its materials, and their units and categories, were first shared with the Admin app.</summary>
    public DateTime? ItemsLinkedAt { get; set; }

    /// <summary>When its assets were first shared with the Admin app.</summary>
    public DateTime? AssetsLinkedAt { get; set; }

    /// <summary>Bill header, footer and signatories live here later (M1.13); they are not in Admin.</summary>
    public string? BillHeader { get; set; }
    public string? BillFooter { get; set; }
}
