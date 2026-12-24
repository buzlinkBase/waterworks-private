using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Charges;

/// <summary>
/// The examples a location starts with, copied into its own preset list. After that they are the location's data
/// like any other preset. Rates, limits and legal references here are examples to be checked against the rule that
/// applies to the location, then edited: nothing in them is enforced until a charge is saved from one.
/// </summary>
public static class ChargePresetCatalog
{
    /// <summary>Bump when a release adds starters, so locations already seeded are topped up once (see <see cref="Starter.Since"/>).</summary>
    public const int Version = 4;

    private const string SeniorAndPwd = "Example: 5% off the water charge for a household using up to 30 m³, never combined with another discount. E-VAT is still charged. Check the current rule and edit.";
    private const string SeniorAndPwdBefore = "Example: 5% off the water charge for a household using up to 30 m³. Check the current rule and edit.";

    public sealed record Starter(int Since, ChargeKind Kind, string Title, string Description, object Values);

    public static IReadOnlyList<Starter> Starters { get; } =
    [
        new(1, ChargeKind.Penalty, "Monthly late fee", "2% of what is unpaid, once per overdue bill, after 5 days' grace.",
            new PenaltyRequest("Late payment fee", true, PenaltyMethod.Percent, 2m, 5, PenaltyRecurrence.Once)),
        new(1, ChargeKind.Penalty, "Interest on unpaid bills", "2% of what is unpaid, charged again with every bill run, capped at 25% of the bill.",
            new PenaltyRequest("Interest", true, PenaltyMethod.Percent, 2m, 0, PenaltyRecurrence.EveryBill, 25m)),
        new(1, ChargeKind.Penalty, "Flat late fee", "A fixed 50.00 once for each overdue bill.",
            new PenaltyRequest("Late payment fee", true, PenaltyMethod.Flat, 50m, 0, PenaltyRecurrence.Once)),

        new(1, ChargeKind.Discount, "Lifeline", "A fixed amount off households that use very little. Not combined with other discounts.",
            new DiscountTypeRequest("LIFELINE", "Lifeline", DiscountMethod.Fixed, 50m, 10m, ["Certificate of indigency"], 12, true, SortOrder: 10, CanStack: false)),
        new(2, ChargeKind.Discount, "Senior citizen (RA 9994)", SeniorAndPwd,
            new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 5m, 30m, ["Senior citizen ID", "Proof the senior lives in the household"], 12, true,
                SortOrder: 1, CanStack: false, LegalBasis: "RA 9994 (Expanded Senior Citizens Act)", RequiresIdNumber: true)),
        new(2, ChargeKind.Discount, "Person with disability (PWD)", SeniorAndPwd,
            new DiscountTypeRequest("PWD", "Person with disability", DiscountMethod.Percent, 5m, 30m, ["PWD ID", "Proof the person lives in the household"], 12, true,
                SortOrder: 2, CanStack: false, LegalBasis: "RA 7277 (Magna Carta for Persons with Disability), as amended", RequiresIdNumber: true)),
        new(2, ChargeKind.Discount, "Solo parent", "Example only: set the discount your LGU or utility grants solo parents.",
            new DiscountTypeRequest("SOLOPARENT", "Solo parent", DiscountMethod.Percent, 5m, 30m, ["Solo Parent ID"], 12, true,
                SortOrder: 3, LegalBasis: "RA 8972, as amended by RA 11861", RequiresIdNumber: true)),
        new(2, ChargeKind.Discount, "Indigent household (4Ps)", "Example: a fixed amount off for households certified indigent or in the 4Ps program.",
            new DiscountTypeRequest("INDIGENT", "Indigent household", DiscountMethod.Fixed, 50m, 15m, ["Certificate of indigency or 4Ps ID"], 12, true,
                SortOrder: 4, LegalBasis: "LGU ordinance (edit)", RequiresIdNumber: false)),

        new(1, ChargeKind.Surcharge, "Garbage fee", "A fixed fee on every bill.",
            new SurchargeRequest("Garbage fee", 25m, null, true)),
        new(1, ChargeKind.Surcharge, "Sewerage", "10% of the water charge, at least 15.00.",
            new SurchargeRequest("Sewerage", 10m, null, true, SurchargeMethod.Percent, MinAmount: 15m)),
        new(3, ChargeKind.Surcharge, "Power cost", "Example: an amount for each cubic metre used.",
            new SurchargeRequest("Power cost", 0.5m, null, true, SurchargeMethod.PerCubicMeter)),
    ];

    /// <summary>Starters a later version replaced with one of another title or took away: removed when the location never edited them.</summary>
    public static IReadOnlyList<Old> Retired { get; } =
    [
        new(ChargeKind.Discount, "Senior citizen", "20% off the water charge up to 30 m³, with an ID and a certificate."),
        // Every location now has its own E-VAT (Surcharge.IsVat): a second one would charge it twice.
        new(ChargeKind.Surcharge, "E-VAT", "Example: 12% of the water charge. Tick it under \"Also waives these charges\" on the discounts that are exempt from VAT.",
            new SurchargeRequest("E-VAT", 12m, null, true, SurchargeMethod.Percent)),
    ];

    /// <summary>Starters whose text or values a later version changed: brought up to date when the location still has them and never edited them.</summary>
    public static IReadOnlyList<Old> Changed { get; } =
    [
        new(ChargeKind.Discount, "Senior citizen (RA 9994)", SeniorAndPwdBefore, StackingBefore("Senior citizen (RA 9994)")),
        new(ChargeKind.Discount, "Person with disability (PWD)", SeniorAndPwdBefore, StackingBefore("Person with disability (PWD)")),
    ];

    /// <summary>A starter as it was first given. <see cref="Values"/> null: the title and description are enough to know it.</summary>
    public sealed record Old(ChargeKind Kind, string Title, string Description, object? Values = null);

    private static DiscountTypeRequest StackingBefore(string title) => ((DiscountTypeRequest)Starters.Single(s => s.Title == title).Values) with { CanStack = true };
}
