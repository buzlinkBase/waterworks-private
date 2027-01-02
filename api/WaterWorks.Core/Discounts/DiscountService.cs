using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Discounts;

public interface IDiscountService
{
    Task<IReadOnlyList<DiscountTypeDto>> GetTypesAsync(CancellationToken token);
    Task<DiscountTypeDto> SaveTypeAsync(Guid? id, DiscountTypeRequest request, CancellationToken token);
    Task<DiscountTypeDto> CloneTypeAsync(Guid id, CancellationToken token);

    Task<PagedResult<EnrollmentDto>> SearchAsync(EnrollmentQuery query, CancellationToken token);
    Task<EnrollmentDto> GetAsync(Guid id, CancellationToken token);
    Task<EnrollmentDto> EnrollAsync(EnrollRequest request, CancellationToken token);
    Task<EnrollmentDto> SetDocumentsAsync(Guid id, DocumentsRequest request, CancellationToken token);
    Task<EnrollmentDto> SetDetailsAsync(Guid id, DetailsRequest request, CancellationToken token);
    Task<EnrollmentDto> ApproveAsync(Guid id, ApproveRequest request, CancellationToken token);
    Task<EnrollmentDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token);
    Task<EnrollmentDto> RevokeAsync(Guid id, DecisionRequest request, CancellationToken token);
    Task<EnrollmentDto> RenewAsync(Guid id, RenewRequest request, CancellationToken token);
}

