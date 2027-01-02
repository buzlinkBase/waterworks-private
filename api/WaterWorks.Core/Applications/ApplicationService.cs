using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Applications;

public interface IApplicationService
{
    Task<IReadOnlyList<FeeDto>> GetFeesAsync(CancellationToken token);
    Task<FeeDto> SaveFeeAsync(Guid? id, FeeRequest request, CancellationToken token);

    Task<PagedResult<ApplicationDto>> SearchAsync(ApplicationQuery query, CancellationToken token);
    Task<ApplicationDto> GetAsync(Guid id, CancellationToken token);
    Task<ApplicationDto> ApplyAsync(ApplyRequest request, CancellationToken token);
    Task<ApplicationDto> CancelAsync(Guid id, CancellationToken token);
    Task<ApplicationDto> InspectAsync(Guid id, InspectRequest request, CancellationToken token);
    Task<ApplicationDto> ApproveAsync(Guid id, CancellationToken token, string? note = null);
    Task<ApplicationDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token);
    Task<ApplicationDto> RequestFeeWaiverAsync(Guid id, FeeWaiverRequest request, CancellationToken token);
    Task<ApplicationDto> InstallAsync(Guid id, InstallRequest request, CancellationToken token);
    Task<ApplicationDto> ActivateAsync(Guid id, CancellationToken token);
}

