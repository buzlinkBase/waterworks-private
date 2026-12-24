using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Charges;

public interface IChargePresetService
{
    Task<ChargePresets> ListAsync(CancellationToken token);
    Task<ChargePresets> SaveAsync(Guid? id, ChargePresetRequest request, CancellationToken token);
    Task<ChargePresets> DeleteAsync(Guid id, CancellationToken token);
}

/// <summary>
/// The location's own list of starting points for charges. A new location gets the release's examples once; from
/// then on the list is its data: add, change, remove. The values must pass the same checks as a saved charge, so
/// a preset can never fill a form with something that can't be saved.
/// </summary>
public sealed class ChargePresetService(IUnitOfWorkService uow) : IChargePresetService
{
    private readonly WaterWorksContext db = uow.Context;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private const int MaxPresets = 100;

    public async Task<ChargePresets> ListAsync(CancellationToken token)
    {
        await SeedAsync(token);
        var rows = await db.ChargePresets.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.Title).ToListAsync(token);
        return new(
            Of<PenaltyRequest>(rows, ChargeKind.Penalty),
            Of<DiscountTypeRequest>(rows, ChargeKind.Discount),
            Of<SurchargeRequest>(rows, ChargeKind.Surcharge));
    }

    private static IReadOnlyList<Preset<T>> Of<T>(List<ChargePreset> rows, ChargeKind kind) where T : class =>
        rows.Where(r => r.Kind == kind)
            .Select(r => (Row: r, Values: TryRead<T>(r.Values)))
            .Where(x => x.Values is not null)
            .Select(x => new Preset<T>(x.Row.Id, x.Row.Title, x.Row.Description ?? string.Empty, x.Values!, x.Row.SortOrder))
            .ToList();

    private static T? TryRead<T>(string json) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(json, Json); }
        catch (JsonException) { return null; }
    }

    public async Task<ChargePresets> SaveAsync(Guid? id, ChargePresetRequest request, CancellationToken token)
    {
        var title = Text.Required(request.Title, "The title", 100);
        var description = Text.Optional(request.Description, "The description", 300);
        var values = Validate(request.Kind, request.Values);

        ChargePreset preset;
        if (id is null)
        {
            if (await db.ChargePresets.CountAsync(token) >= MaxPresets) throw new RuleException($"A location can keep up to {MaxPresets} presets. Remove one first.");
            preset = new ChargePreset { Id = Guid.CreateVersion7(), Kind = request.Kind };
            db.ChargePresets.Add(preset);
        }
        else
        {
            preset = await db.ChargePresets.FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The preset");
            if (preset.Kind != request.Kind) throw new RuleException("A preset can't change what kind of charge it is.");
        }
        if (await db.ChargePresets.AnyAsync(p => p.Kind == request.Kind && p.Title == title && p.Id != preset.Id, token)) throw new RuleException($"There is already a preset titled {title}.");

        preset.Title = title; preset.Description = description; preset.Values = values; preset.SortOrder = request.SortOrder;
        await uow.CommitChangesAsync("", token);
        return await ListAsync(token);
    }

    public async Task<ChargePresets> DeleteAsync(Guid id, CancellationToken token)
    {
        var preset = await db.ChargePresets.FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The preset");
        db.ChargePresets.Remove(preset);
        await uow.CommitChangesAsync("", token);
        return await ListAsync(token);
    }

    /// <summary>Reads the values as the kind's request and applies the charge's own checks. Returns them in the stored shape.</summary>
    internal static string Validate(ChargeKind kind, JsonElement values)
    {
        try
        {
            switch (kind)
            {
                case ChargeKind.Penalty: PenaltyService.Check(values.Deserialize<PenaltyRequest>(Json) ?? throw Missing()); break;
                case ChargeKind.Discount: DiscountService.Check(values.Deserialize<DiscountTypeRequest>(Json) ?? throw Missing()); break;
                default: SurchargeService.Check(values.Deserialize<SurchargeRequest>(Json) ?? throw Missing()); break;
            }
        }
        catch (JsonException) { throw new RuleException("The preset's values aren't in the form the charge needs."); }
        return values.GetRawText();
    }

    private static RuleException Missing() => new("Give the preset some values.");

    /// <summary>
    /// Gives a location the release's examples: all of them the first time, and later only those added since (a
    /// version is kept in a setting). A starter whose title is already there is left alone, and a location that
    /// removed everything isn't given the old ones again.
    /// </summary>
    private async Task SeedAsync(CancellationToken token)
    {
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == SettingKeys.ChargePresetsSeeded, token);
        // "true" is what version 1 stored.
        var have = setting is null ? 0 : int.TryParse(setting.Value, out var v) ? v : 1;
        if (have >= ChargePresetCatalog.Version) return;

        var existing = await db.ChargePresets.ToListAsync(token);
        foreach (var old in ChargePresetCatalog.Retired)
            foreach (var preset in existing.Where(p => IsUnedited(p, old)).ToList())
            {
                db.ChargePresets.Remove(preset);
                existing.Remove(preset);
            }
        foreach (var old in ChargePresetCatalog.Changed)
            foreach (var preset in existing.Where(p => IsUnedited(p, old)))
            {
                var now = ChargePresetCatalog.Starters.Single(s => s.Kind == old.Kind && s.Title == old.Title);
                preset.Description = now.Description;
                preset.Values = JsonSerializer.Serialize(now.Values, Json);
            }

        var order = existing.Count == 0 ? 0 : existing.Max(p => p.SortOrder) + 1;
        foreach (var s in ChargePresetCatalog.Starters.Where(s => s.Since > have && !existing.Any(p => p.Kind == s.Kind && p.Title == s.Title)))
            db.ChargePresets.Add(new ChargePreset { Id = Guid.CreateVersion7(), Kind = s.Kind, Title = s.Title, Description = s.Description, Values = JsonSerializer.Serialize(s.Values, Json), SortOrder = order++ });

        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = SettingKeys.ChargePresetsSeeded, Value = ChargePresetCatalog.Version.ToString(), Description = "The version of the starting charge presets this location has been given." });
        else setting.Value = ChargePresetCatalog.Version.ToString();
        await uow.CommitChangesAsync("", token);
    }

    // Read and written again before comparing, so a preset stored before a field existed still equals the starter it came from.
    private static bool IsUnedited(ChargePreset preset, ChargePresetCatalog.Old old)
    {
        if (preset.Kind != old.Kind || preset.Title != old.Title || preset.Description != old.Description) return false;
        if (old.Values is null) return true;
        try { return JsonSerializer.Serialize(JsonSerializer.Deserialize(preset.Values, old.Values.GetType(), Json), old.Values.GetType(), Json) == JsonSerializer.Serialize(old.Values, old.Values.GetType(), Json); }
        catch (JsonException) { return false; }
    }
}
