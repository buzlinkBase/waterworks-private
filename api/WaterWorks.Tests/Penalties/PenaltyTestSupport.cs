using WaterWorks.Core.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Penalties;

internal static class PenaltyTestSupport
{
    /// <summary>Saves the penalty over the location's first one, or adds it when there is none: "the one rule", as the older tests think of it.</summary>
    public static async Task<PenaltyDto> SaveRuleAsync(this Location l, PenaltyRequest request) =>
        await l.Penalties.SaveAsync((await l.Penalties.ListAsync(default)).FirstOrDefault()?.Id, request, default);
}
