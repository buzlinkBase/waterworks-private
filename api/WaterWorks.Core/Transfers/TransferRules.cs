using System.Globalization;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Transfers;

/// <summary>When a step is taken.</summary>
public enum TransferStep { Always, NewSiteOnly, Never }

/// <summary>What must be paid before a connection is moved.</summary>
public enum UnpaidRule { Everything, OverdueOnly, Nothing }

/// <summary>How a location moves connections. Every water works has its own way, so each choice is a setting.</summary>
/// <param name="Unpaid">Which unpaid balance stops the move. The transfer's own charges follow <paramref name="PayChargesFirst"/>.</param>
/// <param name="AllowException">A transfer may be asked for with a balance unpaid, with a reason the approver decides on.</param>
/// <param name="PayChargesFirst">The transfer's charges are paid before the move. Off: they are collected with the next bill.</param>
/// <param name="AllowDisconnected">A disconnected consumer may move too. They stay disconnected.</param>
/// <param name="ChargeUsageAtMove">The water used at the old place is charged at the move even when the same meter moves. It always is when the meter changes.</param>
/// <param name="Documents">What the consumer brings.</param>
/// <param name="DocumentsRequired">All of them must be on file before the transfer is cleared.</param>
public sealed record TransferRulesDto(
    TransferStep Inspection, TransferStep Approval, UnpaidRule Unpaid, bool AllowException, bool PayChargesFirst, decimal RelocationFee, decimal TransferFee,
    bool AllowDisconnected, bool ChargeUsageAtMove, IReadOnlyList<string> Documents, bool DocumentsRequired)
{
    public decimal FeeOf(TransferKind kind) => kind == TransferKind.Relocation ? RelocationFee : TransferFee;
    public static bool Applies(TransferStep step, TransferKind kind) => step == TransferStep.Always || (step == TransferStep.NewSiteOnly && kind == TransferKind.NewSite);
}

public static class TransferRules
{
    /// <summary>What most water districts do. A location that never opened the settings works by these.</summary>
    public static readonly TransferRulesDto Default = new(
        TransferStep.Always, TransferStep.Always, UnpaidRule.Everything, AllowException: true, PayChargesFirst: true, RelocationFee: 0m, TransferFee: 0m,
        AllowDisconnected: false, ChargeUsageAtMove: false,
        ["Valid ID", "Proof of ownership, or the owner's written consent", "Barangay clearance"], DocumentsRequired: false);

    private const string Prefix = "transfers.";
    private const int DocumentsLength = 500;

    public static async Task<TransferRulesDto> ReadAsync(WaterWorksContext db, CancellationToken token)
    {
        var values = await db.LocationSettings.AsNoTracking().Where(s => s.Key.StartsWith(Prefix)).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        T Pick<T>(string key, T fallback) where T : struct, Enum => Enum.TryParse<T>(values.GetValueOrDefault(key), out var v) && Enum.IsDefined(v) ? v : fallback;
        bool Yes(string key, bool fallback) => values.TryGetValue(key, out var v) ? v == "true" : fallback;
        decimal Money(string key) => decimal.TryParse(values.GetValueOrDefault(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? Math.Max(0, v) : 0m;
        return new TransferRulesDto(
            Pick(SettingKeys.TransferInspection, Default.Inspection), Pick(SettingKeys.TransferApproval, Default.Approval), Pick(SettingKeys.TransferUnpaid, Default.Unpaid),
            Yes(SettingKeys.TransferAllowException, Default.AllowException), Yes(SettingKeys.TransferPayFirst, Default.PayChargesFirst),
            Money(SettingKeys.TransferRelocationFee), Money(SettingKeys.TransferFee),
            Yes(SettingKeys.TransferAllowDisconnected, Default.AllowDisconnected), Yes(SettingKeys.TransferChargeUsage, Default.ChargeUsageAtMove),
            values.TryGetValue(SettingKeys.TransferDocuments, out var list) ? Lines(list) : Default.Documents, Yes(SettingKeys.TransferDocumentsRequired, Default.DocumentsRequired));
    }

    /// <summary>Checks the rules and writes them. The caller saves.</summary>
    public static async Task WriteAsync(WaterWorksContext db, TransferRulesDto r, CancellationToken token)
    {
        if (!Enum.IsDefined(r.Inspection) || !Enum.IsDefined(r.Approval)) throw new RuleException("Choose when transfers are inspected and approved.");
        if (!Enum.IsDefined(r.Unpaid)) throw new RuleException("Choose what must be paid before a move.");
        foreach (var (fee, label) in new[] { (r.RelocationFee, "The relocation fee"), (r.TransferFee, "The transfer fee") })
            if (fee < 0 || decimal.Round(fee, 2) != fee) throw new RuleException($"{label} must be 0 or more, with at most two decimals.");
        var documents = string.Join('\n', Lines(string.Join('\n', r.Documents ?? [])));
        if (documents.Length > DocumentsLength) throw new RuleException($"The documents can be at most {DocumentsLength} characters in all.");
        if (r.DocumentsRequired && documents.Length == 0) throw new RuleException("List the documents first, or don't require them.");

        static string Flag(bool value) => value ? "true" : "false";
        (string Key, string Value, string Description)[] rows =
        [
            (SettingKeys.TransferInspection, r.Inspection.ToString(), "When the new place is inspected before a connection is transferred: Always, NewSiteOnly or Never."),
            (SettingKeys.TransferApproval, r.Approval.ToString(), "When a transfer needs approval: Always, NewSiteOnly or Never."),
            (SettingKeys.TransferUnpaid, r.Unpaid.ToString(), "What must be paid before a connection is moved: Everything, OverdueOnly or Nothing."),
            (SettingKeys.TransferAllowException, Flag(r.AllowException), "A transfer may be asked for with a balance unpaid, with a reason the approver decides on."),
            (SettingKeys.TransferPayFirst, Flag(r.PayChargesFirst), "The transfer's charges must be paid before the move."),
            (SettingKeys.TransferRelocationFee, r.RelocationFee.ToString(CultureInfo.InvariantCulture), "The fee for moving a meter within the same property. 0 = none."),
            (SettingKeys.TransferFee, r.TransferFee.ToString(CultureInfo.InvariantCulture), "The fee for moving a connection to another address. 0 = none."),
            (SettingKeys.TransferAllowDisconnected, Flag(r.AllowDisconnected), "A disconnected consumer may transfer. They stay disconnected."),
            (SettingKeys.TransferChargeUsage, Flag(r.ChargeUsageAtMove), "The water used at the old place is charged at the move even when the same meter moves."),
            (SettingKeys.TransferDocuments, documents, "The documents a consumer brings for a transfer, one a line."),
            (SettingKeys.TransferDocumentsRequired, Flag(r.DocumentsRequired), "Every document must be on file before a transfer is cleared."),
        ];
        var have = await db.LocationSettings.Where(s => s.Key.StartsWith(Prefix)).ToDictionaryAsync(s => s.Key, token);
        foreach (var (key, value, description) in rows)
            if (have.TryGetValue(key, out var setting)) setting.Value = value;
            else db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = description });
    }

    internal static IReadOnlyList<string> Lines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
