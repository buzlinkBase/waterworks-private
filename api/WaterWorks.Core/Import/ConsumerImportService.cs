using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Import;

public interface IConsumerImportService
{
    /// <summary>Checks every row and says what a load would do. Changes nothing.</summary>
    Task<ImportPreview> PreviewAsync(ConsumerImportRequest request, CancellationToken token);

    /// <summary>Loads the rows (consumers, their meters and their opening balances) in one atomic save.</summary>
    Task<ImportResult> CommitAsync(ConsumerImportRequest request, CancellationToken token);
}

public sealed partial class ConsumerImportService(WaterWorksContext db, INumberSeriesService numbers, TimeProvider clock) : IConsumerImportService
{
    public const int MaxRows = 20_000;
    private const int MaxReportedProblems = 500;
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "yyyy/MM/dd", "M/d/yyyy", "MM/dd/yyyy", "d-MMM-yyyy", "dd-MMM-yyyy", "MMM d, yyyy", "d MMM yyyy"];

    // ── Planning: read every row, resolve what it points at, collect its problems. Nothing is saved. ──

    private sealed record Ref(Guid? Id, string? NewKey, string? NewName);

    private sealed class RowPlan
    {
        public int Row;
        public string? AccountNo;
        public string Name = "";
        public string? Address, ContactNo, Email, CareOf;
        public Guid ClassificationId;
        public Ref Barangay = null!, Zone = null!, Route = null!;
        public int Sequence;
        public ConsumerStatus State = ConsumerStatus.Active;
        public decimal? Latitude, Longitude;
        public string? MeterNo, MeterSize, NewBrandName;
        public Guid? BrandId;
        public string? BrandKey;
        public decimal InitialReading;
        public DateOnly InstalledOn;
        public decimal? OpeningBalance;
        public DateOnly? BalanceDate;
        public List<string> Warnings = [];
    }

    private sealed class Plan
    {
        public List<RowPlan> Valid = [];
        public List<ImportRowProblem> Problems = [];
        public int Invalid;
    }

    private sealed class Lookups
    {
        public Dictionary<string, Classification> Classifications = new();
        public Dictionary<string, Barangay> Barangays = new();
        public Dictionary<(Guid, string), Zone> Zones = new();
        public Dictionary<(Guid, string), Route> Routes = new();
        public Dictionary<string, MeterBrand> Brands = new();
        public HashSet<string> AccountNos = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> MeterNos = new(StringComparer.OrdinalIgnoreCase);
    }

    private async Task<Lookups> LoadLookupsAsync(CancellationToken token)
    {
        var l = new Lookups();
        foreach (var c in await db.Classifications.AsNoTracking().ToListAsync(token)) { l.Classifications.TryAdd(Key(c.Code), c); l.Classifications.TryAdd(Key(c.Name), c); }
        foreach (var b in await db.Barangays.AsNoTracking().ToListAsync(token)) { l.Barangays.TryAdd(Key(b.Code), b); l.Barangays.TryAdd(Key(b.Name), b); }
        foreach (var z in await db.Zones.AsNoTracking().ToListAsync(token)) { l.Zones.TryAdd((z.BarangayId, Key(z.Code)), z); l.Zones.TryAdd((z.BarangayId, Key(z.Name)), z); }
        foreach (var r in await db.Routes.AsNoTracking().ToListAsync(token)) { l.Routes.TryAdd((r.ZoneId, Key(r.Code)), r); l.Routes.TryAdd((r.ZoneId, Key(r.Name)), r); }
        foreach (var m in await db.MeterBrands.AsNoTracking().ToListAsync(token)) { l.Brands.TryAdd(Key(m.Code), m); l.Brands.TryAdd(Key(m.Name), m); }
        foreach (var a in await db.Consumers.AsNoTracking().Select(c => c.AccountNo).ToListAsync(token)) l.AccountNos.Add(a);
        foreach (var m in await db.Meters.AsNoTracking().Select(m => m.MeterNo).ToListAsync(token)) l.MeterNos.Add(m);
        return l;
    }

    private static string Key(string? value) => (value ?? "").Trim().ToLowerInvariant();

    private Plan BuildPlan(ConsumerImportRequest request, Lookups l)
    {
        if (request.Rows.Count == 0) throw new RuleException("The file has no rows.");
        if (request.Rows.Count > MaxRows) throw new RuleException($"The file has {request.Rows.Count} rows; load at most {MaxRows} at a time.");

        var plan = new Plan();
        var accountsInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var metersInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        foreach (var row in request.Rows)
        {
            var errors = new List<string>();
            var p = new RowPlan { Row = row.Row };

            p.Name = Text.Clean(row.Name) ?? "";
            if (p.Name.Length == 0) errors.Add("Name is required.");
            else if (p.Name.Length > 200) errors.Add("Name is longer than 200 characters.");
            p.Address = Limit(row.Address, "Address", 300, errors);
            p.ContactNo = Limit(row.ContactNo, "Contact number", 50, errors);
            p.Email = Limit(row.Email, "Email", 200, errors);
            p.CareOf = Limit(row.CareOf, "Care of", 200, errors);

            p.AccountNo = Text.Clean(row.AccountNo);
            if (p.AccountNo is { Length: > 32 }) errors.Add("Account number is longer than 32 characters.");
            else if (p.AccountNo is not null)
            {
                if (l.AccountNos.Contains(p.AccountNo)) errors.Add($"Account number {p.AccountNo} already exists.");
                else if (!accountsInFile.Add(p.AccountNo)) errors.Add($"Account number {p.AccountNo} appears twice in the file.");
            }

            var classKey = Key(row.Classification);
            if (classKey.Length == 0) errors.Add("Classification is required.");
            else if (!l.Classifications.TryGetValue(classKey, out var classification)) errors.Add($"Unknown classification '{row.Classification!.Trim()}'. Add it under Master data first.");
            else if (!classification.IsActive) errors.Add($"Classification '{classification.Name}' is inactive.");
            else p.ClassificationId = classification.Id;

            ResolveStructure(row, p, l, request.CreateMissingStructure, errors);

            if (Text.Clean(row.Sequence) is { } seq)
            {
                if (!int.TryParse(seq, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n < 0) errors.Add($"Sequence '{seq}' is not a whole number.");
                else p.Sequence = n;
            }

            if (Text.Clean(row.State) is { } state)
            {
                if (Enum.TryParse<ConsumerStatus>(state, ignoreCase: true, out var s)) p.State = s;
                else errors.Add($"Status '{state}' is not Active, Disconnected or Closed.");
            }

            p.Latitude = ParseCoordinate(row.Latitude, "Latitude", 90, errors);
            p.Longitude = ParseCoordinate(row.Longitude, "Longitude", 180, errors);

            ReadMeter(row, p, l, request.CreateMissingStructure, metersInFile, today, errors);
            ReadBalance(row, p, request.BalanceDate, errors);

            if (errors.Count > 0)
            {
                plan.Invalid++;
                plan.Problems.Add(new ImportRowProblem(row.Row, Text.Clean(row.AccountNo), Text.Clean(row.Name), errors, p.Warnings));
            }
            else
            {
                plan.Valid.Add(p);
                if (p.Warnings.Count > 0) plan.Problems.Add(new ImportRowProblem(row.Row, Text.Clean(row.AccountNo), p.Name, [], p.Warnings));
            }
        }
        return plan;
    }

    private static string? Limit(string? value, string label, int max, List<string> errors)
    {
        var text = Text.Clean(value);
        if (text is not null && text.Length > max) { errors.Add($"{label} is longer than {max} characters."); return null; }
        return text;
    }

    private void ResolveStructure(ConsumerImportRow row, RowPlan p, Lookups l, bool create, List<string> errors)
    {
        var bText = Text.Clean(row.Barangay); var zText = Text.Clean(row.Zone); var rText = Text.Clean(row.Route);
        if (bText is null || zText is null || rText is null)
        {
            errors.Add("Barangay, zone and route are all required.");
            return;
        }

        Ref barangay;
        if (l.Barangays.TryGetValue(Key(bText), out var b))
        {
            if (!b.IsActive) { errors.Add($"Barangay '{b.Name}' is inactive."); return; }
            barangay = new Ref(b.Id, null, null);
        }
        else if (create) barangay = new Ref(null, Key(bText), bText);
        else { errors.Add($"Unknown barangay '{bText}'."); return; }

        Ref zone;
        if (barangay.Id is { } bid && l.Zones.TryGetValue((bid, Key(zText)), out var z))
        {
            if (!z.IsActive) { errors.Add($"Zone '{z.Name}' is inactive."); return; }
            zone = new Ref(z.Id, null, null);
        }
        else if (create) zone = new Ref(null, $"{barangay.Id?.ToString() ?? barangay.NewKey}|{Key(zText)}", zText);
        else { errors.Add($"Unknown zone '{zText}' in barangay '{bText}'."); return; }

        Ref route;
        if (zone.Id is { } zid && l.Routes.TryGetValue((zid, Key(rText)), out var r))
        {
            if (!r.IsActive) { errors.Add($"Route '{r.Name}' is inactive."); return; }
            route = new Ref(r.Id, null, null);
        }
        else if (create) route = new Ref(null, $"{zone.Id?.ToString() ?? zone.NewKey}|{Key(rText)}", rText);
        else { errors.Add($"Unknown route '{rText}' in zone '{zText}'."); return; }

        p.Barangay = barangay; p.Zone = zone; p.Route = route;
        if (barangay.Id is null || zone.Id is null || route.Id is null)
            p.Warnings.Add("Adds new " + string.Join(", ", new[] { barangay.Id is null ? "barangay" : null, zone.Id is null ? "zone" : null, route.Id is null ? "route" : null }.Where(x => x is not null)) + ".");
    }

    private static decimal? ParseCoordinate(string? cell, string label, int limit, List<string> errors)
    {
        if (Text.Clean(cell) is not { } text) return null;
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || Math.Abs(value) > limit)
        { errors.Add($"{label} '{text}' is not a number between -{limit} and {limit}."); return null; }
        return value;
    }

    private void ReadMeter(ConsumerImportRow row, RowPlan p, Lookups l, bool create, HashSet<string> inFile, DateOnly today, List<string> errors)
    {
        p.MeterNo = Text.Clean(row.MeterNo);
        var brand = Text.Clean(row.MeterBrand);
        var size = Text.Clean(row.MeterSize);
        var reading = Text.Clean(row.InitialReading);
        var installed = Text.Clean(row.MeterInstalledDate);

        if (p.MeterNo is null)
        {
            if (brand is not null || size is not null || reading is not null || installed is not null)
                p.Warnings.Add("Meter details are ignored because there is no meter number.");
            return;
        }
        if (p.MeterNo.Length > 50) { errors.Add("Meter number is longer than 50 characters."); return; }
        if (l.MeterNos.Contains(p.MeterNo)) errors.Add($"Meter {p.MeterNo} already exists.");
        else if (!inFile.Add(p.MeterNo)) errors.Add($"Meter {p.MeterNo} appears twice in the file.");

        if (size is { Length: > 16 }) errors.Add("Meter size is longer than 16 characters."); else p.MeterSize = size;

        if (brand is not null)
        {
            if (l.Brands.TryGetValue(Key(brand), out var b))
            {
                if (!b.IsActive) errors.Add($"Meter brand '{b.Name}' is inactive."); else p.BrandId = b.Id;
            }
            else if (create) { p.BrandKey = Key(brand); p.NewBrandName = brand; }
            else errors.Add($"Unknown meter brand '{brand}'.");
        }

        if (reading is null) p.Warnings.Add("No initial reading: it starts at 0.");
        else if (!TryDecimal(reading, out var value) || value < 0) errors.Add($"Initial reading '{reading}' is not a number of 0 or more.");
        else p.InitialReading = value;

        if (installed is null) p.InstalledOn = today;
        else if (TryDate(installed, out var date)) p.InstalledOn = date;
        else errors.Add($"Meter installed date '{installed}' is not a date.");
    }

    private static void ReadBalance(ConsumerImportRow row, RowPlan p, DateOnly? defaultDate, List<string> errors)
    {
        var balance = Text.Clean(row.OpeningBalance);
        var date = Text.Clean(row.BalanceDate);
        if (balance is null)
        {
            if (date is not null) p.Warnings.Add("Balance date is ignored because there is no opening balance.");
            return;
        }
        if (!TryDecimal(balance, out var amount)) { errors.Add($"Opening balance '{balance}' is not a number."); return; }
        if (decimal.Round(amount, 2) != amount) { errors.Add($"Opening balance '{balance}' has more than two decimals."); return; }
        if (amount == 0) return;
        p.OpeningBalance = amount;

        if (date is null)
        {
            if (defaultDate is null) errors.Add("Opening balance needs a balance date (in the row, or the cut-over date for the whole file).");
            else p.BalanceDate = defaultDate;
        }
        else if (TryDate(date, out var parsed)) p.BalanceDate = parsed;
        else errors.Add($"Balance date '{date}' is not a date.");
    }

    // 1,234.50 and 1234.5 are both fine; a sheet's thousands separators are dropped.
    private static bool TryDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Replace(",", "").Replace(" ", ""), NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    private static bool TryDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        || DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    // ── Preview ─────────────────────────────────────────────────────────────────────────────────────

    public async Task<ImportPreview> PreviewAsync(ConsumerImportRequest request, CancellationToken token)
    {
        var plan = BuildPlan(request, await LoadLookupsAsync(token));
        var valid = plan.Valid;
        return new ImportPreview(
            request.Rows.Count, valid.Count, plan.Invalid,
            valid.Where(v => v.Barangay.Id is null).Select(v => v.Barangay.NewKey).Distinct().Count(),
            valid.Where(v => v.Zone.Id is null).Select(v => v.Zone.NewKey).Distinct().Count(),
            valid.Where(v => v.Route.Id is null).Select(v => v.Route.NewKey).Distinct().Count(),
            valid.Where(v => v.NewBrandName is not null).Select(v => v.BrandKey).Distinct().Count(),
            valid.Count(v => v.MeterNo is not null), valid.Count(v => v.OpeningBalance is not null),
            valid.Sum(v => v.OpeningBalance ?? 0),
            plan.Problems.Count > MaxReportedProblems, Report(plan));
    }

    private static IReadOnlyList<ImportRowProblem> Report(Plan plan) =>
        plan.Problems.OrderBy(p => p.Errors.Count == 0).ThenBy(p => p.Row).Take(MaxReportedProblems).ToList();

    // ── Commit ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<ImportResult> CommitAsync(ConsumerImportRequest request, CancellationToken token)
    {
        var key = Text.Clean(request.Key) ?? Guid.NewGuid().ToString("N");
        if (key.Length > 100) throw new RuleException("The import key is too long.");

        // The same key again: answer as the first time, load nothing.
        var earlier = await db.ImportBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Key == key, token);
        if (earlier?.ResultJson is { } json)
            return JsonSerializer.Deserialize<ImportResult>(json)! with { Repeated = true };

        var lookups = await LoadLookupsAsync(token);
        var plan = BuildPlan(request, lookups);
        if (plan.Invalid > 0 && !request.SkipInvalid)
            throw new RuleException($"{plan.Invalid} row(s) have problems. Fix them, or choose to skip the problem rows.");
        if (plan.Valid.Count == 0) throw new RuleException("There is no valid row to load.");

        var batchId = Guid.CreateVersion7();
        var created = new Created();
        var structure = await StructureBuilder.CreateAsync(db, lookups, created, token);
        var nextSequence = await db.Consumers.GroupBy(c => c.RouteId).Select(g => new { g.Key, Max = g.Max(c => c.Sequence) })
            .ToDictionaryAsync(x => x.Key, x => x.Max, token);

        foreach (var p in plan.Valid)
        {
            var place = structure.Route(p);
            var consumer = new Consumer
            {
                Id = Guid.CreateVersion7(),
                AccountNo = p.AccountNo ?? await numbers.NextAsync(NumberSeriesCodes.Account, token),
                Name = p.Name, Address = p.Address, ContactNo = p.ContactNo, Email = p.Email, CareOf = p.CareOf,
                ClassificationId = p.ClassificationId,
                RouteId = place.RouteId, ZoneId = place.ZoneId, BarangayId = place.BarangayId,
                ConsumerState = p.State, Latitude = p.Latitude, Longitude = p.Longitude,
            };
            consumer.Sequence = p.Sequence > 0 ? p.Sequence : nextSequence[place.RouteId] = nextSequence.GetValueOrDefault(place.RouteId) + 1;
            if (p.Sequence > nextSequence.GetValueOrDefault(place.RouteId)) nextSequence[place.RouteId] = p.Sequence;
            db.Consumers.Add(consumer);

            if (p.MeterNo is not null)
            {
                var meter = new Meter
                {
                    Id = Guid.CreateVersion7(), MeterNo = p.MeterNo, Size = p.MeterSize,
                    BrandId = p.BrandId ?? structure.Brand(p),
                    MeterState = p.State == ConsumerStatus.Closed ? MeterStatus.Removed : MeterStatus.Installed,
                };
                db.Meters.Add(meter);
                db.MeterAssignments.Add(new MeterAssignment
                {
                    ConsumerId = consumer.Id, MeterId = meter.Id, FromDate = p.InstalledOn, InitialReading = p.InitialReading,
                });
                created.Meters++;
            }

            if (p.OpeningBalance is { } amount)
            {
                db.LedgerEntries.Add(new LedgerEntry
                {
                    ConsumerId = consumer.Id, EntryDate = p.BalanceDate!.Value, Kind = LedgerEntryKind.Opening,
                    Description = "Opening balance", Reference = $"import:{batchId:N}",
                    Debit = amount > 0 ? amount : 0, Credit = amount < 0 ? -amount : 0, ImportBatchId = batchId,
                });
                created.OpeningBalances++;
                created.OpeningBalanceTotal += amount;
            }
        }

        var result = new ImportResult(
            batchId, false, request.Rows.Count, plan.Valid.Count, plan.Invalid,
            created.Barangays, created.Zones, created.Routes, created.Brands,
            created.Meters, created.OpeningBalances, created.OpeningBalanceTotal,
            plan.Problems.Count > MaxReportedProblems, Report(plan));

        db.ImportBatches.Add(new ImportBatch
        {
            Id = batchId, Key = key, Kind = ImportKinds.Consumers, FileName = Text.Clean(request.FileName),
            RowsTotal = result.Total, RowsImported = result.Imported, RowsSkipped = result.Skipped,
            ResultJson = JsonSerializer.Serialize(result),
        });

        try { await db.SaveChangesAsync(token); } // one save: all of it or none of it
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
        catch (DbUpdateException)
        {
            // The same key saved by a request that got there first.
            db.ChangeTracker.Clear();
            if (await db.ImportBatches.AsNoTracking().AnyAsync(b => b.Key == key, token))
                throw new RuleException("This file is already being loaded. Wait a moment and check the consumer list.");
            throw;
        }
        return result;
    }

    private sealed class Created
    {
        public int Barangays, Zones, Routes, Brands, Meters, OpeningBalances;
        public decimal OpeningBalanceTotal;
    }

    /// <summary>Creates the barangays, zones, routes and brands that valid rows need, once each, with unique codes.</summary>
    private sealed class StructureBuilder
    {
        private readonly WaterWorksContext _db;
        private readonly Created _created;
        private readonly Dictionary<string, Barangay> _barangays = new();
        private readonly Dictionary<string, (Guid ZoneId, Guid BarangayId)> _zones = new();
        private readonly Dictionary<string, Place> _routes = new();
        private readonly Dictionary<string, MeterBrand> _brands = new();
        private readonly Dictionary<Guid, Place> _existingRoutes = new();
        private readonly Dictionary<Guid, Guid> _barangayOfZone = new();
        private readonly HashSet<string> _barangayCodes, _brandCodes;
        private readonly Dictionary<Guid, HashSet<string>> _zoneCodes, _routeCodes;

        private StructureBuilder(WaterWorksContext db, Created created, HashSet<string> bc, HashSet<string> mc, Dictionary<Guid, HashSet<string>> zc, Dictionary<Guid, HashSet<string>> rc)
        { _db = db; _created = created; _barangayCodes = bc; _brandCodes = mc; _zoneCodes = zc; _routeCodes = rc; }

        public static async Task<StructureBuilder> CreateAsync(WaterWorksContext db, Lookups l, Created created, CancellationToken token)
        {
            var bc = (await db.Barangays.Select(b => b.Code).ToListAsync(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var mc = (await db.MeterBrands.Select(b => b.Code).ToListAsync(token)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var zc = (await db.Zones.Select(z => new { z.BarangayId, z.Code }).ToListAsync(token))
                .GroupBy(z => z.BarangayId).ToDictionary(g => g.Key, g => g.Select(z => z.Code).ToHashSet(StringComparer.OrdinalIgnoreCase));
            var rc = (await db.Routes.Select(r => new { r.ZoneId, r.Code }).ToListAsync(token))
                .GroupBy(r => r.ZoneId).ToDictionary(g => g.Key, g => g.Select(r => r.Code).ToHashSet(StringComparer.OrdinalIgnoreCase));
            var builder = new StructureBuilder(db, created, bc, mc, zc, rc);
            foreach (var z in await db.Zones.AsNoTracking().Select(z => new { z.Id, z.BarangayId }).ToListAsync(token)) builder._barangayOfZone[z.Id] = z.BarangayId;
            foreach (var r in await db.Routes.AsNoTracking().Select(r => new { r.Id, r.ZoneId }).ToListAsync(token))
                builder._existingRoutes[r.Id] = new Place(r.Id, r.ZoneId, builder._barangayOfZone[r.ZoneId]);
            return builder;
        }

        /// <summary>Where a consumer sits. Only keys, never navigation properties: an existing parent must not be re-attached.</summary>
        public sealed record Place(Guid RouteId, Guid ZoneId, Guid BarangayId);

        public Place Route(RowPlan p)
        {
            if (p.Route.Id is { } id) return _existingRoutes[id];
            if (_routes.TryGetValue(p.Route.NewKey!, out var known)) return known;

            var (zoneId, barangayId) = Zone(p);
            var route = new Route { Id = Guid.CreateVersion7(), ZoneId = zoneId, Name = p.Route.NewName!, Code = Unique(p.Route.NewName!, _routeCodes, zoneId) };
            _db.Routes.Add(route);
            var place = new Place(route.Id, zoneId, barangayId);
            _routes[p.Route.NewKey!] = place;
            _created.Routes++;
            return place;
        }

        private (Guid ZoneId, Guid BarangayId) Zone(RowPlan p)
        {
            if (p.Zone.Id is { } id) return (id, _barangayOfZone[id]);
            if (_zones.TryGetValue(p.Zone.NewKey!, out var known)) return known;

            var barangayId = Barangay(p);
            var zone = new Zone { Id = Guid.CreateVersion7(), BarangayId = barangayId, Name = p.Zone.NewName!, Code = Unique(p.Zone.NewName!, _zoneCodes, barangayId) };
            _db.Zones.Add(zone);
            _barangayOfZone[zone.Id] = barangayId;
            _zones[p.Zone.NewKey!] = (zone.Id, barangayId);
            _created.Zones++;
            return (zone.Id, barangayId);
        }

        private Guid Barangay(RowPlan p)
        {
            if (p.Barangay.Id is { } id) return id;
            if (_barangays.TryGetValue(p.Barangay.NewKey!, out var known)) return known.Id;

            var barangay = new Barangay { Id = Guid.CreateVersion7(), Name = p.Barangay.NewName!, Code = UniqueFlat(p.Barangay.NewName!, _barangayCodes) };
            _db.Barangays.Add(barangay);
            _barangays[p.Barangay.NewKey!] = barangay;
            _created.Barangays++;
            return barangay.Id;
        }

        public Guid? Brand(RowPlan p)
        {
            if (p.NewBrandName is null) return null;
            if (_brands.TryGetValue(p.BrandKey!, out var known)) return known.Id;
            var brand = new MeterBrand { Id = Guid.CreateVersion7(), Name = p.NewBrandName, Code = UniqueFlat(p.NewBrandName, _brandCodes) };
            _db.MeterBrands.Add(brand);
            _brands[p.BrandKey!] = brand;
            _created.Brands++;
            return brand.Id;
        }

        private static string Unique(string name, Dictionary<Guid, HashSet<string>> taken, Guid parent)
        {
            if (!taken.TryGetValue(parent, out var set)) taken[parent] = set = new(StringComparer.OrdinalIgnoreCase);
            return UniqueFlat(name, set);
        }

        private static string UniqueFlat(string name, HashSet<string> taken)
        {
            var baseCode = Slug(name);
            var code = baseCode;
            for (var n = 2; !taken.Add(code); n++) code = baseCode[..Math.Min(baseCode.Length, 16 - n.ToString().Length)] + n;
            return code;
        }
    }

    /// <summary>"Brgy. San Jose 2" becomes "BRGYSANJOSE2": letters and digits, upper case, at most 12 characters.</summary>
    internal static string Slug(string name)
    {
        var letters = NonAlphanumeric().Replace(name.Normalize(NormalizationForm.FormD), "").ToUpperInvariant();
        return letters.Length == 0 ? "X" : letters[..Math.Min(12, letters.Length)];
    }

    [GeneratedRegex("[^A-Za-z0-9]")]
    private static partial Regex NonAlphanumeric();
}