/// <summary>
/// Discount types and who is enrolled. An enrollment needs the documents the type asks for and a renewal
/// date; billing reads only approved enrollments whose dates cover the bill date.
/// </summary>
public sealed class DiscountService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock, IApprovalEngine approvals) : IDiscountService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;
    private DateOnly Today => LocalClock.Today(clock);

    // ── Types ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<DiscountTypeDto>> GetTypesAsync(CancellationToken token) =>
        (await db.DiscountTypes.AsNoTracking().Include(t => t.Waivers).OrderByDescending(t => t.IsActive).ThenBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(token)).Select(ToDto).ToList();

    /// <summary>The rules a discount type must meet whatever is stored around it. Presets are held to the same ones.</summary>
    public static (string Code, string Name, List<string> Documents, string? Label) Check(DiscountTypeRequest request)
    {
        var code = Text.Code(request.Code, "The code");
        var name = Text.Required(request.Name, "The name", 100);
        if (request.Method == DiscountMethod.Percent && request.Value is <= 0 or > 100)
            throw new RuleException("A percentage must be more than 0 and at most 100.");
        if (request.Method == DiscountMethod.Fixed && request.Value <= 0) throw new RuleException("The amount must be more than 0.");
        if (decimal.Round(request.Value, 4) != request.Value) throw new RuleException("The value can have at most 4 decimals.");
        if (request.MaxConsumption is <= 0) throw new RuleException("The consumption limit must be more than 0, or left empty for no limit.");
        if (request.ConsumptionRule == DiscountConsumptionRule.FirstCubicMetersOnly && request.MaxConsumption is null) throw new RuleException("Give the number of cubic metres the discount covers.");
        if (request.ValidityMonths is < 1 or > 120) throw new RuleException("An approval can last from 1 to 120 months.");
        var documents = CleanDocuments(request.RequiredDocuments);
        if (request.MaxAmountPerBill is <= 0) throw new RuleException("The most a bill can be discounted must be more than 0, or left empty for no ceiling.");
        Limits.Check(null, null, request.EffectiveFrom, request.EffectiveTo);
        Text.Optional(request.LegalBasis, "The legal basis", 200);
        return (code, name, documents, LabelTemplate.Clean(request.LabelTemplate, LabelTemplate.DiscountTokens));
    }

    /// <summary>Checks the request and writes it on the discount (all but the surcharges it waives). The import uses it too.</summary>
    public static void Apply(DiscountType type, DiscountTypeRequest request)
    {
        var (code, name, documents, label) = Check(request);
        type.Code = code; type.Name = name; type.Method = request.Method; type.Value = request.Value; type.MaxConsumption = request.MaxConsumption;
        type.RequiredDocuments = documents.Count == 0 ? null : string.Join('\n', documents); type.ValidityMonths = request.ValidityMonths; type.IsActive = request.IsActive;
        type.AppliesTo = request.AppliesTo; type.SortOrder = request.SortOrder; type.CanStack = request.CanStack; type.MaxAmountPerBill = request.MaxAmountPerBill;
        type.LabelTemplate = label; type.EffectiveFrom = request.EffectiveFrom; type.EffectiveTo = request.EffectiveTo;
        type.LegalBasis = Text.Optional(request.LegalBasis, "The legal basis", 200); type.RequiresIdNumber = request.RequiresIdNumber;
        type.ConsumptionRule = request.ConsumptionRule; type.ExemptsVat = request.ExemptsVat;
    }

    public async Task<DiscountTypeDto> SaveTypeAsync(Guid? id, DiscountTypeRequest request, CancellationToken token)
    {
        var code = Check(request).Code;

        DiscountType type;
        if (id is null) { type = new DiscountType(); db.DiscountTypes.Add(type); }
        else type = await db.DiscountTypes.Include(t => t.Waivers).FirstOrDefaultAsync(t => t.Id == id, token) ?? throw new NotFoundException("The discount");

        var waived = (request.WaivedSurchargeIds ?? []).Distinct().ToList();
        if (waived.Count > 0 && await db.Surcharges.CountAsync(s => waived.Contains(s.Id), token) != waived.Count) throw new RuleException("One of the surcharges this discount waives doesn't exist any more.");

        if (await db.Surcharges.FirstOrDefaultAsync(s => s.IsVat && waived.Contains(s.Id), token) is { } vat) throw new RuleException($"A discount can't waive {vat.Name}. Turn on No E-VAT on the discount instead.");

        if (await db.DiscountTypes.AnyAsync(t => t.Code == code && t.Id != type.Id, token)) throw new RuleException($"There is already a discount with the code {code}.");

        Apply(type, request);
        foreach (var gone in type.Waivers.Where(w => !waived.Contains(w.SurchargeId)).ToList()) db.DiscountWaivers.Remove(gone);
        foreach (var add in waived.Where(sid => type.Waivers.All(w => w.SurchargeId != sid))) db.DiscountWaivers.Add(new DiscountWaiver { DiscountTypeId = type.Id, SurchargeId = add });
        await uow.CommitChangesAsync("", token);
        return ToDto(await db.DiscountTypes.AsNoTracking().Include(t => t.Waivers).FirstAsync(t => t.Id == type.Id, token));
    }

    /// <summary>A copy, turned off, with a new code and name, to change into a variation.</summary>
    public async Task<DiscountTypeDto> CloneTypeAsync(Guid id, CancellationToken token)
    {
        var source = await db.DiscountTypes.AsNoTracking().Include(t => t.Waivers).FirstOrDefaultAsync(t => t.Id == id, token) ?? throw new NotFoundException("The discount");
        var existing = await db.DiscountTypes.AsNoTracking().Select(t => new { t.Code, t.Name }).ToListAsync(token);
        var codes = existing.Select(t => t.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var code = $"{source.Code}-2";
        for (var i = 3; codes.Contains(code) || code.Length > 16; i++) code = $"{source.Code[..Math.Min(source.Code.Length, 12)]}-{i}";
        var copy = new DiscountType
        {
            Code = code, Name = Limits.CopyName(source.Name, existing.Select(t => t.Name).ToHashSet()), Method = source.Method, Value = source.Value,
            MaxConsumption = source.MaxConsumption, RequiredDocuments = source.RequiredDocuments, ValidityMonths = source.ValidityMonths, AppliesTo = source.AppliesTo, LegalBasis = source.LegalBasis, RequiresIdNumber = source.RequiresIdNumber,
            SortOrder = source.SortOrder, CanStack = source.CanStack, MaxAmountPerBill = source.MaxAmountPerBill, LabelTemplate = source.LabelTemplate,
            EffectiveFrom = source.EffectiveFrom, EffectiveTo = source.EffectiveTo, IsActive = false, ConsumptionRule = source.ConsumptionRule, ExemptsVat = source.ExemptsVat,
        };
        // The copy and what it waives go together: a copy without its waivers would discount differently.
        await uow.InTransactionAsync(async () =>
        {
            db.DiscountTypes.Add(copy);
            await uow.CommitChangesAsync("", token);
            foreach (var w in source.Waivers) db.DiscountWaivers.Add(new DiscountWaiver { DiscountTypeId = copy.Id, SurchargeId = w.SurchargeId });
            await uow.CommitChangesAsync("", token);
        }, token);
        return ToDto(await db.DiscountTypes.AsNoTracking().Include(t => t.Waivers).FirstAsync(t => t.Id == copy.Id, token));
    }

    // ── Enrollments ────────────────────────────────────────────────────────────────────────────────

    public async Task<PagedResult<EnrollmentDto>> SearchAsync(EnrollmentQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var today = Today;
        var q = db.DiscountEnrollments.AsNoTracking().Include(e => e.Consumer).Include(e => e.DiscountType).AsQueryable();

        if (query.ConsumerId is { } c) q = q.Where(e => e.ConsumerId == c);
        if (Text.Clean(query.Search) is { } search) q = q.Where(e => e.Consumer.Name.Contains(search) || e.Consumer.AccountNo.Contains(search));
        switch (query.Status)
        {
            case "Expired": q = q.Where(e => e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo < today); break;
            case "Approved": q = q.Where(e => e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo >= today); break;
            case "Pending" or "Rejected" or "Revoked": var s = Enum.Parse<EnrollmentStatus>(query.Status); q = q.Where(e => e.EnrollmentState == s); break;
        }
        if (query.EndingSoon == true)
        {
            var until = today.AddDays(DiscountBook.ExpiryWarningDays);
            q = q.Where(e => e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo >= today && e.ValidTo <= until);
        }

        var total = await q.CountAsync(token);
        var rows = await q.OrderBy(e => e.Consumer.Name).ThenByDescending(e => e.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        var infos = await approvals.DescribeAsync(rows.Where(e => e.EnrollmentState == EnrollmentStatus.Pending).Select(ApprovalSubjects.From).ToList(), token);
        return new PagedResult<EnrollmentDto>(rows.Select(e => ToDto(e) with { Approval = infos.GetValueOrDefault(e.Id) }).ToList(), total, page, size);
    }

    public async Task<EnrollmentDto> GetAsync(Guid id, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: false, token);
        var infos = e.EnrollmentState == EnrollmentStatus.Pending ? await approvals.DescribeAsync([ApprovalSubjects.From(e)], token) : null;
        return ToDto(e) with { Approval = infos?.GetValueOrDefault(e.Id) };
    }

    public async Task<EnrollmentDto> EnrollAsync(EnrollRequest request, CancellationToken token)
    {
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ConsumerId, token) ?? throw new RuleException("Choose the consumer.");
        var type = await db.DiscountTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.DiscountTypeId, token) ?? throw new RuleException("Choose the discount.");
        if (!type.IsActive) throw new RuleException($"{type.Name} is not given any more.");

        var today = Today;
        var existing = await db.DiscountEnrollments.AnyAsync(e => e.ConsumerId == consumer.Id && e.DiscountTypeId == type.Id
            && (e.EnrollmentState == EnrollmentStatus.Pending || (e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo >= today)), token);
        if (existing) throw new RuleException($"{consumer.Name} is already enrolled in, or waiting for, {type.Name}.");

        var idNumber = Text.Optional(request.IdNumber, "The ID number", 50);
        if (type.RequiresIdNumber && idNumber is null) throw new RuleException($"{type.Name} needs the ID number of the person it is for.");
        await EnsureIdNotUsedAsync(type.Id, idNumber, Guid.Empty, token);

        var enrollment = new DiscountEnrollment
        {
            ConsumerId = consumer.Id, DiscountTypeId = type.Id, EnrollmentState = EnrollmentStatus.Pending, RequestedByUserId = user.UserId, RequestedBy = user.Name ?? "Unknown",
            DocumentsReceived = Join(CleanDocuments(request.DocumentsReceived)), Notes = Text.Optional(request.Notes, "The note", 500),
            IdNumber = idNumber, BeneficiaryName = Text.Optional(request.BeneficiaryName, "The beneficiary", 200), VatExempt = request.VatExempt,
        };
        db.DiscountEnrollments.Add(enrollment);
        enrollment.CreatedAt = clock.GetUtcNow().UtcDateTime;
        enrollment.Consumer = await db.Consumers.FirstAsync(c => c.Id == consumer.Id, token);
        enrollment.DiscountType = await db.DiscountTypes.FirstAsync(t => t.Id == type.Id, token);
        await approvals.StartAsync(ApprovalSubjects.From(enrollment), token);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(enrollment.Id, token);
    }

    public async Task<EnrollmentDto> SetDocumentsAsync(Guid id, DocumentsRequest request, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: true, token);
        if (e.EnrollmentState is EnrollmentStatus.Rejected or EnrollmentStatus.Revoked) throw new RuleException("This enrollment is closed. Start a new one.");
        e.DocumentsReceived = Join(CleanDocuments(request.Documents));
        await uow.CommitChangesAsync("", token);
        return ToDto(e);
    }

    public async Task<EnrollmentDto> SetDetailsAsync(Guid id, DetailsRequest request, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: true, token);
        if (e.EnrollmentState != EnrollmentStatus.Pending) throw new RuleException("The ID details can only be changed while the enrollment is pending.");
        var idNumber = Text.Optional(request.IdNumber, "The ID number", 50);
        if (e.DiscountType.RequiresIdNumber && idNumber is null) throw new RuleException($"{e.DiscountType.Name} needs the ID number of the person it is for.");
        await EnsureIdNotUsedAsync(e.DiscountTypeId, idNumber, e.Id, token);
        e.IdNumber = idNumber;
        e.BeneficiaryName = Text.Optional(request.BeneficiaryName, "The beneficiary", 200);
        e.VatExempt = request.VatExempt;
        await uow.CommitChangesAsync("", token);
        return ToDto(e);
    }

    public async Task<EnrollmentDto> ApproveAsync(Guid id, ApproveRequest request, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: true, token);
        if (e.EnrollmentState != EnrollmentStatus.Pending) throw new RuleException("Only a pending enrollment can be approved.");
        RequireDocuments(e);

        var (from, to) = Term(e.DiscountType, request.ValidFrom, request.ValidTo, Today);

        var result = await approvals.ApproveAsync(ApprovalSubjects.From(e), request.Note, token);
        if (!result.Final)
        {
            await uow.CommitChangesAsync("", token);
            return await GetAsync(id, token);
        }

        e.ValidFrom = from; e.ValidTo = to;
        Decide(e, EnrollmentStatus.Approved, null);
        await uow.CommitChangesAsync("", token);
        return ToDto(e);
    }

    public async Task<EnrollmentDto> RejectAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: true, token);
        if (e.EnrollmentState != EnrollmentStatus.Pending) throw new RuleException("Only a pending enrollment can be rejected.");
        var reason = Text.Required(request.Reason, "The reason", 500);
        await approvals.DeclineAsync(ApprovalSubjects.From(e), reason, token);
        Decide(e, EnrollmentStatus.Rejected, reason);
        await uow.CommitChangesAsync("", token);
        return ToDto(e);
    }

    public async Task<EnrollmentDto> RevokeAsync(Guid id, DecisionRequest request, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: true, token);
        if (e.EnrollmentState != EnrollmentStatus.Approved) throw new RuleException("Only an approved enrollment can be revoked.");
        Decide(e, EnrollmentStatus.Revoked, Text.Required(request.Reason, "The reason", 500));
        await uow.CommitChangesAsync("", token);
        return ToDto(e);
    }

    /// <summary>Extends an approval to a new renewal date, once the documents are on file again.</summary>
    public async Task<EnrollmentDto> RenewAsync(Guid id, RenewRequest request, CancellationToken token)
    {
        var e = await LoadAsync(id, tracking: true, token);
        if (e.EnrollmentState != EnrollmentStatus.Approved) throw new RuleException("Only an approved enrollment can be renewed.");
        RequireDocuments(e);

        var current = e.ValidTo!.Value;
        var to = request.ValidTo ?? (current < Today ? Today : current.AddDays(1)).AddMonths(e.DiscountType.ValidityMonths).AddDays(-1);
        if (to <= current) throw new RuleException("The new renewal date must be after the current one.");
        if (current < Today) e.ValidFrom = Today; // a lapse is not covered retroactively
        e.ValidTo = to;
        Decide(e, EnrollmentStatus.Approved, null);
        await uow.CommitChangesAsync("", token);
        return ToDto(e);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    private void Decide(DiscountEnrollment e, EnrollmentStatus state, string? reason)
    {
        e.EnrollmentState = state;
        e.DecidedAt = clock.GetUtcNow().UtcDateTime;
        e.DecidedBy = user.Name ?? "Unknown";
        e.DecisionReason = reason;
    }

    /// <summary>The days an approval covers: from today, for as long as the type is valid, unless given.</summary>
    internal static (DateOnly From, DateOnly To) Term(DiscountType type, DateOnly? validFrom, DateOnly? validTo, DateOnly today)
    {
        var from = validFrom ?? today;
        var to = validTo ?? from.AddMonths(type.ValidityMonths).AddDays(-1);
        if (to < from) throw new RuleException("The renewal date can't be before the start date.");
        if (to < today) throw new RuleException("The renewal date has already passed.");
        return (from, to);
    }

    private static void RequireDocuments(DiscountEnrollment e)
    {
        var missing = Missing(e);
        if (missing.Count > 0) throw new RuleException($"These documents are not on file yet: {string.Join(", ", missing)}.");
        if (e.DiscountType.RequiresIdNumber && e.IdNumber is null) throw new RuleException($"{e.DiscountType.Name} needs the ID number of the person it is for. Add it first.");
    }

    /// <summary>An ID belongs to one person: it can't back two live enrollments of the same discount, on this account or another.</summary>
    private async Task EnsureIdNotUsedAsync(Guid typeId, string? idNumber, Guid exceptEnrollmentId, CancellationToken token)
    {
        if (idNumber is null) return;
        var today = Today;
        var other = await db.DiscountEnrollments.AsNoTracking().Include(e => e.Consumer)
            .Where(e => e.DiscountTypeId == typeId && e.Id != exceptEnrollmentId && e.IdNumber == idNumber
                && (e.EnrollmentState == EnrollmentStatus.Pending || (e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo >= today)))
            .FirstOrDefaultAsync(token);
        if (other is not null) throw new RuleException($"ID {idNumber} is already used for this discount on {other.Consumer.Name} ({other.Consumer.AccountNo}).");
    }

    private async Task<DiscountEnrollment> LoadAsync(Guid id, bool tracking, CancellationToken token)
    {
        var q = db.DiscountEnrollments.Include(e => e.Consumer).Include(e => e.DiscountType).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(e => e.Id == id, token) ?? throw new NotFoundException("The enrollment");
    }

    internal static List<string> Lines(string? text) => string.IsNullOrWhiteSpace(text) ? [] : text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    internal static string? Join(IReadOnlyCollection<string> lines) => lines.Count == 0 ? null : string.Join('\n', lines);

    internal static List<string> CleanDocuments(IReadOnlyList<string>? documents)
    {
        var list = (documents ?? []).Select(d => d?.Trim() ?? "").Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count > 10) throw new RuleException("At most 10 documents.");
        if (list.Any(d => d.Length > 100)) throw new RuleException("A document's name can be at most 100 characters.");
        return list;
    }

    private static List<string> Missing(DiscountEnrollment e)
    {
        return Missing(e.DiscountType, Lines(e.DocumentsReceived));
    }

    internal static List<string> Missing(DiscountType type, IReadOnlyCollection<string> have) =>
        Lines(type.RequiredDocuments).Where(r => !have.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();

    private static DiscountTypeDto ToDto(DiscountType t) =>
        new(t.Id, t.Code, t.Name, t.Method.ToString(), t.Value, t.MaxConsumption, Lines(t.RequiredDocuments), t.ValidityMonths, t.IsActive,
            t.AppliesTo.ToString(), t.SortOrder, t.CanStack, t.MaxAmountPerBill, t.LabelTemplate, t.EffectiveFrom, t.EffectiveTo, t.LegalBasis, t.RequiresIdNumber,
            t.ConsumptionRule.ToString(), t.Waivers.Select(w => w.SurchargeId).ToList(), t.ExemptsVat);

    private EnrollmentDto ToDto(DiscountEnrollment e)
    {
        var today = Today;
        var expired = e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo < today;
        var status = expired ? "Expired" : e.EnrollmentState.ToString();
        int? daysLeft = e.EnrollmentState == EnrollmentStatus.Approved && e.ValidTo is { } to ? to.DayNumber - today.DayNumber : null;
        var endsSoon = daysLeft is >= 0 && daysLeft <= DiscountBook.ExpiryWarningDays;
        return new EnrollmentDto(
            e.Id, e.ConsumerId, e.Consumer.AccountNo, e.Consumer.Name, e.DiscountTypeId, e.DiscountType.Name, status,
            Lines(e.DiscountType.RequiredDocuments), Lines(e.DocumentsReceived), Missing(e), e.ValidFrom, e.ValidTo, daysLeft, endsSoon,
            e.Notes, e.RequestedBy, e.DecidedAt, e.DecidedBy, e.DecisionReason, Approval: null, IdNumber: e.IdNumber, BeneficiaryName: e.BeneficiaryName,
            VatExempt: e.VatExempt, NoVat: e.VatExempt ?? e.DiscountType.ExemptsVat);
    }
}
