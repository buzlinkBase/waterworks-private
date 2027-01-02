using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Import;

public interface IConsumerImportService
{
    /// <summary>The blank file to fill in, with the location's setup as dropdowns.</summary>
    Task<byte[]> TemplateAsync(ConsumerImportMode mode, CancellationToken token);

    /// <summary>Checks every row and says what a load would do. Changes nothing.</summary>
    Task<ImportPreview> PreviewAsync(ConsumerImportRequest request, CancellationToken token);

    /// <summary>Loads the rows (consumers, their meters and their opening balances) in one atomic save.</summary>
    Task<ImportResult> CommitAsync(ConsumerImportRequest request, CancellationToken token);
}

public sealed partial class ConsumerImportService(IUnitOfWorkService uow, INumberSeriesService numbers, TimeProvider clock) : IConsumerImportService
{
    private readonly WaterWorksContext db = uow.Context;

    public const int MaxRows = 20_000;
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
        public string? Notes;
        public bool PenaltyExempt;
        public bool VatExempt;
        public decimal? FlatRate;
        public List<string> Warnings = [];

        /// <summary>Set when the row adds to an account that already exists.</summary>
        public Existing? Account;
        /// <summary>The account's meter assignment whose last reading this row corrects.</summary>
        public Guid? CorrectAssignmentId;
        public decimal? CorrectReading;
        public DateOnly? CorrectDate;
    }

    private sealed record CurrentMeter(Guid AssignmentId, string MeterNo, decimal LastReading, DateOnly ReadOn, bool HasReadings);

    private sealed record Existing(Guid ConsumerId, ConsumerStatus State, CurrentMeter? Meter, bool HasOpening);

    private sealed class Plan
    {
        public List<RowPlan> Valid = [];
        public List<ImportRowProblem> Problems = [];
        public int Invalid, Unchanged;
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
        /// <summary>The accounts the file may add to; filled only when the load updates existing ones.</summary>
        public Dictionary<string, Existing> Accounts = new(StringComparer.OrdinalIgnoreCase);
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

    private async Task LoadExistingAsync(Lookups l, ConsumerImportRequest request, CancellationToken token)
    {
        var wanted = request.Rows.Select(r => Text.Clean(r.AccountNo)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var consumers = (await db.Consumers.AsNoTracking().Select(c => new { c.Id, c.AccountNo, c.ConsumerState }).ToListAsync(token))
            .Where(c => wanted.Contains(c.AccountNo)).ToList();
        var ids = consumers.Select(c => c.Id).ToList();

        var meters = (await db.MeterAssignments.AsNoTracking().Where(a => ids.Contains(a.ConsumerId) && a.ToDate == null)
            .Select(a => new { a.Id, a.ConsumerId, a.Meter.MeterNo, a.InitialReading, a.FromDate, 
                // A cut that was billed counts as a reading: its charge starts from this last reading.
                HasReadings = db.Readings.Any(r => r.MeterAssignmentId == a.Id) || db.DisconnectionOrders.Any(o => o.MeterAssignmentId == a.Id && o.FinalReading != null)
                    || db.ConnectionTransfers.Any(t => t.ConsumerId == a.ConsumerId && t.LastUsage != null && t.MovedOn == a.FromDate) })
            .ToListAsync(token)).GroupBy(a => a.ConsumerId).ToDictionary(g => g.Key, g => g.First());
        var opened = (await db.LedgerEntries.AsNoTracking().Where(e => ids.Contains(e.ConsumerId) && e.Kind == LedgerEntryKind.Opening)
            .Select(e => e.ConsumerId).ToListAsync(token)).ToHashSet();

        foreach (var c in consumers)
            l.Accounts[c.AccountNo] = new Existing(c.Id, c.ConsumerState,
                meters.TryGetValue(c.Id, out var m) ? new CurrentMeter(m.Id, m.MeterNo, m.InitialReading, m.FromDate, m.HasReadings) : null,
                opened.Contains(c.Id));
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
            var accountNo = Text.Clean(row.AccountNo);

            if (request.Mode == ConsumerImportMode.Details)
                ReadNew(row, p, l, request, accountsInFile, metersInFile, today, errors);
            else if (LeftBlank(row, request.Mode))
            {
                plan.Unchanged++;
                continue;
            }
            else if (accountNo is null) errors.Add("Account number is required.");
            else if (!l.Accounts.TryGetValue(accountNo, out var account)) errors.Add($"Account number {accountNo} does not exist. Import the consumer's details first.");
            else
            {
                p.Account = account;
                p.AccountNo = accountNo;
                if (!accountsInFile.Add(accountNo)) errors.Add($"Account number {accountNo} appears twice in the file.");
                if (request.Mode == ConsumerImportMode.Meters) ReadExistingMeter(row, p, l, request, metersInFile, today, errors);
                else ReadExistingBalance(row, p, request, errors);

                // Loaded before, or typed as it already is.
                if (errors.Count == 0 && p.MeterNo is null && p.CorrectAssignmentId is null && p.OpeningBalance is null)
                {
                    plan.Unchanged++;
                    continue;
                }
            }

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

    private void ReadNew(ConsumerImportRow row, RowPlan p, Lookups l, ConsumerImportRequest request,
        HashSet<string> accountsInFile, HashSet<string> metersInFile, DateOnly today, List<string> errors)
    {
        p.Name = Text.Clean(row.Name) ?? "";
        if (p.Name.Length == 0) errors.Add("Name is required.");
        else if (p.Name.Length > 200) errors.Add("Name is longer than 200 characters.");
        p.Address = Limit(row.Address, "Address", 300, errors);
        p.ContactNo = Limit(row.ContactNo, "Contact number", 50, errors);
        p.Email = Limit(row.Email, "Email", Text.EmailLength, errors);
        if (p.Email is not null && !Text.IsEmail(p.Email))
        {
            p.Warnings.Add($"Email '{p.Email}' is not valid, so it is left blank.");
            p.Email = null;
        }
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
            if (States.FirstOrDefault(s => string.Equals(s.ToString(), state, StringComparison.OrdinalIgnoreCase), ConsumerStatus.Applicant) is var s && s != ConsumerStatus.Applicant) p.State = s;
            else errors.Add($"Status '{state}' is not Active, Disconnected or Closed.");
        }

        p.Latitude = ParseCoordinate(row.Latitude, "Latitude", 90, errors);
        p.Longitude = ParseCoordinate(row.Longitude, "Longitude", 180, errors);

        ReadMeter(row, p, l, request.CreateMissingStructure, metersInFile, today, errors);
        ReadBalance(row, p, request.BalanceDate, errors);

        p.Notes = Limit(row.Notes, "Notes", 1000, errors);
        if (Text.Clean(row.PenaltyExempt) is { } exempt)
        {
            if (ParseYesNo(exempt) is { } yes) p.PenaltyExempt = yes;
            else errors.Add($"Penalty exempt '{exempt}' is not Yes or No.");
        }
        if (Text.Clean(row.VatExempt) is { } noVat)
        {
            if (ParseYesNo(noVat) is { } yes) p.VatExempt = yes;
            else errors.Add($"VAT exempt '{noVat}' is not Yes or No.");
        }
        if (Text.Clean(row.FlatRate) is { } flat)
        {
            if (!TryDecimal(flat, out var rate) || rate <= 0 || decimal.Round(rate, 2) != rate) errors.Add($"Flat rate '{flat}' must be more than 0, with at most two decimals.");
            else p.FlatRate = rate;
        }
    }

    /// <summary>What a consumer can be brought in as. An applicant comes in through New connections.</summary>
    private static readonly ConsumerStatus[] States = [ConsumerStatus.Active, ConsumerStatus.Disconnected, ConsumerStatus.Closed];

    private static bool? ParseYesNo(string text) => text.ToLowerInvariant() switch
    {
        "yes" or "y" or "true" or "1" or "exempt" => true,
        "no" or "n" or "false" or "0" => false,
        _ => null,
    };

    /// <summary>The template lists every account that lacks a meter or balance: a line nobody filled in says nothing.</summary>
    private static bool LeftBlank(ConsumerImportRow row, ConsumerImportMode mode)
    {
        string?[] cells = mode == ConsumerImportMode.Meters
            ? [row.MeterNo, row.MeterBrand, row.MeterSize, row.InitialReading, row.MeterInstalledDate]
            : [row.OpeningBalance];
        return cells.All(c => Text.Clean(c) is null);
    }

    private void ReadExistingMeter(ConsumerImportRow row, RowPlan p, Lookups l, ConsumerImportRequest request,
        HashSet<string> metersInFile, DateOnly today, List<string> errors)
    {
        var account = p.Account!;
        var meterNo = Text.Clean(row.MeterNo);
        var reading = Text.Clean(row.InitialReading);
        var date = Text.Clean(row.MeterInstalledDate);

        if (account.Meter is { } current)
        {
            if (meterNo is not null && !string.Equals(meterNo, current.MeterNo, StringComparison.OrdinalIgnoreCase))
                errors.Add($"This account has meter {current.MeterNo}, not {meterNo}. Change meters on the consumer's page.");
            else
            {
                decimal? last = null;
                DateOnly? readOn = null;
                if (reading is not null)
                {
                    if (!TryDecimal(reading, out var value) || value < 0) errors.Add($"Last reading '{reading}' is not a number of 0 or more.");
                    else if (value != current.LastReading) last = value;
                }
                if (date is not null)
                {
                    if (!TryDate(date, out var parsed)) errors.Add($"Last reading date '{date}' is not a date.");
                    else if (parsed != current.ReadOn) readOn = parsed;
                }
                if (last is not null || readOn is not null)
                {
                    if (current.HasReadings) errors.Add("Readings have already been entered for this meter, so its last reading can't be changed.");
                    else { p.CorrectAssignmentId = current.AssignmentId; p.CorrectReading = last; p.CorrectDate = readOn; }
                }
            }
        }
        else if (meterNo is not null)
        {
            if (account.State == ConsumerStatus.Closed) errors.Add("This account is closed: it can't take a meter.");
            else ReadMeter(row, p, l, request.CreateMissingStructure, metersInFile, today, errors);
        }
        else errors.Add("This account has no meter: give the meter number.");
    }

    private static void ReadExistingBalance(ConsumerImportRow row, RowPlan p, ConsumerImportRequest request, List<string> errors)
    {
        ReadBalance(row, p, request.BalanceDate, errors);
        if (p.OpeningBalance is not null && p.Account!.HasOpening)
            errors.Add("This account already has an opening balance. Correct it with a debit or credit memo.");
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

        if (reading is null) p.Warnings.Add("No last reading: it starts at 0.");
        else if (!TryDecimal(reading, out var value) || value < 0) errors.Add($"Last reading '{reading}' is not a number of 0 or more.");
        else p.InitialReading = value;

        if (installed is null) p.InstalledOn = today;
        else if (TryDate(installed, out var date)) p.InstalledOn = date;
        else errors.Add($"Last reading date '{installed}' is not a date.");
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
    internal static bool TryDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Replace(",", "").Replace(" ", ""), NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    internal static bool TryDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        || DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    // ── Preview ─────────────────────────────────────────────────────────────────────────────────────

    public async Task<ImportPreview> PreviewAsync(ConsumerImportRequest request, CancellationToken token)
    {
        var lookups = await LoadLookupsAsync(token);
        if (request.Mode != ConsumerImportMode.Details) await LoadExistingAsync(lookups, request, token);
        var plan = BuildPlan(request, lookups);
        var valid = plan.Valid;
        var added = valid.Where(v => v.Account is null).ToList();
        return new ImportPreview(
            request.Rows.Count, valid.Count, plan.Invalid,
            added.Where(v => v.Barangay.Id is null).Select(v => v.Barangay.NewKey).Distinct().Count(),
            added.Where(v => v.Zone.Id is null).Select(v => v.Zone.NewKey).Distinct().Count(),
            added.Where(v => v.Route.Id is null).Select(v => v.Route.NewKey).Distinct().Count(),
            valid.Where(v => v.NewBrandName is not null).Select(v => v.BrandKey).Distinct().Count(),
            valid.Count(v => v.MeterNo is not null), valid.Count(v => v.OpeningBalance is not null),
            valid.Sum(v => v.OpeningBalance ?? 0),
            Report(plan), valid.Count - added.Count, plan.Unchanged);
    }

    private static IReadOnlyList<ImportRowProblem> Report(Plan plan) =>
        plan.Problems.OrderBy(p => p.Errors.Count == 0).ThenBy(p => p.Row).ToList();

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
        if (request.Mode != ConsumerImportMode.Details) await LoadExistingAsync(lookups, request, token);
        var plan = BuildPlan(request, lookups);
        if (plan.Invalid > 0 && !request.SkipInvalid)
            throw new RuleException($"{plan.Invalid} row(s) have problems. Fix them, or choose to skip the problem rows.");
        if (plan.Valid.Count == 0) throw new RuleException("There is no valid row to load.");

        var batchId = Guid.CreateVersion7();
        var created = new Created();
        var structure = await StructureBuilder.CreateAsync(db, lookups, created, token);
        var nextSequence = await db.Consumers.GroupBy(c => c.RouteId).Select(g => new { g.Key, Max = g.Max(c => c.Sequence) })
            .ToDictionaryAsync(x => x.Key, x => x.Max, token);

        var corrected = plan.Valid.Where(p => p.CorrectAssignmentId is not null).Select(p => p.CorrectAssignmentId!.Value).ToList();
        var assignments = await db.MeterAssignments.Where(a => corrected.Contains(a.Id)).ToDictionaryAsync(a => a.Id, token);
        // Numbers the file gives are not saved yet: automatic ones must step over them.
        var given = plan.Valid.Select(p => p.AccountNo).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var p in plan.Valid)
        {
            Guid consumerId;
            var state = p.State;
            if (p.Account is { } account)
            {
                consumerId = account.ConsumerId;
                state = account.State;
                if (p.CorrectAssignmentId is { } assignmentId)
                {
                    var assignment = assignments[assignmentId];
                    assignment.InitialReading = p.CorrectReading ?? assignment.InitialReading;
                    assignment.FromDate = p.CorrectDate ?? assignment.FromDate;
                }
                created.Updated++;
            }
            else
            {
                var place = structure.Route(p);
                var consumer = new Consumer
                {
                    Id = Guid.CreateVersion7(),
                    AccountNo = p.AccountNo ?? await BeginningEntry.NextAccountNoAsync(db, numbers, given, token),
                    Name = p.Name, Address = p.Address, ContactNo = p.ContactNo, Email = p.Email, CareOf = p.CareOf,
                    ClassificationId = p.ClassificationId,
                    RouteId = place.RouteId, ZoneId = place.ZoneId, BarangayId = place.BarangayId,
                    ConsumerState = p.State, Latitude = p.Latitude, Longitude = p.Longitude,
                    Notes = p.Notes, PenaltyExempt = p.PenaltyExempt, VatExempt = p.VatExempt, FlatRateAmount = p.FlatRate,
                };
                consumer.Sequence = p.Sequence > 0 ? p.Sequence : nextSequence[place.RouteId] = WalkingOrder.Next(nextSequence.GetValueOrDefault(place.RouteId));
                if (p.Sequence > nextSequence.GetValueOrDefault(place.RouteId)) nextSequence[place.RouteId] = p.Sequence;
                db.Consumers.Add(consumer);
                consumerId = consumer.Id;
            }

            if (p.MeterNo is not null)
            {
                var (meter, assignment) = BeginningEntry.NewMeter(consumerId, state, p.MeterNo, p.BrandId ?? structure.Brand(p), p.MeterSize, p.InitialReading, p.InstalledOn);
                db.Meters.Add(meter);
                db.MeterAssignments.Add(assignment);
                created.Meters++;
            }

            if (p.OpeningBalance is { } amount)
            {
                var entry = BeginningEntry.OpeningBalance(consumerId, p.BalanceDate!.Value, amount);
                entry.Reference = $"import:{batchId:N}";
                entry.ImportBatchId = batchId;
                db.LedgerEntries.Add(entry);
                created.OpeningBalances++;
                created.OpeningBalanceTotal += amount;
            }
        }

        var result = new ImportResult(
            batchId, false, request.Rows.Count, plan.Valid.Count, plan.Invalid,
            created.Barangays, created.Zones, created.Routes, created.Brands,
            created.Meters, created.OpeningBalances, created.OpeningBalanceTotal,
            Report(plan), created.Updated, plan.Unchanged);

        db.ImportBatches.Add(new ImportBatch
        {
            Id = batchId, Key = key,
            Kind = request.Mode switch
            {
                ConsumerImportMode.Meters => ImportKinds.ConsumerMeters,
                ConsumerImportMode.Balances => ImportKinds.ConsumerBalances,
                _ => ImportKinds.Consumers,
            },
            FileName = Text.Clean(request.FileName),
            RowsTotal = result.Total, RowsImported = result.Imported, RowsSkipped = result.Skipped,
            ResultJson = JsonSerializer.Serialize(result),
        });

        try { await uow.CommitChangesAsync("", token); } // one save: all of it or none of it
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
        public int Barangays, Zones, Routes, Brands, Meters, OpeningBalances, Updated;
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
        /// <summary>The highest order number in use under each barangay (zones) and each zone (routes).</summary>
        private readonly Dictionary<Guid, int> _lastOrder = new();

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
            foreach (var z in await db.Zones.AsNoTracking().Select(z => new { z.Id, z.BarangayId, z.SortOrder }).ToListAsync(token))
            {
                builder._barangayOfZone[z.Id] = z.BarangayId;
                builder._lastOrder[z.BarangayId] = Math.Max(z.SortOrder, builder._lastOrder.GetValueOrDefault(z.BarangayId));
            }
            foreach (var r in await db.Routes.AsNoTracking().Select(r => new { r.Id, r.ZoneId, r.SortOrder }).ToListAsync(token))
            {
                builder._existingRoutes[r.Id] = new Place(r.Id, r.ZoneId, builder._barangayOfZone[r.ZoneId]);
                builder._lastOrder[r.ZoneId] = Math.Max(r.SortOrder, builder._lastOrder.GetValueOrDefault(r.ZoneId));
            }
            return builder;
        }

        /// <summary>Where a consumer sits. Only keys, never navigation properties: an existing parent must not be re-attached.</summary>
        public sealed record Place(Guid RouteId, Guid ZoneId, Guid BarangayId);

        private int NextOrder(Guid parent) => _lastOrder[parent] = WalkingOrder.Next(_lastOrder.GetValueOrDefault(parent));

        public Place Route(RowPlan p)
        {
            if (p.Route.Id is { } id) return _existingRoutes[id];
            if (_routes.TryGetValue(p.Route.NewKey!, out var known)) return known;

            var (zoneId, barangayId) = Zone(p);
            var route = new Route { Id = Guid.CreateVersion7(), ZoneId = zoneId, Name = p.Route.NewName!, Code = Unique(p.Route.NewName!, _routeCodes, zoneId), SortOrder = NextOrder(zoneId) };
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
            var zone = new Zone { Id = Guid.CreateVersion7(), BarangayId = barangayId, Name = p.Zone.NewName!, Code = Unique(p.Zone.NewName!, _zoneCodes, barangayId), SortOrder = NextOrder(barangayId) };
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

            var barangay = new Barangay { Id = Guid.CreateVersion7(), Name = p.Barangay.NewName!, Code = ImportCodes.Unique(p.Barangay.NewName!, _barangayCodes) };
            _db.Barangays.Add(barangay);
            _barangays[p.Barangay.NewKey!] = barangay;
            _created.Barangays++;
            return barangay.Id;
        }

        public Guid? Brand(RowPlan p)
        {
            if (p.NewBrandName is null) return null;
            if (_brands.TryGetValue(p.BrandKey!, out var known)) return known.Id;
            var brand = new MeterBrand { Id = Guid.CreateVersion7(), Name = p.NewBrandName, Code = ImportCodes.Unique(p.NewBrandName, _brandCodes) };
            _db.MeterBrands.Add(brand);
            _brands[p.BrandKey!] = brand;
            _created.Brands++;
            return brand.Id;
        }

        private static string Unique(string name, Dictionary<Guid, HashSet<string>> taken, Guid parent)
        {
            if (!taken.TryGetValue(parent, out var set)) taken[parent] = set = new(StringComparer.OrdinalIgnoreCase);
            return ImportCodes.Unique(name, set);
        }
    }
}