/// <summary>
/// New connections. Approval creates the account (as an applicant) and charges the fees on its ledger, so they are
/// paid at the cashier like any other charge; the meter can be installed only once they are paid; activation makes
/// the account billable from the next period. A consumer with an exception can have fees waived instead: a credit
/// memo that goes through the memo approval and, once approved, closes them as a payment would.
/// </summary>
public sealed class ApplicationService(
    IUnitOfWorkService uow, INumberSeriesService numbers, IConsumerService consumers, IMeterService meters, IReceivablesService receivables,
    ICurrentUser user, TimeProvider clock, IApprovalEngine approvals, IAdjustmentService adjustments) : IApplicationService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;
    private DateOnly Today => LocalClock.Today(clock);

    // ── Fee schedule ───────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<FeeDto>> GetFeesAsync(CancellationToken token) =>
        await db.ConnectionFees.AsNoTracking().OrderByDescending(f => f.IsActive).ThenBy(f => f.SortOrder).ThenBy(f => f.FeeType.Name)
            .Select(f => new FeeDto(f.Id, f.FeeTypeId, f.FeeType.Code, f.FeeType.Name, f.Amount, f.FeeType.IsDeposit, f.ClassificationId, f.Classification == null ? null : f.Classification.Name, f.IsActive)).ToListAsync(token);

    public async Task<FeeDto> SaveFeeAsync(Guid? id, FeeRequest request, CancellationToken token)
    {
        var type = await db.FeeTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.FeeTypeId, token) ?? throw new RuleException("Choose the fee from the list.");
        if (request.IsActive && !type.IsActive) throw new RuleException($"{type.Name} is not in use any more. Make it active under Master data first.");
        if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
        if (request.ClassificationId is { } cid && !await db.Classifications.AnyAsync(c => c.Id == cid, token)) throw new RuleException("Choose a classification from the list.");

        ConnectionFee fee;
        if (id is null) { fee = new ConnectionFee { SortOrder = await db.ConnectionFees.CountAsync(token) + 1 }; db.ConnectionFees.Add(fee); }
        else fee = await db.ConnectionFees.FirstOrDefaultAsync(f => f.Id == id, token) ?? throw new NotFoundException("The fee");
        // One amount per applicant: the same fee for everyone and for a classification would be charged to it twice.
        if (request.IsActive && await db.ConnectionFees.Include(f => f.Classification).FirstOrDefaultAsync(f => f.FeeTypeId == type.Id && f.IsActive && f.Id != fee.Id
                && (f.ClassificationId == null || request.ClassificationId == null || f.ClassificationId == request.ClassificationId), token) is { } other)
            throw new RuleException($"{type.Name} is already charged to {(other.Classification is { } only ? $"{only.Name} applicants" : "every applicant")}, so someone would pay it twice. Change that fee, or limit each one to its own classification.");

        fee.FeeTypeId = type.Id; fee.Amount = request.Amount; fee.ClassificationId = request.ClassificationId; fee.IsActive = request.IsActive;
        await uow.CommitChangesAsync("", token);
        return (await GetFeesAsync(token)).Single(f => f.Id == fee.Id);
    }

    // ── Applications ───────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<ApplicationDto>> SearchAsync(ApplicationQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = Query(tracking: false);
        if (Text.Clean(query.Search) is { } search) q = q.Where(a => a.ApplicantName.Contains(search) || a.ApplicationNumber.Contains(search) || (a.Consumer != null && a.Consumer.AccountNo.Contains(search)));
        if (query.Status is { Length: > 0 } status)
        {
            if (status == "Open") q = q.Where(a => a.ApplicationState != ApplicationStatus.Completed && a.ApplicationState != ApplicationStatus.Rejected && a.ApplicationState != ApplicationStatus.Cancelled);
            else q = q.Where(a => a.ApplicationState == Enum.Parse<ApplicationStatus>(status));
        }

        var total = await q.CountAsync(token);
        var rows = await q.OrderByDescending(a => a.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        var items = new List<ApplicationDto>();
        foreach (var a in rows) items.Add(await ToDtoAsync(a, token));
        return new PagedResult<ApplicationDto>(items, total, page, size);
    }

    public async Task<ApplicationDto> GetAsync(Guid id, CancellationToken token) => await ToDtoAsync(await LoadAsync(id, false, token), token);

    public async Task<ApplicationDto> ApplyAsync(ApplyRequest request, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to take an application.");
        var name = Text.Required(request.ApplicantName, "The applicant's name", 200);
        var classification = await db.Classifications.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ClassificationId, token) ?? throw new RuleException("Choose the classification.");
        var route = await db.Routes.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.RouteId, token) ?? throw new RuleException("Choose the route.");
        if (!classification.IsActive) throw new RuleException("This classification is inactive.");
        if (!route.IsActive) throw new RuleException("This route is inactive.");
        if (request.ExistingConsumerId is { } existing && !await db.Consumers.AnyAsync(c => c.Id == existing, token)) throw new RuleException("Choose the existing consumer from the list.");

        if (request.AfterConsumerId is { } after && !await IsOnRouteAsync(after, route.Id, token)) throw new RuleException("Choose the neighbor from the consumers on this route.");

        var app = new ServiceApplication
        {
            Id = Guid.CreateVersion7(), ApplicationNumber = await numbers.NextAsync(NumberSeriesCodes.ServiceApplication, token),
            ApplicantName = name, Address = Text.Optional(request.Address, "The address", 300), ContactNo = Text.Optional(request.ContactNo, "The contact number", 50),
            Email = Text.Email(request.Email), ClassificationId = classification.Id, RouteId = route.Id,
            RequestedMeterSize = Text.Optional(request.RequestedMeterSize, "The meter size", 32), Notes = Text.Optional(request.Notes, "The note", 1000),
            ExistingConsumerId = request.ExistingConsumerId, AfterConsumerId = request.AfterConsumerId, VatExempt = request.VatExempt, RequestedByUserId = userId, RequestedBy = user.Name ?? "Unknown",
        };
        var fees = await db.ConnectionFees.AsNoTracking().Include(f => f.FeeType).Where(f => f.IsActive && (f.ClassificationId == null || f.ClassificationId == classification.Id)).OrderBy(f => f.SortOrder).ToListAsync(token);
        db.ServiceApplications.Add(app);
        db.ServiceApplicationFees.AddRange(fees.Select(f => new ServiceApplicationFee { Id = Guid.CreateVersion7(), ApplicationId = app.Id, Description = f.FeeType.Name, Amount = f.Amount, IsDeposit = f.FeeType.IsDeposit }));

        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
        return await GetAsync(app.Id, token);
    }

    private Task<bool> IsOnRouteAsync(Guid consumerId, Guid routeId, CancellationToken token) =>
        db.Consumers.AnyAsync(c => c.Id == consumerId && c.RouteId == routeId && c.ConsumerState != ConsumerStatus.Closed, token);

    public async Task<ApplicationDto> CancelAsync(Guid id, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState is not (ApplicationStatus.Applied or ApplicationStatus.Inspected)) throw new RuleException("Only an application that is not approved yet can be cancelled.");
        a.ApplicationState = ApplicationStatus.Cancelled;
        await approvals.CancelAsync(ApprovalType.Connection, a.Id, token);
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(a, token);
    }

    public async Task<ApplicationDto> InspectAsync(Guid id, InspectRequest request, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState != ApplicationStatus.Applied) throw new RuleException("Only an application waiting for inspection can be inspected.");
        var notes = Text.Required(request.Notes, "The inspection note", 1000);
        if (request.Latitude is < -90 or > 90) throw new RuleException("Latitude must be between -90 and 90.");
        if (request.Longitude is < -180 or > 180) throw new RuleException("Longitude must be between -180 and 180.");
        var on = request.InspectedOn ?? Today;
        if (on > Today) throw new RuleException("The inspection can't be dated in the future.");

        if (request.Place is { } place && place.AfterConsumerId != a.AfterConsumerId)
        {
            if (place.AfterConsumerId is { } after && !await IsOnRouteAsync(after, a.RouteId, token)) throw new RuleException("Choose the neighbor from the consumers on this route.");
            a.AfterConsumerId = place.AfterConsumerId;
            a.AfterConsumer = place.AfterConsumerId is { } chosen ? await db.Consumers.FirstAsync(c => c.Id == chosen, token) : null;
        }

        a.InspectedOn = on; a.InspectedBy = user.Name ?? "Unknown"; a.InspectionPassed = request.Passed; a.InspectionNotes = notes;
        a.Latitude = request.Latitude; a.Longitude = request.Longitude;
        if (request.Passed)
        {
            a.ApplicationState = ApplicationStatus.Inspected;
            await approvals.StartAsync(ApprovalSubjects.From(a) with { RequestedAt = clock.GetUtcNow().UtcDateTime }, token);
        }
        else { a.ApplicationState = ApplicationStatus.Rejected; a.DecisionReason = $"Failed inspection: {notes}"; a.DecidedBy = a.InspectedBy; a.DecidedAt = clock.GetUtcNow().UtcDateTime; }
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(a, token);
    }

    public async Task<ApplicationDto> ApproveAsync(Guid id, CancellationToken token, string? note = null)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState != ApplicationStatus.Inspected) throw new RuleException("An application can be approved after it passed inspection.");
        var result = await approvals.ApproveAsync(ApprovalSubjects.From(a), note, token);
        if (!result.Final)
        {
            await uow.CommitChangesAsync("", token);
            return await ToDtoAsync(a, token);
        }

        // Creating the consumer commits on its own, so the consumer, the fees and the approval go in one transaction.
        return await uow.InTransactionAsync(async () =>
        {
            // The neighbor may have moved or closed since: the new account then goes last, and the approval is not held up.
            var after = a.AfterConsumerId is { } neighbor && await IsOnRouteAsync(neighbor, a.RouteId, token) ? a.AfterConsumerId : null;
            // Nor by an email taken before emails were checked: it stays on the application only.
            var email = Text.IsEmail(a.Email) ? a.Email : null;
            var consumer = await consumers.CreateAsync(new ConsumerRequest(null, a.ApplicantName, a.Address, a.ContactNo, email, null, a.ClassificationId, a.RouteId, null, a.Latitude, a.Longitude, null,
                ConnectionOfId: a.ExistingConsumerId, AfterConsumerId: after, VatExempt: a.VatExempt), token);
            db.ChangeTracker.Clear();
            a = await LoadAsync(id, true, token);
            var created = await db.Consumers.FirstAsync(c => c.Id == consumer.Id, token);
            created.ConsumerState = ConsumerStatus.Applicant;

            foreach (var fee in a.Fees.Where(f => f.Amount > 0))
            {
                var entry = new LedgerEntry
                {
                    Id = Guid.CreateVersion7(), ConsumerId = created.Id, EntryDate = Today, Kind = LedgerEntryKind.Fee,
                    Description = fee.IsDeposit ? $"{fee.Description} (deposit)" : fee.Description, Reference = a.ApplicationNumber, Debit = fee.Amount,
                };
                db.LedgerEntries.Add(entry);
                fee.LedgerEntryId = entry.Id;
            }
            a.ConsumerId = created.Id;
            a.ApplicationState = ApplicationStatus.Approved;
            a.DecidedBy = user.Name ?? "Unknown"; a.DecidedAt = clock.GetUtcNow().UtcDateTime;
            await uow.CommitChangesAsync("", token);
            return await ToDtoAsync(a, token);
        }, token);
    }

    public async Task<ApplicationDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState is not (ApplicationStatus.Applied or ApplicationStatus.Inspected)) throw new RuleException("Only an application that is not approved yet can be rejected.");
        a.DecisionReason = Text.Required(request.Reason, "The reason", 500);
        if (a.ApplicationState == ApplicationStatus.Inspected) await approvals.DeclineAsync(ApprovalSubjects.From(a), a.DecisionReason, token);
        a.ApplicationState = ApplicationStatus.Rejected;
        a.DecidedBy = user.Name ?? "Unknown"; a.DecidedAt = clock.GetUtcNow().UtcDateTime;
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(a, token);
    }

    public async Task<ApplicationDto> RequestFeeWaiverAsync(Guid id, FeeWaiverRequest request, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState != ApplicationStatus.Approved || a.ConsumerId is not { } consumerId)
            throw new RuleException("Fees can be waived once the application is approved and before the meter is installed.");
        var reason = Text.Required(request.Reason, "The reason", 400);

        var waivers = await WaiversAsync(a, token);
        if (waivers.Values.FirstOrDefault(w => w.AdjustmentState is AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved) is { } waiting)
            throw new RuleException($"A waiver of {waiting.Amount:N2} is already waiting for approval. Wait for the decision, or cancel it under Adjustments.");

        var ids = (request.FeeIds ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new RuleException("Choose the fees to waive.");
        var chosen = a.Fees.Where(f => ids.Contains(f.Id)).ToList();
        if (chosen.Count != ids.Count) throw new RuleException("Choose fees of this application.");
        if (chosen.FirstOrDefault(f => f.WaiverAdjustmentId is { } w && waivers.TryGetValue(w, out var memo) && memo.AdjustmentState == AdjustmentStatus.Approved) is { } done)
            throw new RuleException($"{done.Description} is already waived.");

        var (openIds, open, _) = await FeeStateAsync(a, token);
        if (open == 0) throw new RuleException("The fees are already paid, so there is nothing to waive.");
        if (!chosen.Any(f => f.LedgerEntryId is { } l && openIds.Contains(l))) throw new RuleException("The fees you chose are already paid.");
        // What was paid already stays paid: the waiver covers at most what is still owed.
        var amount = Math.Min(chosen.Sum(f => f.Amount), open);

        var names = string.Join(", ", chosen.Select(f => f.Description));
        var memo = await adjustments.StartConnectionFeeWaiverAsync(consumerId, amount, Truncate($"{a.ApplicationNumber} · waive {names}: {reason}", 500), token);
        foreach (var fee in chosen) fee.WaiverAdjustmentId = memo.Id;
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(a, token);
    }

    public async Task<ApplicationDto> InstallAsync(Guid id, InstallRequest request, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState != ApplicationStatus.Approved) throw new RuleException("The meter can be installed once the application is approved.");
        var (_, open, _) = await FeeStateAsync(a, token);
        if (open > 0) throw new RuleException($"The fees are not paid yet ({open:N2} still open). The consumer pays at the cashier first, or the fees are waived with approval.");
        var on = request.InstalledOn ?? Today;
        if (on > Today) throw new RuleException("The installation can't be dated in the future.");

        // Assigning the meter commits on its own, so the assignment and the application go in one transaction.
        return await uow.InTransactionAsync(async () =>
        {
            await meters.AssignAsync(a.ConsumerId!.Value, new AssignMeterRequest(request.MeterId, on, request.InitialReading), token);
            db.ChangeTracker.Clear();
            a = await LoadAsync(id, true, token);
            a.MeterId = request.MeterId; a.InstalledOn = on; a.InitialReading = request.InitialReading; a.InstalledBy = user.Name ?? "Unknown";
            a.ApplicationState = ApplicationStatus.Installed;
            await uow.CommitChangesAsync("", token);
            return await ToDtoAsync(a, token);
        }, token);
    }

    public async Task<ApplicationDto> ActivateAsync(Guid id, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.ApplicationState != ApplicationStatus.Installed) throw new RuleException("The connection is activated after the meter is installed.");
        var consumer = await db.Consumers.FirstAsync(c => c.Id == a.ConsumerId, token);
        consumer.ConsumerState = ConsumerStatus.Active;
        a.ApplicationState = ApplicationStatus.Completed;
        a.CompletedAt = clock.GetUtcNow().UtcDateTime;
        await uow.CommitChangesAsync("", token);
        return await ToDtoAsync(a, token);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    private IQueryable<ServiceApplication> Query(bool tracking)
    {
        var q = db.ServiceApplications.Include(a => a.Classification).Include(a => a.Route).Include(a => a.Consumer).Include(a => a.ExistingConsumer).Include(a => a.AfterConsumer).Include(a => a.Fees).AsQueryable();
        return tracking ? q : q.AsNoTracking();
    }

    private async Task<ServiceApplication> LoadAsync(Guid id, bool tracking, CancellationToken token) =>
        await Query(tracking).FirstOrDefaultAsync(a => a.Id == id, token) ?? throw new NotFoundException("The application");

    /// <summary>The fees charged and which are still open on the ledger.</summary>
    private async Task<(HashSet<Guid> OpenIds, decimal Open, bool Charged)> FeeStateAsync(ServiceApplication a, CancellationToken token)
    {
        var ids = a.Fees.Where(f => f.LedgerEntryId is not null).Select(f => f.LedgerEntryId!.Value).ToHashSet();
        if (a.ConsumerId is null || ids.Count == 0) return ([], 0m, ids.Count > 0);
        var due = await receivables.GetDueAsync(a.ConsumerId.Value, token);
        var open = due.OpenItems.Where(i => ids.Contains(i.LedgerEntryId)).ToList();
        return (open.Select(i => i.LedgerEntryId).ToHashSet(), open.Sum(i => i.Open), true);
    }

    /// <summary>The waiver memos the application's fees are linked to, by id.</summary>
    private async Task<Dictionary<Guid, Adjustment>> WaiversAsync(ServiceApplication a, CancellationToken token)
    {
        var ids = a.Fees.Where(f => f.WaiverAdjustmentId is not null).Select(f => f.WaiverAdjustmentId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await db.Adjustments.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, token);
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    private static string? WaiverOf(ServiceApplicationFee f, Dictionary<Guid, Adjustment> waivers) =>
        f.WaiverAdjustmentId is { } id && waivers.TryGetValue(id, out var memo)
            ? memo.AdjustmentState switch
            {
                AdjustmentStatus.Approved => "Waived",
                AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved => "Pending",
                _ => null,
            }
            : null;

    private async Task<ApplicationDto> ToDtoAsync(ServiceApplication a, CancellationToken token)
    {
        var (openIds, open, _) = await FeeStateAsync(a, token);
        var charged = a.ConsumerId is not null;
        var waivers = await WaiversAsync(a, token);
        var fees = a.Fees.OrderBy(f => f.CreatedAt)
            .Select(f => new ApplicationFeeDto(f.Id, f.Description, f.Amount, f.IsDeposit, charged && f.LedgerEntryId is { } l && !openIds.Contains(l), WaiverOf(f, waivers))).ToList();
        var waiver = waivers.Values.OrderByDescending(w => w.CreatedAt).FirstOrDefault() is { } w
            ? new FeeWaiverDto(w.Id, w.AdjustmentState.ToString(), w.Amount, w.Reason, w.MemoNumber, w.RequestedBy, w.CreatedAt, w.DecidedBy, w.DecisionReason, w.RequestedByUserId == user.UserId)
            : null;
        var meterNo = a.MeterId is { } mid ? await db.Meters.AsNoTracking().Where(m => m.Id == mid).Select(m => m.MeterNo).FirstOrDefaultAsync(token) : null;
        var infos = a.ApplicationState == ApplicationStatus.Inspected ? await approvals.DescribeAsync([ApprovalSubjects.From(a)], token) : null;
        return new ApplicationDto(
            a.Id, a.ApplicationNumber, a.ApplicationState.ToString(), a.ApplicantName, a.Address, a.ContactNo, a.Email, a.ClassificationId, a.Classification.Name,
            a.RouteId, a.Route.Name, a.RequestedMeterSize, a.Notes, a.RequestedBy, a.CreatedAt, a.RequestedByUserId == user.UserId,
            a.InspectedOn, a.InspectedBy, a.InspectionPassed, a.InspectionNotes, a.Latitude, a.Longitude, a.DecidedBy, a.DecidedAt, a.DecisionReason,
            a.ConsumerId, a.Consumer?.AccountNo, a.MeterId, meterNo, a.InstalledOn, a.InitialReading,
            a.Fees.Sum(f => f.Amount), a.Fees.Where(f => f.IsDeposit).Sum(f => f.Amount), open, charged && open == 0, fees, waiver, infos?.GetValueOrDefault(a.Id),
            a.ExistingConsumerId, a.ExistingConsumer?.AccountNo, a.AfterConsumerId, a.AfterConsumer?.Name, a.VatExempt);
    }
}
