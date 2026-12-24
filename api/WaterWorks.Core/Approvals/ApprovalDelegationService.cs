using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Approvals;

public sealed record DelegationDto(Guid Id, Guid FromUserId, string FromName, Guid ToUserId, string ToName, DateOnly StartDate, DateOnly EndDate, bool Active, bool CanRemove);

/// <summary><see cref="FromUserId"/> empty: the caller's own approvals.</summary>
public sealed record DelegationRequest(Guid? FromUserId, Guid ToUserId, DateOnly StartDate, DateOnly EndDate);

public interface IApprovalDelegationService
{
    /// <summary>The caller's own delegations, both ways; every one when <paramref name="manageAll"/>.</summary>
    Task<IReadOnlyList<DelegationDto>> GetAsync(bool manageAll, CancellationToken token);
    Task<DelegationDto> CreateAsync(DelegationRequest request, bool manageAll, CancellationToken token);
    Task DeleteAsync(Guid id, bool manageAll, CancellationToken token);
}

public sealed class ApprovalDelegationService(IUnitOfWorkService uow, IMemberDirectory directory, ICurrentUser user, TimeProvider clock) : IApprovalDelegationService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<DelegationDto>> GetAsync(bool manageAll, CancellationToken token)
    {
        var me = user.UserId;
        var rows = await db.ApprovalDelegations.AsNoTracking().Where(d => manageAll || d.FromUserId == me || d.ToUserId == me)
            .OrderByDescending(d => d.StartDate).ToListAsync(token);
        return rows.Select(d => ToDto(d, manageAll)).ToList();
    }

    public async Task<DelegationDto> CreateAsync(DelegationRequest request, bool manageAll, CancellationToken token)
    {
        var me = user.UserId ?? throw new RuleException("Sign in to delegate.");
        var fromId = request.FromUserId ?? me;
        if (fromId != me && !manageAll) throw new RuleException("You can only delegate your own approvals.");
        if (fromId == request.ToUserId) throw new RuleException("Choose someone else to delegate to.");
        if (request.EndDate < request.StartDate) throw new RuleException("The end date can't be before the start date.");
        if (request.EndDate < LocalClock.Today(clock)) throw new RuleException("The end date has already passed.");

        var members = await directory.GetAsync(token);
        var from = members.FirstOrDefault(m => m.UserId == fromId) ?? throw new RuleException("Choose whose approvals are delegated.");
        var to = members.FirstOrDefault(m => m.UserId == request.ToUserId) ?? throw new RuleException("Choose who to delegate to.");
        if (!ApprovalTypes.All.Any(t => from.Can(t.ApprovePermission) && to.Can(t.ApprovePermission)))
            throw new RuleException($"{to.Name} is not allowed to approve anything {from.Name} approves.");
        if (await db.ApprovalDelegations.AnyAsync(d => d.FromUserId == fromId && d.ToUserId == request.ToUserId && d.StartDate <= request.EndDate && d.EndDate >= request.StartDate, token))
            throw new RuleException("There is already a delegation to that person for those days.");

        var delegation = new ApprovalDelegation
        {
            Id = Guid.CreateVersion7(), FromUserId = fromId, FromName = from.Name, ToUserId = to.UserId, ToName = to.Name, StartDate = request.StartDate, EndDate = request.EndDate,
        };
        db.ApprovalDelegations.Add(delegation);
        await uow.CommitChangesAsync("", token);
        return ToDto(delegation, manageAll);
    }

    public async Task DeleteAsync(Guid id, bool manageAll, CancellationToken token)
    {
        var delegation = await db.ApprovalDelegations.FirstOrDefaultAsync(d => d.Id == id, token) ?? throw new NotFoundException("The delegation");
        if (!manageAll && delegation.FromUserId != user.UserId) throw new RuleException("Only the person who delegated can remove it.");
        db.ApprovalDelegations.Remove(delegation);
        await uow.CommitChangesAsync("", token);
    }

    private DelegationDto ToDto(ApprovalDelegation d, bool manageAll)
    {
        var today = LocalClock.Today(clock);
        return new(d.Id, d.FromUserId, d.FromName, d.ToUserId, d.ToName, d.StartDate, d.EndDate, d.StartDate <= today && d.EndDate >= today, manageAll || d.FromUserId == user.UserId);
    }
}
