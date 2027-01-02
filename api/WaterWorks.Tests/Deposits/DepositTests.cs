using WaterWorks.Core.Applications;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Deposits;

/// <summary>A connection fee of 1,500 and a deposit of 500, from the approval to the closing of the account.</summary>
public class DepositTests
{
    private static readonly Guid Clerk = Guid.Parse("99999999-1111-1111-1111-111111111111"), Manager = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");

    private static async Task<(Location L, ApplicationDto App, DepositService Deposits)> ApprovedAsync()
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        await l.AddFeeAsync("CONN", "Connection fee", 1500m);
        await l.AddFeeAsync("DEP", "Meter deposit", 500m, true);
        var app = await l.Applications.ApplyAsync(new ApplyRequest("Maria Santos", null, null, null, (await l.ResidentialAsync()).Id, route.Id, null, null), default);
        await l.Applications.InspectAsync(app.Id, new InspectRequest(true, "Ready", null, null, null), default);
        l.User.UserId = Manager;
        app = await l.Applications.ApproveAsync(app.Id, default);
        return (l, app, new DepositService(l.Uow, l.Time));
    }

    private static async Task PayAsync(Location l, ApplicationDto app, decimal amount)
    {
        l.User.UserId = Clerk;
        var cash = (await l.Cashiering.GetChannelsAsync(default)).Single(x => x.Code == "CASH");
        if (await l.Cashiering.GetMySessionAsync(default) is null) await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(app.ConsumerId!.Value, cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    private static async Task ActivateAsync(Location l, ApplicationDto app)
    {
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, null, null), default);
        await l.Applications.InstallAsync(app.Id, new InstallRequest(meter.Id, null, 0m), default);
        await l.Applications.ActivateAsync(app.Id, default);
    }

    private static async Task WaiveAsync(Location l, ApplicationDto app, params string[] fees)
    {
        await l.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest(app.Fees.Where(f => fees.Contains(f.Description)).Select(f => f.Id).ToList(), "Indigent"), default);
        l.User.UserId = Clerk;
        await l.Adjustments.ApproveAsync(l.Db.Adjustments.Single().Id, default);
    }

    [Fact]
    public async Task ADeposit_IsNotPaid_ThenHeld_ThenReturnedWhenTheAccountCloses()
    {
        var (l, app, deposits) = await ApprovedAsync();
        await using var _ = l;

        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalHeld == 0 && r.TotalNotPaid == 500 && r.Rows.Single().Status == "NotPaid");
        await PayAsync(l, app, 1700m);
        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalHeld == 200 && r.TotalNotPaid == 300 && r.Rows.Single().Status == "NotPaid");
        await PayAsync(l, app, 300m);
        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalHeld == 500 && r.TotalNotPaid == 0 && r.Rows.Single().Status == "Held");
        await ActivateAsync(l, app);
        (await deposits.GetAsync(default)).TotalHeld.Should().Be(500);

        await l.Consumers.AddOpeningBalanceAsync(app.ConsumerId!.Value, new OpeningBalanceRequest(new DateOnly(2026, 12, 18), 320m, null), default);
        await l.Closures.CloseAsync(app.ConsumerId.Value, new CloseAccountRequest("Moved away", null, 0m, false), default);

        var after = await deposits.GetAsync(default);
        after.TotalHeld.Should().Be(0);
        after.Rows.Single().Should().Match<DepositRow>(r => r.Status == "Returned" && r.Applied == 320 && r.Refunded == 180 && r.Description == "Meter deposit");
        (await deposits.ExportAsync(default)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task MoneyPaidInAdvance_IsListedApartFromTheDeposit_UntilAChargeUsesIt()
    {
        var (l, app, deposits) = await ApprovedAsync();
        await using var _ = l;
        await PayAsync(l, app, 1700m);
        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalAdvance == 0 && r.Advances.Count == 0);

        await PayAsync(l, app, 1100m); // 300 finishes the deposit, 800 is left over
        var report = await deposits.GetAsync(default);
        report.Should().Match<DepositReport>(r => r.TotalHeld == 500 && r.TotalAdvance == 800);
        report.Advances.Single().Should().Match<AdvanceRow>(a => a.ConsumerId == app.ConsumerId && a.ConsumerName == "Maria Santos" && a.Held == 800 && a.LastPaidOn != null && a.LastReceiptNo != null);
        (await deposits.ExportAdvancesAsync(default)).Should().NotBeEmpty();

        await l.Consumers.AddOpeningBalanceAsync(app.ConsumerId!.Value, new OpeningBalanceRequest(new DateOnly(2026, 12, 18), 320m, null), default);
        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalHeld == 500 && r.TotalAdvance == 480 && r.Advances.Single().Held == 480);
        l.Db.LedgerEntries.Add(new LedgerEntry { Id = Guid.CreateVersion7(), ConsumerId = app.ConsumerId.Value, EntryDate = new DateOnly(2026, 12, 18), Kind = LedgerEntryKind.Bill, Description = "Bill", Debit = 480m });
        await l.Db.SaveChangesAsync();
        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalHeld == 500 && r.TotalAdvance == 0 && r.Advances.Count == 0);
    }

    [Fact]
    public async Task AWaivedDeposit_IsNotHeld_AndClosingTheAccountGivesNothingBack()
    {
        var (l, app, deposits) = await ApprovedAsync();
        await using var _ = l;
        await WaiveAsync(l, app, "Connection fee", "Meter deposit");
        await ActivateAsync(l, app);

        (await deposits.GetAsync(default)).Should().Match<DepositReport>(r => r.TotalHeld == 0 && r.TotalNotPaid == 0 && r.Rows.Single().Status == "Waived" && r.Rows.Single().Waived == 500);
        (await l.Closures.PreviewAsync(app.ConsumerId!.Value, default)).Should().Match<ClosurePreview>(p => p.DepositHeld == 0 && p.DepositRefund == 0 && p.CanClose);
    }

    [Fact]
    public async Task WaivingOnlyTheFee_KeepsTheDepositThatWasPaid()
    {
        var (l, app, deposits) = await ApprovedAsync();
        await using var _ = l;
        await WaiveAsync(l, app, "Connection fee");
        await PayAsync(l, app, 500m);
        await ActivateAsync(l, app);

        (await deposits.GetAsync(default)).Rows.Single().Should().Match<DepositRow>(r => r.Status == "Held" && r.Held == 500 && r.Waived == 0);
    }
}
