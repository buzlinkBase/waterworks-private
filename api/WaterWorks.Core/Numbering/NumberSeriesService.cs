using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Numbering;

public interface INumberSeriesService
{
    /// <summary>
    /// The next number of a series, formatted (prefix + zero-padded number). It only advances the counter on
    /// the context: the caller saves it together with whatever uses the number, so a number is used or not
    /// advanced at all. Two requests taking the same number collide on the series' concurrency stamp and the
    /// later one fails to save (see <see cref="ConcurrencyMessage"/>).
    /// </summary>
    Task<string> NextAsync(string code, CancellationToken token);

    /// <summary>The next <paramref name="count"/> numbers, in order, for documents that are saved together.</summary>
    Task<IReadOnlyList<string>> NextManyAsync(string code, int count, CancellationToken token);
}

public sealed class NumberSeriesService(IUnitOfWorkService uow) : INumberSeriesService
{
    private readonly WaterWorksContext db = uow.Context;

    public const string ConcurrencyMessage = "Someone else took the next number at the same moment. Please try again.";

    public async Task<string> NextAsync(string code, CancellationToken token) => (await NextManyAsync(code, 1, token))[0];

    public async Task<IReadOnlyList<string>> NextManyAsync(string code, int count, CancellationToken token)
    {
        var series = await db.NumberSeries.FirstOrDefaultAsync(x => x.Code == code, token) ?? await CreateKnownAsync(code, token)
            ?? throw new RuleException($"The number series '{code}' is not set up for this location. Set up the location first.");

        var first = series.NextNumber;
        series.NextNumber = first + count;
        series.ConcurrencyStamp = Guid.NewGuid();
        return Enumerable.Range(0, count).Select(i => series.Prefix + (first + i).ToString().PadLeft(series.Padding, '0')).ToList();
    }

    /// <summary>A series that a later release added: the location gets it the first time it is needed, without a new setup.</summary>
    private async Task<NumberSeries?> CreateKnownAsync(string code, CancellationToken token)
    {
        if (!await db.LocationProfiles.AnyAsync(token)) return null; // a location that was never set up still has to be set up
        var known = SeedDefaults.NumberSeries.FirstOrDefault(s => s.Code == code);
        if (known.Code is null) return null;
        var series = new NumberSeries { Code = known.Code, Name = known.Name, Prefix = known.Prefix, Padding = known.Padding };
        db.NumberSeries.Add(series);
        return series;
    }
}
