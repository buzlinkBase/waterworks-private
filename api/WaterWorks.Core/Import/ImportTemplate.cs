using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Import;

/// <summary>
/// The files of the consumer imports, with the location's own setup as dropdowns: zones follow the chosen
/// barangay and routes the chosen zone. The files for meters and balances come filled with the accounts that
/// still lack one.
/// </summary>
public sealed partial class ConsumerImportService
{
    private static readonly string[] MeterHeaders = ["Meter no.", "Meter brand", "Meter size", "Last reading", "Last reading date"];

    /// <summary>The headers of each file. The web matches columns on these names.</summary>
    public static IReadOnlyList<string> TemplateHeaders(ConsumerImportMode mode) => mode switch
    {
        ConsumerImportMode.Meters => ["Account no.", "Name", .. MeterHeaders],
        ConsumerImportMode.Balances => ["Account no.", "Name", "Opening balance", "Balance date"],
        _ =>
        [
            "Account no.", "Name", "Address", "Contact no.", "Email", "Care of", "Classification", "Barangay", "Zone", "Route",
            "Reading order", "Status", "Latitude", "Longitude", "Notes", "Penalty exempt", "VAT exempt", "Flat rate",
        ],
    };

    public async Task<byte[]> TemplateAsync(ConsumerImportMode mode, CancellationToken token)
    {
        using var file = new TemplateWorkbook("Consumers", TemplateHeaders(mode), "Account no.", "Contact no.", "Meter no.", "Meter size");
        if (mode == ConsumerImportMode.Details) await OfferSetupAsync(file, token);
        else
        {
            if (mode == ConsumerImportMode.Meters)
            {
                var brands = await db.MeterBrands.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync(token);
                file.Choice("Meter brand", brands, strict: false);
                file.Choice("Meter size", await MeterSizesAsync(db, token), strict: false);
            }
            var row = 2;
            foreach (var (account, name) in await LackingAsync(mode, token))
            {
                file.Set(row, "Account no.", account);
                file.Set(row++, "Name", name);
            }
        }
        return file.Save();
    }

    /// <summary>The accounts still without a meter, or without an opening balance.</summary>
    private async Task<List<(string AccountNo, string Name)>> LackingAsync(ConsumerImportMode mode, CancellationToken token)
    {
        var consumers = db.Consumers.AsNoTracking().Where(c => c.ConsumerState != ConsumerStatus.Applicant);
        consumers = mode == ConsumerImportMode.Meters
            ? consumers.Where(c => c.ConsumerState != ConsumerStatus.Closed && c.FlatRateAmount == null && !db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null))
            : consumers.Where(c => !db.LedgerEntries.Any(e => e.ConsumerId == c.Id && e.Kind == LedgerEntryKind.Opening));
        return (await consumers.OrderBy(c => c.AccountNo).Take(MaxRows).Select(c => new { c.AccountNo, c.Name }).ToListAsync(token))
            .Select(c => (c.AccountNo, c.Name)).ToList();
    }

    /// <summary>There is no list of sizes to keep: the ones already on meters and rates are offered.</summary>
    internal static async Task<List<string>> MeterSizesAsync(Infrastructure.WaterWorksContext db, CancellationToken token) =>
        (await db.Meters.AsNoTracking().Select(x => x.Size).Distinct().ToListAsync(token))
            .Concat(await db.RateTiers.AsNoTracking().Select(x => x.MeterSize).Distinct().ToListAsync(token))
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();

    private async Task OfferSetupAsync(TemplateWorkbook file, CancellationToken token)
    {
        file.Choice("Classification", await db.Classifications.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync(token));
        file.Choice("Status", States.Select(s => s.ToString()).ToList());
        file.Choice("Penalty exempt", ["Yes", "No"]);
        file.Choice("VAT exempt", ["Yes", "No"]);

        var barangays = await db.Barangays.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync(token);
        var zones = await db.Zones.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new { x.Id, x.BarangayId, x.Name }).ToListAsync(token);
        var routes = await db.Routes.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new { x.ZoneId, x.Name }).ToListAsync(token);
        var places = barangays.SelectMany(b => zones.Where(z => z.BarangayId == b.Id).Select(z => (Barangay: b.Name, Zone: z))).ToList();

        file.Choice("Barangay", barangays.Select(b => b.Name).ToList(), strict: false);
        file.Dependent("Zone", ["Barangay"], places.Select(p => (p.Barangay, p.Zone.Name)).ToList());
        file.Dependent("Route", ["Barangay", "Zone"],
            places.SelectMany(p => routes.Where(r => r.ZoneId == p.Zone.Id).Select(r => ($"{p.Barangay}|{p.Zone.Name}", r.Name))).ToList());
    }
}
