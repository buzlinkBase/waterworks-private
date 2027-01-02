using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Import;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using Text = WaterWorks.Core.Common.Text;

namespace WaterWorks.Core.Cashiering;

/// <summary>
/// Payments consumers made through a payment app or center (GCash, Bayad) where the location is a biller, loaded
/// from a filled-in file. They post as counter payments do, but no cash drawer is involved, so no session is needed.
/// </summary>
public interface IBillerPaymentService
{
    Task<byte[]> TemplateAsync(CancellationToken token);
    Task<BillerPaymentPreview> PreviewAsync(MasterImportRequest request, CancellationToken token);
    Task<BillerPaymentResult> CommitAsync(MasterImportRequest request, CancellationToken token);
}

public sealed partial class BillerPaymentService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock) : IBillerPaymentService
{
    private readonly WaterWorksContext db = uow.Context;

    private const string App = "Payment app", ReferenceNo = "Reference no.", PaidOn = "Payment date", Account = "Account no.",
        Amount = "Amount", ConsumerName = "Consumer name", PaidBy = "Paid by";

    /// <summary>The web matches columns on these names. First what the app asks the payer for: the account and its name.</summary>
    public static readonly IReadOnlyList<string> Headers = [App, Account, ConsumerName, Amount, PaidOn, ReferenceNo, PaidBy];

    private const decimal MaxAmount = 100_000_000m;
    private const int MaxReference = 60;

    /// <summary>A payment older than this is probably a wrong year.</summary>
    private const int OldAfterDays = 90;

