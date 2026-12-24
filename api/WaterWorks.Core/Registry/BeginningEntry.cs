using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Numbering;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

/// <summary>
/// What a consumer already being served brings into the system: the meter with its last reading, and the
/// unpaid (or advance) balance. Shared by the new-consumer form and the import, so both save the same thing.
/// </summary>
public static class BeginningEntry
{
    /// <summary>
    /// The next account number nobody holds. Numbers typed in or imported do not advance the series, so the
    /// taken ones are stepped over; <paramref name="reserved"/> are those about to be saved.
    /// </summary>
    public static async Task<string> NextAccountNoAsync(WaterWorksContext db, INumberSeriesService numbers, IReadOnlySet<string>? reserved, CancellationToken token)
    {
        while (true)
        {
            var number = await numbers.NextAsync(NumberSeriesCodes.Account, token);
            if (reserved?.Contains(number) != true && !await db.Consumers.AnyAsync(c => c.AccountNo == number, token)) return number;
        }
    }

    /// <summary>
    /// The meter on its consumer. The last reading becomes the assignment's initial reading, which the first
    /// reading taken here starts from. On a closed account the meter is already off.
    /// </summary>
    public static (Meter Meter, MeterAssignment Assignment) NewMeter(
        Guid consumerId, ConsumerStatus state, string meterNo, Guid? brandId, string? size, decimal lastReading, DateOnly readOn)
    {
        var closed = state == ConsumerStatus.Closed;
        var meter = new Meter
        {
            Id = Guid.CreateVersion7(), MeterNo = meterNo, BrandId = brandId, Size = size,
            MeterState = closed ? MeterStatus.Removed : MeterStatus.Installed,
        };
        var assignment = new MeterAssignment
        {
            ConsumerId = consumerId, MeterId = meter.Id, FromDate = readOn, InitialReading = lastReading,
            ToDate = closed ? readOn : null, FinalReading = closed ? lastReading : null,
        };
        return (meter, assignment);
    }

    /// <summary>Positive: the consumer owes it. Negative: the consumer is in credit.</summary>
    public static LedgerEntry OpeningBalance(Guid consumerId, DateOnly asOf, decimal amount, string description = "Opening balance") => new()
    {
        ConsumerId = consumerId, EntryDate = asOf, Kind = LedgerEntryKind.Opening, Description = description,
        Debit = amount > 0 ? amount : 0, Credit = amount < 0 ? -amount : 0,
    };
}
