using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.ConsumerCharges;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Surcharges;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Import;

/// <summary>
/// Bulk load of the lists a location sets up, and of the discounts and installments its consumers already have. A row already in the location is left unchanged, so a longer
/// version of a file can be loaded again. Each load is one save: all of it or none of it.
/// </summary>
public interface IMasterImportService
{
    Task<byte[]> TemplateAsync(string kind, CancellationToken token);
    Task<MasterImportPreview> PreviewAsync(string kind, MasterImportRequest request, CancellationToken token);
    Task<MasterImportResult> CommitAsync(string kind, MasterImportRequest request, CancellationToken token);
}

public sealed class MasterImportService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IMasterImportService
{
    private readonly WaterWorksContext db = uow.Context;

    /// <summary>What each file is called and holds. The web matches columns on the header names.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Headers = new Dictionary<string, IReadOnlyList<string>>
    {
        [ImportKinds.Structure] = ["Barangay", "Zone", "Route"],
        [ImportKinds.Classifications] = ["Name", "Code", "Order"],
        [ImportKinds.MeterBrands] = ["Name", "Code"],
        [ImportKinds.Meters] = ["Meter no.", "Meter brand", "Meter size", "Remarks"],
        [ImportKinds.Surcharges] = ["Name", "Method", "Amount", "Classification", "Least amount", "Most amount", "From", "To", "Taken from"],
        [ImportKinds.Penalties] = ["Name", "Method", "Amount", "Grace days", "Repeat", "Cap percent", "Classification", "From", "To", "Least amount", "Most amount", "Bill text"],
        [ImportKinds.Discounts] = ["Name", "Code", "Method", "Amount", "Most consumption", "Documents", "Months valid", "Legal basis", "Needs ID number", "Combines", "From", "To", "Limit means", "Taken from", "Most per bill", "Waived charges", "Bill text", "No E-VAT"],
        [ImportKinds.ConsumerDiscounts] = ["Account no.", "Name", "Discount", "ID number", "Beneficiary", "Documents", "Valid from", "Valid until", "Notes"],
        [ImportKinds.ConsumerInstallments] = ["Account no.", "Name", "What it is for", "Amount per bill", "Bills left", "Start date", "Notes"],
        [ImportKinds.ConsumerDeposits] = ["Account no.", "Name", "What it is for", "Amount", "Date received", "Receipt no.", "Notes"],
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
    private static readonly Dictionary<string, ChargeBase> SurchargeBases = new(StringComparer.OrdinalIgnoreCase)
        { ["Water charge"] = ChargeBase.Water, ["Water after discounts"] = ChargeBase.NetWater };
    private static readonly Dictionary<string, DiscountBase> DiscountBases = new(StringComparer.OrdinalIgnoreCase)
        { ["Water charge"] = DiscountBase.WaterCharge, ["Water and surcharges"] = DiscountBase.WaterAndSurcharges };
    private static readonly Dictionary<string, DiscountConsumptionRule> ConsumptionRules = new(StringComparer.OrdinalIgnoreCase)
        { ["No discount on a bigger bill"] = DiscountConsumptionRule.OnlyIfBillAtMost, ["Discount only the first m³"] = DiscountConsumptionRule.FirstCubicMetersOnly };
    private static readonly Dictionary<string, bool> YesNo = new(StringComparer.OrdinalIgnoreCase) { ["Yes"] = true, ["No"] = false };

    // ── Template ────────────────────────────────────────────────────────────────────────────────────

    public async Task<byte[]> TemplateAsync(string kind, CancellationToken token)
    {
        if (!Headers.TryGetValue(kind, out var headers)) throw new NotFoundException("This import");
        using var file = new TemplateWorkbook("Import", headers, "Code", "Meter no.", "Meter size", "Account no.", "ID number", "Receipt no.");

        if (headers.Contains("Classification"))
            file.Choice("Classification", await db.Classifications.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => c.Name).ToListAsync(token));
        if (headers.Contains("Meter size")) file.Choice("Meter size", await ConsumerImportService.MeterSizesAsync(db, token), strict: false);
        if (headers.Contains("Meter brand"))
            file.Choice("Meter brand", await db.MeterBrands.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync(token));
        if (headers.Contains("Discount"))
            file.Choice("Discount", await db.DiscountTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).Select(t => t.Name).ToListAsync(token));
        if (kind == ImportKinds.Structure)
            file.Choice("Barangay", await db.Barangays.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync(token), strict: false);

        if (kind == ImportKinds.ConsumerDeposits)
            file.Choice("What it is for", await db.FeeTypes.AsNoTracking().Where(t => t.IsActive && t.IsDeposit).OrderBy(t => t.Name).Select(t => t.Name).ToListAsync(token), strict: false);

