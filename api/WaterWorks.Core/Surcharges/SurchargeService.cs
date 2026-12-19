using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Surcharges;

public sealed record SurchargeDto(Guid Id, string Name, decimal Amount, Guid? ClassificationId, string? ClassificationName, bool IsActive);
public sealed record SurchargeRequest(string? Name, decimal Amount, Guid? ClassificationId, bool IsActive);

public interface ISurchargeService
{
    Task<IReadOnlyList<SurchargeDto>> ListAsync(CancellationToken token);
    Task<SurchargeDto> SaveAsync(Guid? id, SurchargeRequest request, CancellationToken token);
}

public sealed class SurchargeService(WaterWorksContext db) : ISurchargeService
{
    public async Task<IReadOnlyList<SurchargeDto>> ListAsync(CancellationToken token) =>
        await db.Surcharges.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new SurchargeDto(s.Id, s.Name, s.Amount, s.ClassificationId, s.Classification == null ? null : s.Classification.Name, s.IsActive)).ToListAsync(token);

    public async Task<SurchargeDto> SaveAsync(Guid? id, SurchargeRequest request, CancellationToken token)
    {
        var name = Text.Required(request.Name, "The name", 100);
        if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
        if (request.ClassificationId is { } k && !await db.Classifications.AnyAsync(c => c.Id == k, token)) throw new RuleException("That classification doesn't exist.");

        var isNew = id is null;
        var s = isNew ? new Surcharge { Id = Guid.CreateVersion7() }
            : await db.Surcharges.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The surcharge");
        if (await db.Surcharges.AnyAsync(x => x.Name == name && x.Id != s.Id, token)) throw new RuleException($"There is already a surcharge named {name}.");
        if (isNew) db.Surcharges.Add(s);
        s.Name = name; s.Amount = request.Amount; s.ClassificationId = request.ClassificationId; s.IsActive = request.IsActive;
        await db.SaveChangesAsync(token);
        return (await ListAsync(token)).First(x => x.Id == s.Id);
    }
}

/// <summary>The active surcharges, read once for a bill run.</summary>
public sealed class SurchargeBook(IReadOnlyList<Surcharge> all)
{
    public static async Task<SurchargeBook> LoadAsync(WaterWorksContext db, CancellationToken token) =>
        new(await db.Surcharges.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(token));

    public IReadOnlyList<SurchargeInput> For(Guid classificationId) =>
        all.Where(s => s.ClassificationId is null || s.ClassificationId == classificationId).Select(s => new SurchargeInput(s.Name, s.Amount)).ToList();
}