    public async Task<byte[]> TemplateAsync(CancellationToken token)
    {
        var apps = await db.PaymentChannels.AsNoTracking().Where(c => c.IsBiller && c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).Select(c => c.Name).ToListAsync(token);
        if (apps.Count == 0) throw new RuleException("There is no active payment app. Add one under Master data first.");
        using var file = new TemplateWorkbook("Payments", Headers, ReferenceNo, Account);
        file.Choice(App, apps);
        var consumers = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState != ConsumerStatus.Closed).Select(c => new { c.AccountNo, c.Name }).ToListAsync(token);
        file.AccountAndName(Account, ConsumerName, consumers.Select(c => (c.AccountNo, c.Name)).ToList());
        return file.Save();
    }

    /// <summary>
    /// An app gives a reference number once, so a payment is posted once: this key is unique in the location.
    /// Reversing the payment frees it (see <see cref="CashieringService.ReverseAsync"/>).
    /// </summary>
    internal static string KeyOf(Guid channelId, string reference) => $"app:{channelId:N}:{WhiteSpace().Replace(reference, "").ToUpperInvariant()}";

    // ── Planning: read every row and work out what it would pay. Nothing is saved. ──────────────────

    private sealed record Match(Guid Id, string AccountNo, string Name, ConsumerStatus State);

    private sealed class Row
    {
        public required MasterImportRow Source;
        public readonly List<string> Errors = [], Warnings = [];
        public PaymentChannel? Channel;
        public string? Reference, AccountNo, GivenName, PayorName, Key;
        public DateOnly Date;
        public decimal Amount;
        public Match? Consumer;
        public decimal BalanceBefore;
        public ConsumerDue Due = null!;
        public decimal Advance;
        public string? Cell(string header) => Text.Clean(Source.Cells.GetValueOrDefault(header));
    }

    private sealed record Plan(List<Row> Rows)
    {
        /// <summary>In the order they post: the oldest payment first.</summary>
        public List<Row> Valid { get; } = Rows.Where(r => r.Errors.Count == 0).OrderBy(r => r.Date).ThenBy(r => r.Source.Row).ToList();
        public int Invalid => Rows.Count - Valid.Count;
        public decimal Total => Valid.Sum(r => r.Amount);
        public List<ImportRowProblem> Problems => Rows.Where(r => r.Errors.Count + r.Warnings.Count > 0).OrderBy(r => r.Errors.Count == 0)
            .Select(r => new ImportRowProblem(r.Source.Row, r.AccountNo, r.Consumer?.Name ?? r.GivenName, r.Errors, r.Warnings)).ToList();
        public List<AppTotal> ByApp => Valid.GroupBy(r => r.Channel!.Name).Select(g => new AppTotal(g.Key, g.Count(), g.Sum(r => r.Amount))).OrderByDescending(a => a.Amount).ToList();
    }

    private async Task<Plan> BuildPlanAsync(MasterImportRequest request, CancellationToken token)
    {
        if (request.Rows.Count == 0) throw new RuleException("The file has no rows.");
        if (request.Rows.Count > ConsumerImportService.MaxRows) throw new RuleException($"The file has {request.Rows.Count} rows; load at most {ConsumerImportService.MaxRows} at a time.");

        var apps = new Dictionary<string, PaymentChannel>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in await db.PaymentChannels.AsNoTracking().Where(c => c.IsBiller).OrderByDescending(c => c.IsActive).ToListAsync(token)) { apps.TryAdd(c.Name, c); apps.TryAdd(c.Code, c); }
        var locked = (await db.BillingPeriods.AsNoTracking().Where(p => p.IsLocked).Select(p => new { p.Year, p.Month }).ToListAsync(token)).Select(p => (p.Year, p.Month)).ToHashSet();

        var rows = request.Rows.Select(r => new Row { Source = r }).ToList();
        foreach (var row in rows) Read(row, apps, locked);

        var consumers = await FindConsumersAsync(rows, token);
        foreach (var row in rows.Where(r => r.AccountNo is not null))
        {
            if (!consumers.TryGetValue(row.AccountNo!, out var consumer)) { row.Errors.Add($"No consumer has account no. {row.AccountNo}."); continue; }
            row.Consumer = consumer;
            if (row.GivenName is not null && !SameName(row.GivenName, consumer.Name)) row.Warnings.Add($"This account belongs to {consumer.Name}. Check the account number.");
            if (consumer.State == ConsumerStatus.Closed) row.Warnings.Add("This account is closed.");
        }

        var posted = await PostedKeysAsync(rows, token);
        var inFile = new Dictionary<string, int>();
        foreach (var row in rows.Where(r => r.Key is not null))
        {
            if (posted.TryGetValue(row.Key!, out var number)) row.Errors.Add($"{row.Channel!.Name} reference {row.Reference} is already posted as {number}.");
            else if (!inFile.TryAdd(row.Key!, row.Source.Row)) row.Errors.Add($"{row.Channel!.Name} reference {row.Reference} is also on line {inFile[row.Key!]}.");
        }

        var plan = new Plan(rows);
        await SettleAsync(plan.Valid, token);
        return plan;
    }

    private void Read(Row row, Dictionary<string, PaymentChannel> apps, HashSet<(int, int)> locked)
    {
        var today = LocalClock.Today(clock);

        if (row.Cell(App) is not { } app) row.Errors.Add("Choose the payment app.");
        else if (!apps.TryGetValue(app, out var channel)) row.Errors.Add($"Unknown payment app '{app}'. Add it under Master data first.");
        else if (!channel.IsActive) row.Errors.Add($"{channel.Name} is inactive. Make it active under Master data first.");
        else row.Channel = channel;

        row.Reference = row.Cell(ReferenceNo);
        if (row.Reference is null) row.Errors.Add("Reference no. is required.");
        else if (row.Reference.Length > MaxReference) row.Errors.Add($"Reference no. can have at most {MaxReference} characters.");
        else if (Shortened().IsMatch(row.Reference)) row.Errors.Add($"Excel shortened the reference number to {row.Reference}. Type it in full.");
        else if (row.Channel is not null) row.Key = KeyOf(row.Channel.Id, row.Reference);

        if (row.Cell(PaidOn) is not { } date) row.Errors.Add("Payment date is required.");
        else if (!TryDay(date, out row.Date)) row.Errors.Add($"Payment date '{date}' is not a date.");
        else if (row.Date > today) row.Errors.Add("The payment date is in the future.");
        else if (row.Date != today && locked.Contains((row.Date.Year, row.Date.Month))) row.Errors.Add($"{row.Date.ToString("MMMM yyyy", CultureInfo.InvariantCulture)} is locked, so a payment can't be dated in it.");
        else if (today.DayNumber - row.Date.DayNumber > OldAfterDays) row.Warnings.Add($"The payment is from {row.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)}. Check the date.");

        if (row.Cell(Amount) is not { } amount) row.Errors.Add("Amount is required.");
        else if (!ConsumerImportService.TryDecimal(amount, out row.Amount)) row.Errors.Add($"Amount '{amount}' is not a number.");
        else if (row.Amount <= 0) row.Errors.Add("The amount must be more than 0.");
        else if (decimal.Round(row.Amount, 2) != row.Amount) row.Errors.Add("The amount can have at most two decimals.");
        else if (row.Amount > MaxAmount) row.Errors.Add("That amount is too large. Check it.");

        row.AccountNo = row.Cell(Account);
        if (row.AccountNo is null) row.Errors.Add("Account no. is required.");
        // As the reference it would block the consumer's next payment as already posted.
        else if (row.Reference is not null && string.Equals(row.Reference, row.AccountNo, StringComparison.OrdinalIgnoreCase))
            row.Errors.Add("Reference no. is the same as the account number. Enter the number the payment app gave this payment.");
        row.GivenName = row.Cell(ConsumerName);
        row.PayorName = row.Cell(PaidBy);
        if (row.PayorName?.Length > 200) row.Errors.Add("Paid by can have at most 200 characters.");
    }

    private async Task<Dictionary<string, Match>> FindConsumersAsync(List<Row> rows, CancellationToken token)
    {
        var found = new Dictionary<string, Match>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in rows.Select(r => r.AccountNo).OfType<string>().Distinct().Chunk(1000))
            foreach (var c in await db.Consumers.AsNoTracking().Where(c => part.Contains(c.AccountNo)).Select(c => new Match(c.Id, c.AccountNo, c.Name, c.ConsumerState)).ToListAsync(token))
                found[c.AccountNo] = c;
        return found;
    }

    private async Task<Dictionary<string, string>> PostedKeysAsync(List<Row> rows, CancellationToken token)
    {
        var posted = new Dictionary<string, string>();
        foreach (var part in rows.Select(r => r.Key).OfType<string>().Distinct().Chunk(1000))
            foreach (var p in await db.Payments.AsNoTracking().Where(p => part.Contains(p.IdempotencyKey)).Select(p => new { p.IdempotencyKey, p.ReceiptNumber }).ToListAsync(token))
                posted[p.IdempotencyKey] = p.ReceiptNumber;
        return posted;
    }

    /// <summary>What each payment finds unpaid, each one after the payments of the same consumer before it.</summary>
    private async Task SettleAsync(List<Row> rows, CancellationToken token)
    {
        var ledgers = new Dictionary<Guid, List<LedgerRow>>();
        foreach (var part in rows.Select(r => r.Consumer!.Id).Distinct().Chunk(1000))
        {
            foreach (var id in part) ledgers[id] = [];
            foreach (var l in await db.LedgerEntries.AsNoTracking().Where(l => part.Contains(l.ConsumerId))
                .Select(l => new { l.ConsumerId, Entry = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token))
                ledgers[l.ConsumerId].Add(l.Entry);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var row in rows)
        {
            var ledger = ledgers[row.Consumer!.Id];
            row.Due = Receivables.Compute(row.Consumer.Id, ledger);
            row.BalanceBefore = row.Due.Balance;
            row.Advance = Receivables.Apply(row.Due.OpenItems, row.Amount).Advance;
            ledger.Add(new LedgerRow(Guid.NewGuid(), row.Date, now, LedgerEntryKind.Payment, "", null, 0m, row.Amount, null));
        }
    }

    // ── Preview and commit ──────────────────────────────────────────────────────────────────────────

    public async Task<BillerPaymentPreview> PreviewAsync(MasterImportRequest request, CancellationToken token)
    {
        var plan = await BuildPlanAsync(request, token);
        return new BillerPaymentPreview(plan.Rows.Count, plan.Valid.Count, plan.Invalid, 0, plan.Problems, plan.Total, plan.ByApp,
            plan.Valid.Select(r => new BillerPaymentLine(r.Source.Row, r.Channel!.Name, r.Reference!, r.Date, r.Consumer!.AccountNo, r.Consumer.Name, r.Amount,
                r.BalanceBefore, r.BalanceBefore - r.Amount, r.Advance)).ToList());
    }

    public async Task<BillerPaymentResult> CommitAsync(MasterImportRequest request, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to post payments.");
        var key = Text.Clean(request.Key) ?? throw new RuleException("The upload has no key. Reload the page and try again.");
        if (key.Length > 100) throw new RuleException("The import key is too long.");

        // The same upload again: answer as the first time, post nothing.
        var earlier = await db.ImportBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Key == key && b.Kind == ImportKinds.BillerPayments, token);
        if (earlier?.ResultJson is { } json) return JsonSerializer.Deserialize<BillerPaymentResult>(json)! with { Repeated = true };

        var plan = await BuildPlanAsync(request, token);
        if (plan.Invalid > 0 && !request.SkipInvalid) throw new RuleException($"{plan.Invalid} row(s) have problems. Fix them, or choose to skip the problem rows.");
        if (plan.Valid.Count == 0) throw new RuleException("There is no payment to post.");

        var batchId = Guid.CreateVersion7();
        var receipts = await numbers.NextManyAsync(NumberSeriesCodes.ElectronicPayment, plan.Valid.Count, token);
        var entities = new List<object>();
        var payments = new List<LedgerEntry>();
        foreach (var (row, receipt) in plan.Valid.Zip(receipts))
        {
            var posted = PaymentPosting.Post(new Payment
            {
                ConsumerId = row.Consumer!.Id, ChannelId = row.Channel!.Id, TransactionDate = row.Date, Amount = row.Amount, ReceiptNumber = receipt,
                Reference = row.Reference, PayorName = row.PayorName, IdempotencyKey = row.Key!, ReceivedBy = user.Name ?? "Staff", ReceivedByUserId = userId, ImportBatchId = batchId,
            }, row.Due.OpenItems, $"Payment · {row.Channel.Name} {receipt}");
            entities.AddRange(posted.Rows);
            payments.Add(posted.Entry);
        }
        // Saved with the payments: a bill settled early earns its discount now.
        entities.AddRange(await EarlyPaymentCredits.EarnedByAsync(db, payments, token));

        var result = new BillerPaymentResult(batchId, false, plan.Rows.Count, plan.Valid.Count, plan.Invalid, 0, plan.Problems, plan.Total, plan.ByApp, receipts[0], receipts[^1]);
        entities.Add(new ImportBatch
        {
            Id = batchId, Key = key, Kind = ImportKinds.BillerPayments, FileName = Text.Optional(request.FileName, "The file name", 260),
            RowsTotal = result.Total, RowsImported = result.Imported, RowsSkipped = result.Skipped, ResultJson = JsonSerializer.Serialize(result),
        });
        db.AddRange(entities);

        try { await uow.CommitChangesAsync("", token); } // one save: all of it or none of it
        catch (DbUpdateException ex)
        {
            db.ChangeTracker.Clear();
            // Someone else got there first: with the same upload, the same reference, or the next number.
            if (await db.ImportBatches.AsNoTracking().AnyAsync(b => b.Key == key, token)) throw new RuleException("This file was already posted. Check the payments list.");
            if (ex is DbUpdateConcurrencyException || (await PostedKeysAsync(plan.Valid, token)).Count > 0)
                throw new RuleException("Someone else posted payments at the same moment, so nothing was posted. Check the file again.");
            throw;
        }
        return result;
    }

    // ── Reading cells ───────────────────────────────────────────────────────────────────────────────

    /// <summary>A date, also when the app's report gives the time with it.</summary>
    private static bool TryDay(string text, out DateOnly day)
    {
        if (ConsumerImportService.TryDate(text, out day)) return true;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return false;
        day = DateOnly.FromDateTime(time);
        return true;
    }

    /// <summary>"REYES, ANA" and "Ana M. Reyes" are the same person: one name holds every word of the other.</summary>
    private static bool SameName(string given, string own)
    {
        var (a, b) = (Words(given), Words(own));
        return a.IsSubsetOf(b) || b.IsSubsetOf(a);
    }

    private static HashSet<string> Words(string name)
    {
        var plain = new string(name.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return NotLetters().Split(plain.ToUpperInvariant()).Where(w => w.Length > 1).ToHashSet();
    }

    [GeneratedRegex(@"\s+")] private static partial Regex WhiteSpace();
    [GeneratedRegex(@"[^\p{L}\p{N}]+")] private static partial Regex NotLetters();
    [GeneratedRegex(@"^\d(\.\d+)?E\+\d+$", RegexOptions.IgnoreCase)] private static partial Regex Shortened();
}
