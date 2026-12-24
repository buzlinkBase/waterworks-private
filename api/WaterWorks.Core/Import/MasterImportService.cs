using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Import;

/// <summary>
/// Bulk load of the lists a location sets up. A row already in the location is left unchanged, so a longer
/// version of a file can be loaded again. Each load is one save: all of it or none of it.
/// </summary>
public interface IMasterImportService
{
    Task<byte[]> TemplateAsync(string kind, CancellationToken token);
    Task<MasterImportPreview> PreviewAsync(string kind, MasterImportRequest request, CancellationToken token);
    Task<MasterImportResult> CommitAsync(string kind, MasterImportRequest request, CancellationToken token);
}

public sealed class MasterImportService(IUnitOfWorkService uow) : IMasterImportService
{
    private readonly WaterWorksContext db = uow.Context;

    /// <summary>What each file is called and holds. The web matches columns on the header names.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Headers = new Dictionary<string, IReadOnlyList<string>>
    {
        [ImportKinds.Structure] = ["Barangay", "Zone", "Route"],
        [ImportKinds.Classifications] = ["Name", "Code", "Order"],
        [ImportKinds.MeterBrands] = ["Name", "Code"],
        [ImportKinds.Meters] = ["Meter no.", "Meter brand", "Meter size", "Remarks"],
        [ImportKinds.Surcharges] = ["Name", "Method", "Amount", "Classification", "Least amount", "Most amount", "From", "To"],
        [ImportKinds.Penalties] = ["Name", "Method", "Amount", "Grace days", "Repeat", "Cap percent", "Classification", "From", "To"],
        [ImportKinds.Discounts] = ["Name", "Code", "Method", "Amount", "Most consumption", "Documents", "Months valid", "Legal basis", "Needs ID number", "Combines", "From", "To"],
        [ImportKinds.Rates] = ["Classification", "Meter size", "Up to", "Rate", "Fixed amount"],
    };

    private static readonly Dictionary<string, SurchargeMethod> SurchargeMethods = new(StringComparer.OrdinalIgnoreCase)
        { ["Fixed amount"] = SurchargeMethod.Fixed, ["Percent"] = SurchargeMethod.Percent, ["Per cubic metre"] = SurchargeMethod.PerCubicMeter };
    private static readonly Dictionary<string, PenaltyMethod> PenaltyMethods = new(StringComparer.OrdinalIgnoreCase)
        { ["Percent"] = PenaltyMethod.Percent, ["Fixed amount"] = PenaltyMethod.Flat };
    private static readonly Dictionary<string, PenaltyRecurrence> Repeats = new(StringComparer.OrdinalIgnoreCase)
        { ["Once"] = PenaltyRecurrence.Once, ["Every bill"] = PenaltyRecurrence.EveryBill };
    private static readonly Dictionary<string, DiscountMethod> DiscountMethods = new(StringComparer.OrdinalIgnoreCase)
        { ["Percent"] = DiscountMethod.Percent, ["Fixed amount"] = DiscountMethod.Fixed };
    private static readonly Dictionary<string, bool> YesNo = new(StringComparer.OrdinalIgnoreCase) { ["Yes"] = true, ["No"] = false };

    // ── Template ────────────────────────────────────────────────────────────────────────────────────

    public async Task<byte[]> TemplateAsync(string kind, CancellationToken token)
    {
        if (!Headers.TryGetValue(kind, out var headers)) throw new NotFoundException("This import");
        using var file = new TemplateWorkbook("Import", headers, "Code", "Meter no.", "Meter size");

        if (headers.Contains("Classification"))
            file.Choice("Classification", await db.Classifications.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => c.Name).ToListAsync(token));
        if (headers.Contains("Meter size")) file.Choice("Meter size", await ConsumerImportService.MeterSizesAsync(db, token), strict: false);
        if (headers.Contains("Meter brand"))
            file.Choice("Meter brand", await db.MeterBrands.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync(token));
        if (kind == ImportKinds.Structure)
            file.Choice("Barangay", await db.Barangays.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync(token), strict: false);