        file.Choice("Method", (kind switch
        {
            ImportKinds.Surcharges => SurchargeMethods.Keys.ToList(),
            ImportKinds.Penalties => PenaltyMethods.Keys.ToList(),
            _ => DiscountMethods.Keys.ToList(),
        }));
        file.Choice("Taken from", kind == ImportKinds.Surcharges ? SurchargeBases.Keys.ToList() : DiscountBases.Keys.ToList());
        file.Choice("Limit means", ConsumptionRules.Keys.ToList());
        file.Choice("Repeat", Repeats.Keys.ToList());
        file.Choice("Needs ID number", YesNo.Keys.ToList());
        file.Choice("No E-VAT", YesNo.Keys.ToList());
        file.Choice("Combines", YesNo.Keys.ToList());
        return file.Save();
    }

    // ── Planning ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>What a row does: the records it adds, or none when the location already has it.</summary>
    private delegate IReadOnlyList<object> RowReader(Cells row);

    /// <param name="Problems">The rows that can't be loaded, and those that can but are worth a look.</param>
    private sealed record Plan(List<object> Adds, int Valid, int Unchanged, List<ImportRowProblem> Problems)
    {
        public int Invalid => Problems.Count(p => p.Errors.Count > 0);
    }

    /// <summary>A row's cells, read by header. A cell that can't be read breaks the row with a message.</summary>
    private sealed class Cells(MasterImportRow row)
    {
        /// <summary>What to look at in a row that still loads.</summary>
        public List<string> Warnings { get; } = [];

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

        /// <summary>Several values in one cell, separated by commas.</summary>
        public string[]? List(string header) =>
            Text(header)?.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
            ImportKinds.ConsumerDiscounts => await ConsumerDiscountsAsync(token),
            ImportKinds.ConsumerInstallments => await ConsumerInstallmentsAsync(token),
            ImportKinds.ConsumerDeposits => await ConsumerDepositsAsync(token),
            _ => throw new NotFoundException("This import"),
        };

        var plan = new Plan([], 0, 0, []);
        foreach (var row in request.Rows)
        {
            try
            {
                var cells = new Cells(row);
                var adds = read(cells);
                if (adds.Count > 0 && cells.Warnings.Count > 0) plan.Problems.Add(new ImportRowProblem(row.Row, null, null, [], cells.Warnings));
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
        // The highest order number in use under each barangay (zones) and each zone (routes): new ones go after it.
        var last = new Dictionary<Guid, int>();
        void Numbered(Guid parent, int at) => last[parent] = Math.Max(at, last.GetValueOrDefault(parent));
        int NextOrder(Guid parent) => last[parent] = WalkingOrder.Next(last.GetValueOrDefault(parent));
        foreach (var z in await db.Zones.AsNoTracking().ToListAsync(token)) { Know(z.BarangayId, z.Id, z.Code, z.Name, z.IsActive); Numbered(z.BarangayId, z.SortOrder); }
        foreach (var r in await db.Routes.AsNoTracking().ToListAsync(token)) { Know(r.ZoneId, r.Id, r.Code, r.Name, r.IsActive); Numbered(r.ZoneId, r.SortOrder); }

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
            var zoneId = Place(barangayId, zone, "Zone", route is not null, (id, code) => new Zone { Id = id, BarangayId = barangayId, Code = code, Name = zone, SortOrder = NextOrder(barangayId) });
            if (route is not null) Place(zoneId, route, "Route", false, (id, code) => new Route { Id = id, ZoneId = zoneId, Code = code, Name = route, SortOrder = NextOrder(zoneId) });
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

    /// <summary>Every location has its own E-VAT, so one under another name would be charged a second time.</summary>
    private static readonly System.Text.RegularExpressions.Regex VatName = new(@"^\W*(e\W*)?vat\b|value.?added tax", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private async Task<RowReader> SurchargesAsync(CancellationToken token)
    {
        var rows = await db.Surcharges.AsNoTracking().Select(s => new { s.Name, s.IsVat }).ToListAsync(token);
        var (known, vat) = (new Known(rows.Select(r => r.Name)), rows.FirstOrDefault(r => r.IsVat)?.Name);
        var classification = await ClassificationReaderAsync(token);
        return row =>
        {
            var surcharge = new Surcharge { Id = Guid.CreateVersion7() };
            SurchargeService.Apply(surcharge, new SurchargeRequest(row.Text("Name"), Amount(row), classification(row), IsActive: true,
                row.Choice("Method", SurchargeMethods, SurchargeMethod.Fixed), row.Number("Least amount"), row.Number("Most amount"), row.Date("From"), row.Date("To"),
                Base: row.Choice("Taken from", SurchargeBases, ChargeBase.Water)));
            known.Claim(surcharge.Name);
            if (known.Has(surcharge.Name)) return [];
            if (vat is not null && VatName.IsMatch(surcharge.Name)) throw new RuleException($"{vat} is already charged. Change its rate on the E-VAT tab of Charges; a second one would charge it twice.");
            return [surcharge];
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
                row.Number("Least amount"), row.Number("Most amount"), LabelTemplate: row.Text("Bill text"), ClassificationId: classification(row), EffectiveFrom: row.Date("From"), EffectiveTo: row.Date("To")));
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
        var surcharges = (await db.Surcharges.AsNoTracking().Select(s => new { s.Id, s.Name, s.IsVat }).ToListAsync(token))
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return row =>
        {
            var name = Text.Required(row.Text("Name"), "The name", 100);
            var documents = row.List("Documents");
            var waived = (row.List("Waived charges") ?? []).Select(w => !surcharges.TryGetValue(w, out var s) ? throw new RuleException($"Unknown surcharge '{w}' under Waived charges. Add it under Charges first.")
                : s.IsVat ? throw new RuleException($"A discount can't waive {s.Name}. Write Yes under No E-VAT instead.") : s.Id).Distinct().ToList();
            var type = new DiscountType { Id = Guid.CreateVersion7() };
            var request = new DiscountTypeRequest(row.Text("Code") ?? ImportCodes.Slug(name), name, row.Choice("Method", DiscountMethods, DiscountMethod.Percent), Amount(row),
                row.Number("Most consumption"), documents, row.Whole("Months valid") ?? 12, IsActive: true,
                EffectiveFrom: row.Date("From"), EffectiveTo: row.Date("To"), LegalBasis: row.Text("Legal basis"),
                RequiresIdNumber: row.Choice("Needs ID number", YesNo, false),
                CanStack: row.Choice("Combines", YesNo, !NeverCombines.IsMatch($"{row.Text("Code")} {name}")),
                AppliesTo: row.Choice("Taken from", DiscountBases, DiscountBase.WaterCharge), MaxAmountPerBill: row.Number("Most per bill"), LabelTemplate: row.Text("Bill text"),
                ConsumptionRule: row.Choice("Limit means", ConsumptionRules, DiscountConsumptionRule.OnlyIfBillAtMost), ExemptsVat: row.Choice("No E-VAT", YesNo, false));
            DiscountService.Apply(type, request);
            known.Claim(name);
            if (known.Has(name)) return [];
            type.Code = CodeFor(row, name, codes);
            return [type, .. waived.Select(id => new DiscountWaiver { DiscountTypeId = type.Id, SurchargeId = id })];
        };
    }

    // ── What consumers already have ─────────────────────────────────────────────────────────────────

    private sealed record Account(Guid Id, string AccountNo, string Name);

    /// <summary>The open account a row is for, found by its number. A name that shares no word with the account's is pointed out.</summary>
    private async Task<Func<Cells, Account>> AccountReaderAsync(CancellationToken token)
    {
        var accounts = (await db.Consumers.AsNoTracking().Select(c => new { c.Id, c.AccountNo, c.Name, c.ConsumerState }).ToListAsync(token))
            .ToDictionary(c => c.AccountNo, StringComparer.OrdinalIgnoreCase);
        return row =>
        {
            var number = Text.Required(row.Text("Account no."), "Account no.", 32);
            if (!accounts.TryGetValue(number, out var account)) throw new RuleException($"There is no account {number}. Load the consumer first.");
            if (account.ConsumerState == ConsumerStatus.Closed) throw new RuleException("This account is closed.");
            if (row.Text("Name") is { } name && !Words(name).Overlaps(Words(account.Name))) row.Warnings.Add($"Account {account.AccountNo} belongs to {account.Name}, not {name}.");
            return new Account(account.Id, account.AccountNo, account.Name);
        };
    }

    private static HashSet<string> Words(string name) => Set(System.Text.RegularExpressions.Regex.Split(name, @"[^\p{L}\p{N}]+").Where(w => w.Length > 1));

    /// <summary>Discounts given before Water Works come in approved: they were decided there, so they start no approval here.</summary>
    private async Task<RowReader> ConsumerDiscountsAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var (now, by) = (clock.GetUtcNow().UtcDateTime, user.Name ?? "Unknown");
        var account = await AccountReaderAsync(token);
        var types = new Dictionary<string, DiscountType>(StringComparer.OrdinalIgnoreCase);
        var all = await db.DiscountTypes.AsNoTracking().ToListAsync(token);
        foreach (var t in all) types.TryAdd(t.Name, t);
        foreach (var t in all) types.TryAdd(t.Code, t);

        // Only a live enrollment counts: an expired, rejected or revoked one never stops a new one.
        var live = await db.DiscountEnrollments.AsNoTracking()
            .Where(e => e.EnrollmentState == EnrollmentStatus.Pending || (e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo >= today))
            .Select(e => new { e.ConsumerId, e.DiscountTypeId, e.EnrollmentState, e.IdNumber, e.Consumer.AccountNo, e.Consumer.Name }).ToListAsync(token);
        var given = live.GroupBy(e => (e.ConsumerId, e.DiscountTypeId)).ToDictionary(g => g.Key, g => g.First().EnrollmentState);
        var ids = new Dictionary<(Guid Type, string Id), string>();
        foreach (var e in live.Where(e => e.IdNumber is not null)) ids.TryAdd((e.DiscountTypeId, e.IdNumber!.ToUpperInvariant()), $"{e.Name} ({e.AccountNo})");
        var inFile = new HashSet<(Guid, Guid)>();

        return row =>
        {
            var consumer = account(row);
            var name = Text.Required(row.Text("Discount"), "Discount", 100);
            if (!types.TryGetValue(name, out var type)) throw new RuleException($"Unknown discount '{name}'. Add it under Charges first.");
            if (inFile.Contains((consumer.Id, type.Id))) throw new RuleException($"{type.Name} for account {consumer.AccountNo} appears twice in the file.");
            if (given.TryGetValue((consumer.Id, type.Id), out var state))
                return state == EnrollmentStatus.Approved ? [] : throw new RuleException($"{consumer.Name} is already waiting for approval of {type.Name}. Decide it on the Discounts page.");
            if (!type.IsActive) throw new RuleException($"{type.Name} is not given any more.");

            var idNumber = Text.Optional(row.Text("ID number"), "The ID number", 50);
            if (type.RequiresIdNumber && idNumber is null) throw new RuleException($"{type.Name} needs the ID number of the person it is for.");
            if (idNumber is not null && ids.TryGetValue((type.Id, idNumber.ToUpperInvariant()), out var holder)) throw new RuleException($"ID {idNumber} is already used for this discount on {holder}.");

            var documents = string.Equals(row.Text("Documents"), "All", StringComparison.OrdinalIgnoreCase)
                ? DiscountService.Lines(type.RequiredDocuments) : DiscountService.CleanDocuments(row.List("Documents"));
            var missing = DiscountService.Missing(type, documents);
            if (missing.Count > 0) throw new RuleException($"These documents are not on file yet: {string.Join(", ", missing)}. If you have them, write All under Documents.");

            var (from, to) = DiscountService.Term(type, row.Date("Valid from"), row.Date("Valid until"), today);
            var enrollment = new DiscountEnrollment
            {
                ConsumerId = consumer.Id, DiscountTypeId = type.Id, EnrollmentState = EnrollmentStatus.Approved, ValidFrom = from, ValidTo = to,
                IdNumber = idNumber, BeneficiaryName = Text.Optional(row.Text("Beneficiary"), "The beneficiary", 200),
                DocumentsReceived = DiscountService.Join(documents), Notes = Text.Optional(row.Text("Notes"), "The note", 500),
                RequestedByUserId = user.UserId, RequestedBy = by, DecidedAt = now, DecidedBy = by,
            };
            inFile.Add((consumer.Id, type.Id));
            if (idNumber is not null) ids[(type.Id, idNumber.ToUpperInvariant())] = $"{consumer.Name} ({consumer.AccountNo})";
            return [enrollment];
        };
    }

    /// <summary>Blank would charge forever by accident, so an installment without an end must say so.</summary>
    private const string UntilStopped = "Until stopped";

    /// <summary>What is left of each installment: the bills here count from 1 again.</summary>
    private async Task<RowReader> ConsumerInstallmentsAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var account = await AccountReaderAsync(token);
        // Stopped and finished ones count too, so loading the same file again never starts them over.
        var given = (await db.ConsumerCharges.AsNoTracking().Select(c => new { c.ConsumerId, c.Name }).ToListAsync(token)).Select(c => (c.ConsumerId, c.Name.ToUpperInvariant())).ToHashSet();
        var inFile = new HashSet<(Guid, string)>();
        return row =>
        {
            var consumer = account(row);
            var name = Text.Required(row.Text("What it is for"), "What it is for", 100);
            var amount = row.Number("Amount per bill") ?? throw new RuleException("Amount per bill is required.");
            var left = row.Text("Bills left") ?? throw new RuleException($"Bills left is required. Write {UntilStopped} if it has no end.");
            int? bills = string.Equals(left, UntilStopped, StringComparison.OrdinalIgnoreCase) ? null : row.Whole("Bills left");
            if (bills is < 1 or > 120) throw new RuleException($"Bills left must be from 1 to 120, or {UntilStopped}.");
            var request = ConsumerChargeService.Check(new ConsumerChargeRequest(consumer.Id, name, amount, bills, row.Date("Start date") ?? today, row.Text("Notes")));

            var key = (consumer.Id, name.ToUpperInvariant());
            if (!inFile.Add(key)) throw new RuleException($"{name} for account {consumer.AccountNo} appears twice in the file. Give each its own name.");
            if (given.Contains(key)) return [];
            var charge = new ConsumerCharge { ConsumerId = consumer.Id };
            ConsumerChargeService.Apply(charge, request);
            return [charge];
        };
    }

    /// <summary>Deposits paid before Water Works. They charge nothing: the list shows them as held, and closing the account gives them back.</summary>
    private async Task<RowReader> ConsumerDepositsAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var account = await AccountReaderAsync(token);
        var given = (await db.ConsumerDeposits.AsNoTracking().Select(d => new { d.ConsumerId, d.Description, d.Amount }).ToListAsync(token))
            .GroupBy(d => (d.ConsumerId, d.Description.ToUpperInvariant())).ToDictionary(g => g.Key, g => g.First().Amount);
        var listed = (await DepositService.ReadAsync(db, null, token)).Where(r => r.ApplicationNumber is not null).ToLookup(r => r.ConsumerId, r => r.ApplicationNumber);
        var inFile = new HashSet<(Guid, string)>();
        return row =>
        {
            var consumer = account(row);
            var name = Text.Optional(row.Text("What it is for"), "What it is for", 100) ?? "Meter deposit";
            var amount = row.Number("Amount") ?? throw new RuleException("Amount is required.");
            if (amount <= 0 || decimal.Round(amount, 2) != amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
            var received = row.Date("Date received");
            if (received > today) throw new RuleException("The date received is in the future.");
            var deposit = new ConsumerDeposit
            {
                ConsumerId = consumer.Id, Description = name, Amount = amount, ReceivedOn = received,
                ReceiptNo = Text.Optional(row.Text("Receipt no."), "The receipt number", 50), Notes = Text.Optional(row.Text("Notes"), "The note", 500),
            };

            var key = (consumer.Id, name.ToUpperInvariant());
            if (!inFile.Add(key)) throw new RuleException($"{name} for account {consumer.AccountNo} appears twice in the file. Give each its own name.");
            if (given.TryGetValue(key, out var before))
                return before == amount ? [] : throw new RuleException($"{name} for account {consumer.AccountNo} is already here with {before:N2}. If that is wrong, remove it on the Deposits page and load this again.");
            if (listed[consumer.Id].FirstOrDefault() is { } application) row.Warnings.Add($"Account {consumer.AccountNo} already has a deposit from application {application}. Load this only if it is a different one.");
            return [deposit];
        };
    }

    // ── Preview and commit ──────────────────────────────────────────────────────────────────────────

    public async Task<MasterImportPreview> PreviewAsync(string kind, MasterImportRequest request, CancellationToken token)
    {
        var plan = await BuildPlanAsync(kind, request, token);
        return new MasterImportPreview(request.Rows.Count, plan.Valid, plan.Invalid, plan.Unchanged, plan.Problems);
    }

    public async Task<MasterImportResult> CommitAsync(string kind, MasterImportRequest request, CancellationToken token)
    {
        var key = Text.Clean(request.Key) ?? Guid.NewGuid().ToString("N");
        if (key.Length > 100) throw new RuleException("The import key is too long.");

        // The same key again: answer as the first time, load nothing.
        var earlier = await db.ImportBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Key == key && b.Kind == kind, token);
        if (earlier?.ResultJson is { } json) return JsonSerializer.Deserialize<MasterImportResult>(json)! with { Repeated = true };

        var plan = await BuildPlanAsync(kind, request, token);
        if (plan.Invalid > 0 && !request.SkipInvalid)
            throw new RuleException($"{plan.Invalid} row(s) have problems. Fix them, or choose to skip the problem rows.");
        if (plan.Valid == 0) throw new RuleException("There is no new row to load.");

        var result = new MasterImportResult(Guid.CreateVersion7(), false, request.Rows.Count, plan.Valid, plan.Invalid, plan.Unchanged, plan.Problems);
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