        file.Choice("Method", (kind switch
        {
            ImportKinds.Surcharges => SurchargeMethods.Keys.ToList(),
            ImportKinds.Penalties => PenaltyMethods.Keys.ToList(),
            _ => DiscountMethods.Keys.ToList(),
        }));
        file.Choice("Repeat", Repeats.Keys.ToList());
        file.Choice("Needs ID number", YesNo.Keys.ToList());
        file.Choice("Combines", YesNo.Keys.ToList());
        return file.Save();
    }

    // ── Planning ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>What a row does: the records it adds, or none when the location already has it.</summary>
    private delegate IReadOnlyList<object> RowReader(Cells row);

    private sealed record Plan(List<object> Adds, int Valid, int Unchanged, List<ImportRowProblem> Problems);

    /// <summary>A row's cells, read by header. A cell that can't be read breaks the row with a message.</summary>
    private sealed class Cells(MasterImportRow row)
    {
        public string? Text(string header) => Common.Text.Clean(row.Cells.GetValueOrDefault(header));

        public decimal? Number(string header) =>
            Text(header) is not { } text ? null
            : ConsumerImportService.TryDecimal(text, out var value) ? value
            : throw new RuleException($"{header} '{text}' is not a number.");

        public int? Whole(string header) =>
            Number(header) is not { } value ? null
            : value == decimal.Truncate(value) && Math.Abs(value) <= int.MaxValue ? (int)value
            : throw new RuleException($"{header} '{Text(header)}' is not a whole number.");

        public DateOnly? Date(string header) =>
            Text(header) is not { } text ? null
            : ConsumerImportService.TryDate(text, out var date) ? date
            : throw new RuleException($"{header} '{text}' is not a date.");

        public T Choice<T>(string header, Dictionary<string, T> choices, T whenBlank) =>
            Text(header) is not { } text ? whenBlank
            : choices.TryGetValue(text, out var value) ? value
            : throw new RuleException($"{header} '{text}' is not one of: {string.Join(", ", choices.Keys)}.");
    }

    private async Task<Plan> BuildPlanAsync(string kind, MasterImportRequest request, CancellationToken token)
    {
        if (request.Rows.Count == 0) throw new RuleException("The file has no rows.");
        if (request.Rows.Count > ConsumerImportService.MaxRows) throw new RuleException($"The file has {request.Rows.Count} rows; load at most {ConsumerImportService.MaxRows} at a time.");

        var read = kind switch
        {
            ImportKinds.Structure => await StructureAsync(token),
            ImportKinds.Classifications => await ClassificationsAsync(token),
            ImportKinds.MeterBrands => await MeterBrandsAsync(token),
            ImportKinds.Meters => await MetersAsync(token),
            ImportKinds.Surcharges => await SurchargesAsync(token),
            ImportKinds.Penalties => await PenaltiesAsync(token),
            ImportKinds.Discounts => await DiscountsAsync(token),
            _ => throw new NotFoundException("This import"),
        };

        var plan = new Plan([], 0, 0, []);
        foreach (var row in request.Rows)
        {
            try
            {
                var adds = read(new Cells(row));
                plan.Adds.AddRange(adds);
                plan = adds.Count > 0 ? plan with { Valid = plan.Valid + 1 } : plan with { Unchanged = plan.Unchanged + 1 };
            }
            catch (RuleException ex)
            {
                plan.Problems.Add(new ImportRowProblem(row.Row, null, null, [ex.Message], []));
            }
        }
        return plan;
    }

    /// <summary>Names (or numbers) the location has, and those earlier rows of the file already gave.</summary>
    private sealed class Known(IEnumerable<string> existing)
    {
        private readonly HashSet<string> _existing = new(existing, StringComparer.OrdinalIgnoreCase), _file = new(StringComparer.OrdinalIgnoreCase);

        public bool Has(string name) => _existing.Contains(name);

        public void Claim(string name)
        {
            if (!_file.Add(name)) throw new RuleException($"{name} appears twice in the file.");
        }
    }

    /// <summary>The code a row gives, when nobody has it, or one made from the name.</summary>
    private static string CodeFor(Cells row, string name, HashSet<string> taken)
    {
        if (row.Text("Code") is null) return ImportCodes.Unique(name, taken);
        var code = Text.Code(row.Text("Code"), "Code");
        return taken.Add(code) ? code : throw new RuleException($"Code {code} is already used.");
    }

    private static HashSet<string> Set(IEnumerable<string> values) => new(values, StringComparer.OrdinalIgnoreCase);

    private async Task<RowReader> StructureAsync(CancellationToken token)
    {
        // Every place by its parent and its name or code; places the file adds join them, so later rows find them.
        var places = new Dictionary<(Guid Parent, string Key), (Guid Id, bool Active, string Name)>();
        var codes = new Dictionary<Guid, HashSet<string>>();
        void Know(Guid parent, Guid id, string code, string name, bool active)
        {
            places.TryAdd((parent, name.ToLowerInvariant()), (id, active, name));
            places.TryAdd((parent, code.ToLowerInvariant()), (id, active, name));
            Codes(parent).Add(code);
        }
        HashSet<string> Codes(Guid parent) => codes.TryGetValue(parent, out var set) ? set : codes[parent] = Set([]);

        foreach (var b in await db.Barangays.AsNoTracking().ToListAsync(token)) Know(Guid.Empty, b.Id, b.Code, b.Name, b.IsActive);
        foreach (var z in await db.Zones.AsNoTracking().ToListAsync(token)) Know(z.BarangayId, z.Id, z.Code, z.Name, z.IsActive);
        foreach (var r in await db.Routes.AsNoTracking().ToListAsync(token)) Know(r.ZoneId, r.Id, r.Code, r.Name, r.IsActive);

        return row =>
        {
            var barangay = Text.Required(row.Text("Barangay"), "Barangay", 100);
            var zone = Text.Optional(row.Text("Zone"), "Zone", 100);
            var route = Text.Optional(row.Text("Route"), "Route", 100);
            if (route is not null && zone is null) throw new RuleException("Give the zone of this route.");

            var adds = new List<object>();
            // The parent is active whenever something is about to be added under it.
            Guid Place(Guid parent, string name, string what, bool hasChild, Func<Guid, string, object> create)
            {
                if (places.TryGetValue((parent, name.ToLowerInvariant()), out var known))
                    return known.Active || !hasChild ? known.Id : throw new RuleException($"{what} '{known.Name}' is inactive. Make it active first.");
                var id = Guid.CreateVersion7();
                var code = ImportCodes.Unique(name, Codes(parent));
                adds.Add(create(id, code));
                Know(parent, id, code, name, true);
                return id;
            }

            var barangayId = Place(Guid.Empty, barangay, "Barangay", zone is not null, (id, code) => new Barangay { Id = id, Code = code, Name = barangay });
            if (zone is null) return adds;
            var zoneId = Place(barangayId, zone, "Zone", route is not null, (id, code) => new Zone { Id = id, BarangayId = barangayId, Code = code, Name = zone });
            if (route is not null) Place(zoneId, route, "Route", false, (id, code) => new Route { Id = id, ZoneId = zoneId, Code = code, Name = route });
            return adds;
        };
    }

    private async Task<RowReader> ClassificationsAsync(CancellationToken token)
    {
        var rows = await db.Classifications.AsNoTracking().Select(c => new { c.Code, c.Name, c.SortOrder }).ToListAsync(token);
        var (known, codes, order) = (new Known(rows.Select(r => r.Name)), Set(rows.Select(r => r.Code)), rows.Count == 0 ? 0 : rows.Max(r => r.SortOrder));
        return row =>
        {
            var name = Text.Required(row.Text("Name"), "Name", 100);
            var at = row.Whole("Order");
            known.Claim(name);
            if (known.Has(name)) return [];
            return [new Classification { Code = CodeFor(row, name, codes), Name = name, SortOrder = at ?? ++order }];
        };
    }

    private async Task<RowReader> MeterBrandsAsync(CancellationToken token)
    {
        var rows = await db.MeterBrands.AsNoTracking().Select(b => new { b.Code, b.Name }).ToListAsync(token);
        var (known, codes) = (new Known(rows.Select(r => r.Name)), Set(rows.Select(r => r.Code)));
        return row =>
        {
            var name = Text.Required(row.Text("Name"), "Name", 100);
            known.Claim(name);
            if (known.Has(name)) return [];
            return [new MeterBrand { Code = CodeFor(row, name, codes), Name = name }];
        };
    }

    private async Task<RowReader> MetersAsync(CancellationToken token)
    {
        var known = new Known(await db.Meters.AsNoTracking().Select(m => m.MeterNo).ToListAsync(token));
        var brands = new Dictionary<string, MeterBrand>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in await db.MeterBrands.AsNoTracking().ToListAsync(token)) { brands.TryAdd(b.Name, b); brands.TryAdd(b.Code, b); }
        return row =>
        {
            var meterNo = Text.Required(row.Text("Meter no."), "Meter number", 50);
            MeterBrand? brand = null;
            if (row.Text("Meter brand") is { } name && !brands.TryGetValue(name, out brand)) throw new RuleException($"Unknown meter brand '{name}'. Add it under Master data first.");
            if (brand is { IsActive: false }) throw new RuleException($"Meter brand '{brand.Name}' is inactive.");
            var meter = new Meter
            {
                MeterNo = meterNo, BrandId = brand?.Id, Size = Text.Optional(row.Text("Meter size"), "Meter size", 16),
                Remarks = Text.Optional(row.Text("Remarks"), "Remarks", 500), MeterState = MeterStatus.InStock,
            };
            known.Claim(meterNo);
            return known.Has(meterNo) ? [] : [meter];
        };
    }

    /// <summary>The classification a charge is for; blank is every consumer.</summary>
    private async Task<Func<Cells, Guid?>> ClassificationReaderAsync(CancellationToken token)
    {
        var classes = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in await db.Classifications.AsNoTracking().ToListAsync(token)) { classes.TryAdd(c.Name, c.Id); classes.TryAdd(c.Code, c.Id); }
        return row => row.Text("Classification") is not { } name ? null
            : classes.TryGetValue(name, out var id) ? id
            : throw new RuleException($"Unknown classification '{name}'. Add it under Master data first.");
    }

    private static decimal Amount(Cells row) => row.Number("Amount") ?? throw new RuleException("Amount is required.");

    private async Task<RowReader> SurchargesAsync(CancellationToken token)
    {
        var known = new Known(await db.Surcharges.AsNoTracking().Select(s => s.Name).ToListAsync(token));
        var classification = await ClassificationReaderAsync(token);
        return row =>
        {
            var surcharge = new Surcharge { Id = Guid.CreateVersion7() };
            SurchargeService.Apply(surcharge, new SurchargeRequest(row.Text("Name"), Amount(row), classification(row), IsActive: true,
                row.Choice("Method", SurchargeMethods, SurchargeMethod.Fixed), row.Number("Least amount"), row.Number("Most amount"), row.Date("From"), row.Date("To")));
            known.Claim(surcharge.Name);
            return known.Has(surcharge.Name) ? [] : [surcharge];
        };
    }

    private async Task<RowReader> PenaltiesAsync(CancellationToken token)
    {
        var known = new Known(await db.PenaltyRules.AsNoTracking().Select(p => p.Name).ToListAsync(token));
        var classification = await ClassificationReaderAsync(token);
        return row =>
        {
            var rule = new PenaltyRule { Id = Guid.CreateVersion7() };
            PenaltyService.Apply(rule, new PenaltyRequest(row.Text("Name"), IsEnabled: true, row.Choice("Method", PenaltyMethods, PenaltyMethod.Percent), Amount(row),
                row.Whole("Grace days") ?? 0, row.Choice("Repeat", Repeats, PenaltyRecurrence.Once), row.Number("Cap percent"),
                ClassificationId: classification(row), EffectiveFrom: row.Date("From"), EffectiveTo: row.Date("To")));
            known.Claim(rule.Name);
            return known.Has(rule.Name) ? [] : [rule];
        };
    }

    /// <summary>Senior and PWD discounts are never given on top of another, so they don't combine unless the file says so.</summary>
    private static readonly System.Text.RegularExpressions.Regex NeverCombines = new(@"\bsenior|\bPWD\b|disabilit", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private async Task<RowReader> DiscountsAsync(CancellationToken token)
    {
        var rows = await db.DiscountTypes.AsNoTracking().Select(t => new { t.Code, t.Name }).ToListAsync(token);
        var (known, codes) = (new Known(rows.Select(r => r.Name)), Set(rows.Select(r => r.Code)));
        return row =>
        {
            var name = Text.Required(row.Text("Name"), "The name", 100);
            var documents = row.Text("Documents")?.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var type = new DiscountType();
            var request = new DiscountTypeRequest(row.Text("Code") ?? ImportCodes.Slug(name), name, row.Choice("Method", DiscountMethods, DiscountMethod.Percent), Amount(row),
                row.Number("Most consumption"), documents, row.Whole("Months valid") ?? 12, IsActive: true,
                EffectiveFrom: row.Date("From"), EffectiveTo: row.Date("To"), LegalBasis: row.Text("Legal basis"),
                RequiresIdNumber: row.Choice("Needs ID number", YesNo, false),
                CanStack: row.Choice("Combines", YesNo, !NeverCombines.IsMatch($"{row.Text("Code")} {name}")));
            DiscountService.Apply(type, request);
            known.Claim(name);
            if (known.Has(name)) return [];
            type.Code = CodeFor(row, name, codes);
            return [type];
        };
    }

    // ── Preview and commit ──────────────────────────────────────────────────────────────────────────

    public async Task<MasterImportPreview> PreviewAsync(string kind, MasterImportRequest request, CancellationToken token)
    {
        var plan = await BuildPlanAsync(kind, request, token);
        return new MasterImportPreview(request.Rows.Count, plan.Valid, plan.Problems.Count, plan.Unchanged, plan.Problems);
    }

    public async Task<MasterImportResult> CommitAsync(string kind, MasterImportRequest request, CancellationToken token)
    {
        var key = Text.Clean(request.Key) ?? Guid.NewGuid().ToString("N");
        if (key.Length > 100) throw new RuleException("The import key is too long.");

        // The same key again: answer as the first time, load nothing.
        var earlier = await db.ImportBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Key == key && b.Kind == kind, token);
        if (earlier?.ResultJson is { } json) return JsonSerializer.Deserialize<MasterImportResult>(json)! with { Repeated = true };

        var plan = await BuildPlanAsync(kind, request, token);
        if (plan.Problems.Count > 0 && !request.SkipInvalid)
            throw new RuleException($"{plan.Problems.Count} row(s) have problems. Fix them, or choose to skip the problem rows.");
        if (plan.Valid == 0) throw new RuleException("There is no new row to load.");

        var result = new MasterImportResult(Guid.CreateVersion7(), false, request.Rows.Count, plan.Valid, plan.Problems.Count, plan.Unchanged, plan.Problems);
        db.AddRange(plan.Adds);
        db.ImportBatches.Add(new ImportBatch
        {
            Id = result.BatchId, Key = key, Kind = kind, FileName = Text.Clean(request.FileName),
            RowsTotal = result.Total, RowsImported = result.Imported, RowsSkipped = result.Skipped, ResultJson = JsonSerializer.Serialize(result),
        });

        try { await uow.CommitChangesAsync("", token); } // one save: all of it or none of it
        catch (DbUpdateException)
        {
            // The same key saved by a request that got there first.
            db.ChangeTracker.Clear();
            if (await db.ImportBatches.AsNoTracking().AnyAsync(b => b.Key == key, token))
                throw new RuleException("This file is already being loaded. Wait a moment and check the list.");
            throw;
        }
        return result;
    }
}
