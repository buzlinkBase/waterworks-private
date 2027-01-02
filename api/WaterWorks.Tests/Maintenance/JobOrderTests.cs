using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Maintenance;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Disconnections;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Maintenance;

/// <summary>Now is 2026-12-18 08:00 UTC. Ana (meter M-1, installed at 100, billed up to 121) owes 378.00.</summary>
public class JobOrderTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-18T08:00:00Z");
    internal static readonly Guid Clerk = Guid.Parse("99999999-1111-1111-1111-111111111111"), Boss = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"), Tech = Guid.Parse("bbbbbbbb-3333-3333-3333-333333333333");

    internal static void Become(Location l, Guid id, string name) { l.User.UserId = id; l.User.Name = name; }
    internal static async Task<Guid> TypeAsync(Location l, string code = "SVCLEAK") => (await l.Lists.GetProblemTypesAsync(default)).Single(t => t.Code == code).Id;
    private static async Task Refuses(Func<Task> act, string message) => await act.Should().ThrowAsync<RuleException>().WithMessage(message);

    internal static async Task<JobOrderRequest> AskAsync(Location l, string code = "SVCLEAK", MaintenancePriority priority = MaintenancePriority.High, decimal cost = 0m, Guid? consumerId = null) =>
        new(await TypeAsync(l, code), JobOrderKind.Corrective, priority, "Water on the road", consumerId, Address: "Corner Rizal St", Checklist: [],
            Lines: cost > 0 ? [new JobLineRequest(null, JobLineKind.Other, null, null, "Backhoe", "day", cost, 1m)] : null);

    /// <summary>A job done by the technician and checked by the boss.</summary>
    internal static async Task<JobOrderDetail> CloseAsync(Location l, JobOrderRequest ask, FinishRequest? finish = null)
    {
        var job = await l.Jobs.CreateAsync(ask, default);
        Become(l, Tech, "tech@example.com");
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        await l.Jobs.FinishAsync(job.Job.Id, finish ?? new FinishRequest("Worn part", "Replaced it"), default);
        Become(l, Boss, "boss@example.com");
        return await l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(true, null), default);
    }

    [Fact]
    public async Task ALeak_FromTheCall_ToTheClosedJob()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var l = c.L;
        l.Directory.Members.Add(new Member(Tech, "Tony Cruz", "tech@example.com", [], [MaintenanceListService.Execute]));
        var crew = await l.Lists.SaveCrewAsync(null, new CrewRequest("Crew A", null, true, [new CrewMemberDto(null, Tech, "Tony Cruz", true, 100m)]), default);
        var pipe = await l.AddMaterialAsync("PIPE", "PVC pipe 1/2", "m", 45.50m);
        var leak = await TypeAsync(l);

        var call = await l.Requests.ReportAsync(new ReportProblemRequest(leak, RequestSource.Phone, "Leak at the meter", null, ConsumerId: c.Ana.Id), default);
        (call.RequestNumber, call.ReporterName, call.Status).Should().Be(("SR-000001", "Ana Reyes", ServiceRequestStatus.Open));
        l.Time.Advance(TimeSpan.FromHours(1));

        var type = (await l.Lists.GetProblemTypesAsync(default)).Single(t => t.Id == leak);
        var target = type.Targets.Single(t => t.Priority == MaintenancePriority.High);
        var job = await l.Jobs.CreateAsync(new JobOrderRequest(leak, JobOrderKind.Corrective, MaintenancePriority.High, "Leak at the meter", c.Ana.Id, CrewId: crew.Id, ScheduledOn: new DateOnly(2026, 12, 18), RequestIds: [call.Id],
            Lines: [new JobLineRequest(null, JobLineKind.Material, pipe.Id, null, null, null, null, 3m), new JobLineRequest(null, JobLineKind.Labor, null, Tech, "Tony Cruz", null, 100m, 2m)]), default);
        (job.Job.JobNumber, job.Job.Status, job.Job.EstimatedCost, job.Job.CrewName).Should().Be(("JO-000001", JobOrderStatus.Assigned, 336.50m, "Crew A"));
        job.Job.ReportedAt.Should().Be(Start.UtcDateTime, "the consumer has waited since the call, not since the job was made");
        job.Job.RepairDueAt.Should().Be(Start.UtcDateTime.AddHours(target.RepairHours));
        job.Tasks.Select(t => t.Description).Should().Equal(type.Checklist);
        (await l.Requests.GetAsync(call.Id, default)).Should().Match<ServiceRequestDto>(r => r.Status == ServiceRequestStatus.InProgress && r.JobNumber == "JO-000001" && r.AcknowledgedAt != null);

        Become(l, Tech, "tech@example.com");
        (await l.Jobs.SearchAsync(new JobOrderQuery(Mine: true), default)).Total.Should().Be(1, "it is the crew they are in");
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        l.Time.Advance(TimeSpan.FromHours(1));
        await l.Jobs.HoldAsync(job.Job.Id, new HoldRequest(HoldReason.Materials, "No coupling"), default);
        l.Time.Advance(TimeSpan.FromHours(3));
        job = await l.Jobs.ResumeAsync(job.Job.Id, new StepRequest(), default);
        (job.Job.HoldHours, job.Job.RepairDueAt).Should().Be((3m, Start.UtcDateTime.AddHours(target.RepairHours + 3)));
        l.Time.Advance(TimeSpan.FromHours(1));
        await Refuses(() => l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "Fixed"), default), "*checklist*");
        foreach (var t in job.Tasks) await l.Jobs.SetTaskAsync(job.Job.Id, t.Id, true, default);

        // What was planned stays next to what was used.
        var lines = job.Lines.Select(x => new JobLineRequest(x.Id, x.Kind, x.MaterialId, x.WorkerUserId, x.Description, x.Unit, 1m, x.Planned, x.Kind == JobLineKind.Material ? 2m : 2m)).Append(new JobLineRequest(null, JobLineKind.Other, null, null, "Tricycle", "trip", 50m, 0m, 1m)).ToList();
        job = await l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest(lines), default);
        (job.Job.EstimatedCost, job.Job.ActualCost).Should().Be((336.50m, 341m));
        job = await l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "Replaced the coupling", 4.5m), default);
        (job.Job.Status, job.WorkHours, job.RepairHours, job.Job.Repair, job.CanVerify).Should().Be((JobOrderStatus.Done, 2m, 6m, Timeliness.OnTime, false));
        await Refuses(() => l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(true, null), default), "*someone else*");

        Become(l, Boss, "boss@example.com");
        await Refuses(() => l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(false, " "), default), "*wrong*");
        job = await l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(false, "Still wet"), default);
        (job.Job.Status, job.Job.ReworkCount, job.Job.DoneAt).Should().Be((JobOrderStatus.InProgress, 1, null));
        Become(l, Tech, "tech@example.com");
        await l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "Tightened it"), default);
        Become(l, Boss, "boss@example.com");
        job = await l.Jobs.VerifyAsync(job.Job.Id, new VerifyRequest(true, null), default);

        job.Job.Status.Should().Be(JobOrderStatus.Closed);
        job.Events.Select(e => e.Action).Reverse().Should().Equal("Made", "Started", "Put on hold", "Resumed", "Finished", "Sent back", "Finished", "Checked and closed");
        (await l.Requests.GetAsync(call.Id, default)).Should().Match<ServiceRequestDto>(r => r.Status == ServiceRequestStatus.Resolved && r.Resolution == "JO-000001: Tightened it");
        await Refuses(() => l.Jobs.CancelAsync(job.Job.Id, new DecisionRequest("x"), default), "*finished*");
        await Refuses(() => l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest([]), default), "*finished*");
        JobOrderPdf.Render(job, new DateOnly(2026, 12, 18), new BillDocumentOptions("Town", null, null)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Approval_IsNeededFromTheSetEstimate_NeverByWhoAsked_AndAgainWhenTheCostGoesUp()
    {
        await using var l = await Location.CreateAsync();
        (await l.Jobs.CreateAsync(await AskAsync(l, cost: 4999.99m), default)).Job.Status.Should().Be(JobOrderStatus.Ready);
        var job = await l.Jobs.CreateAsync(await AskAsync(l, cost: 5000m), default);
        var id = job.Job.Id;
        job.Job.Status.Should().Be(JobOrderStatus.ForApproval);
        await Refuses(() => l.Jobs.StartAsync(id, new StepRequest(), default), "*waiting for approval*");
        await Refuses(() => l.Jobs.ApproveAsync(id, default), "*");

        Become(l, Boss, "boss@example.com");
        (await l.Approvals.GetInboxAsync(false, default)).Items.Should().ContainSingle().Which.Amount.Should().Be(5000m);
        (await l.Jobs.ApproveAsync(id, default)).Job.Status.Should().Be(JobOrderStatus.Ready);

        Become(l, Clerk, "clerk@example.com");
        JobLinesRequest Cost(decimal amount) => new([new JobLineRequest(null, JobLineKind.Other, null, null, "Backhoe", "day", amount, 1m)]);
        (await l.Jobs.SaveLinesAsync(id, Cost(4000m), default)).Job.Status.Should().Be(JobOrderStatus.Ready);
        (await l.Jobs.SaveLinesAsync(id, Cost(5000m), default)).Job.Status.Should().Be(JobOrderStatus.Ready, "that much was approved");
        (await l.Jobs.SaveLinesAsync(id, Cost(6000m), default)).Job.Status.Should().Be(JobOrderStatus.ForApproval);
        (await l.Jobs.SaveLinesAsync(id, Cost(7000m), default)).Job.Status.Should().Be(JobOrderStatus.ForApproval);
        Become(l, Boss, "boss@example.com");
        (await l.Approvals.GetInboxAsync(false, default)).Items.Should().ContainSingle().Which.Amount.Should().Be(7000m, "the request for 6,000 was replaced");
        var rejected = await l.Jobs.RejectAsync(id, new DecisionRequest("Too much"), default);
        (rejected.Job.Status, rejected.DecisionReason).Should().Be((JobOrderStatus.Rejected, "Too much"));
    }

    [Fact]
    public async Task AnEmergency_StartsFirst_AndSaysSo_UnlessTheLocationWantsApprovalAnyway()
    {
        await using var l = await Location.CreateAsync();
        var job = await l.Jobs.CreateAsync(await AskAsync(l, priority: MaintenancePriority.Emergency, cost: 20000m), default);
        (job.Job.Status, job.Job.ApprovalSkipped).Should().Be((JobOrderStatus.Ready, true));

        await l.Lists.SaveRulesAsync(MaintenanceRules.Default with { EmergencyFirst = false }, default);
        (await l.Jobs.CreateAsync(await AskAsync(l, priority: MaintenancePriority.Emergency, cost: 20000m), default)).Job.Status.Should().Be(JobOrderStatus.ForApproval);
        await l.Lists.SaveRulesAsync(MaintenanceRules.Default with { ApprovalFrom = null }, default);
        (await l.Jobs.CreateAsync(await AskAsync(l, cost: 20000m), default)).Job.Status.Should().Be(JobOrderStatus.Ready);
    }

    [Fact]
    public async Task Late_FollowsTheTargets_AndAHoldPausesOnlyTheRepair()
    {
        await using var l = await Location.CreateAsync();
        var job = (await l.Jobs.CreateAsync(await AskAsync(l), default)).Job;
        var (respond, repair) = ((job.ResponseDueAt!.Value - job.ReportedAt).TotalHours, (job.RepairDueAt!.Value - job.ReportedAt).TotalHours);
        async Task<int> Late() => (await l.Jobs.SearchAsync(new JobOrderQuery(Late: true), default)).Total;
        (await Late()).Should().Be(0);
        l.Time.Advance(TimeSpan.FromHours(respond + 0.5));
        (await Late()).Should().Be(1);
        (await l.Jobs.CountAsync(default)).Should().Match<MaintenanceCounts>(x => x.Late == 1 && x.Open == 1 && x.Unassigned == 1);

        var started = await l.Jobs.StartAsync(job.Id, new StepRequest(), default);
        (started.Job.Response, started.Job.TechnicianUserId).Should().Be((Timeliness.Late, Clerk));
        (await Late()).Should().Be(0);
        await l.Jobs.HoldAsync(job.Id, new HoldRequest(HoldReason.Weather, null), default);
        l.Time.Advance(TimeSpan.FromHours(repair + 1));
        (await Late()).Should().Be(0, "the target moves with the hold");
        (await l.Jobs.GetAsync(job.Id, default)).Job.Repair.Should().Be(Timeliness.OnTime);

        await l.Jobs.ResumeAsync(job.Id, new StepRequest(), default);
        l.Time.Advance(TimeSpan.FromHours(repair));
        (await Late()).Should().Be(1);
    }

    [Fact]
    public async Task StepsWrittenLater_MustBeInOrder_AndNotInTheFuture()
    {
        await using var l = await Location.CreateAsync();
        var job = (await l.Jobs.CreateAsync(await AskAsync(l) with { ReportedAt = Start.AddHours(-5) }, default)).Job;
        await Refuses(() => l.Jobs.StartAsync(job.Id, new StepRequest(Start.AddHours(-6)), default), "*before the problem was reported*");
        await Refuses(() => l.Jobs.StartAsync(job.Id, new StepRequest(Start.AddHours(1)), default), "*future*");
        await l.Jobs.StartAsync(job.Id, new StepRequest(Start.AddHours(-4)), default);
        await l.Jobs.HoldAsync(job.Id, new HoldRequest(HoldReason.NoAccess, null, Start.AddHours(-3)), default);
        await Refuses(() => l.Jobs.ResumeAsync(job.Id, new StepRequest(Start.AddHours(-3.5)), default), "*on hold*");
        await l.Jobs.ResumeAsync(job.Id, new StepRequest(Start.AddHours(-2)), default);
        await Refuses(() => l.Jobs.FinishAsync(job.Id, new FinishRequest("Worn part", "x", At: Start.AddHours(-2.5)), default), "*last step*");
        var done = await l.Jobs.FinishAsync(job.Id, new FinishRequest("Worn part", "x", At: Start.AddHours(-1)), default);
        (done.WorkHours, done.RepairHours, done.Job.HoldHours).Should().Be((2m, 4m, 1m));
    }

    [Fact]
    public async Task ATechnician_IsAnEmployeeInAdmin_WhetherOrNotTheySignIn()
    {
        await using var l = await Location.CreateAsync();
        var (ben, tony, gone) = (new Employee(Guid.NewGuid(), "E-1", "Ben Cruz", false, null), new Employee(Guid.NewGuid(), "E-2", "Tony Cruz", false, Tech), new Employee(Guid.NewGuid(), "E-3", "Old Hand", true, null));
        l.Employees.People.AddRange([ben, tony, gone]);
        l.Directory.Members.Add(new Member(Tech, "Tony", "tech@example.com", [], [MaintenanceListService.Execute]));
        var job = await l.Jobs.CreateAsync(await AskAsync(l) with { TechnicianEmployeeId = ben.Id }, default);
        (job.Job.Status, job.Job.TechnicianEmployeeId, job.Job.TechnicianUserId, job.Job.TechnicianName).Should().Be((JobOrderStatus.Assigned, ben.Id, null, "Ben Cruz"));
        (await l.Jobs.CountAsync(default)).Unassigned.Should().Be(0);
        (await l.Jobs.SearchAsync(new JobOrderQuery(Unassigned: true), default)).Total.Should().Be(0);
        await Refuses(() => l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, null, null, TechnicianEmployeeId: gone.Id), default), "*left the company*");
        await Refuses(() => l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, null, null, TechnicianEmployeeId: Guid.NewGuid()), default), "*no longer in Admin*");

        // The same technician on another day needs no answer from Admin.
        l.Employees.Refusal = "Not now";
        (await l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, null, new DateOnly(2026, 12, 20), TechnicianEmployeeId: ben.Id), default)).Job.TechnicianName.Should().Be("Ben Cruz");
        l.Employees.Refusal = null;

        (await l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, null, null, TechnicianEmployeeId: tony.Id), default)).Job.TechnicianUserId.Should().Be(Tech);
        Become(l, Tech, "tech@example.com");
        (await l.Jobs.SearchAsync(new JobOrderQuery(Mine: true), default)).Total.Should().Be(1, "they sign in, so it is on My jobs");

        var member = (await l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, Tech, null), default)).Job;
        (member.TechnicianEmployeeId, member.TechnicianName).Should().Be((null, "Tony"));
        var nobody = (await l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, null, null), default)).Job;
        (nobody.Status, nobody.TechnicianUserId, nobody.TechnicianName, nobody.AssignedAt).Should().Be((JobOrderStatus.Ready, null, null, null));
    }

    [Fact]
    public async Task TheReport_ShowsWhoWorked_WhatWasUsed_AndWhatTheWaterCost()
    {
        await using var l = await Location.CreateAsync();
        await l.Lists.SaveRulesAsync(MaintenanceRules.Default with { WaterCost = 12.50m }, default);
        l.Directory.Members.Add(new Member(Tech, "Tony Cruz", "tech@example.com", [], [MaintenanceListService.Execute]));
        var crew = await l.Lists.SaveCrewAsync(null, new CrewRequest("Crew A", null, true, [new CrewMemberDto(null, Tech, "Tony Cruz", true, 100m)]), default);
        var clamp = await l.AddMaterialAsync("CLAMP", "Repair clamp", "pc", 350m);
        var job = await l.Jobs.CreateAsync(await AskAsync(l, cost: 2000m) with { CrewId = crew.Id }, default);
        job.People.Should().Equal(new JobPersonDto("Tony Cruz", "Crew leader", null, null, null));
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        l.Time.Advance(TimeSpan.FromHours(3));

        var done = await l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "Clamped it", WaterLost: 600m, Lines:
        [
            .. job.Lines.Select(x => new JobLineRequest(x.Id, x.Kind, null, null, x.Description, x.Unit, x.UnitCost, x.Planned, 1m)),
            new JobLineRequest(null, JobLineKind.Labor, null, Tech, "Tony Cruz", null, 100m, 0m, 3m), new JobLineRequest(null, JobLineKind.Labor, null, null, "Day worker", null, 60m, 0m, 2m),
            new JobLineRequest(null, JobLineKind.Material, clamp.Id, null, null, null, null, 0m, 2m),
        ]), default);
        done.People.Should().Equal(new JobPersonDto("Tony Cruz", "Crew leader", 3m, 100m, 300m), new JobPersonDto("Day worker", "Other", 2m, 60m, 120m));
        (done.Job.ActualCost, done.WaterUnitCost, done.WaterCost).Should().Be((3120m, 12.50m, 7500m));
        JobOrderPdf.Render(done, new DateOnly(2026, 12, 18), new BillDocumentOptions("Town", null, null)).Should().NotBeEmpty();

        await l.Lists.SaveRulesAsync(MaintenanceRules.Default with { WaterCost = 20m }, default);
        (await l.Jobs.GetAsync(job.Job.Id, default)).WaterCost.Should().Be(7500m, "a job keeps the cost of its day");
        await Refuses(() => l.Lists.SaveRulesAsync(MaintenanceRules.Default with { WaterCost = -1m }, default), "*1 m³*");
    }

    [Fact]
    public async Task ALeakFinishedBeforeTheCostWasSet_UsesTheCostOfNow()
    {
        await using var l = await Location.CreateAsync();
        var job = await CloseAsync(l, await AskAsync(l), new FinishRequest("Worn part", "Fixed", WaterLost: 10m));
        job.WaterCost.Should().BeNull();
        JobOrderPdf.Render(job, new DateOnly(2026, 12, 18), new BillDocumentOptions("Town", null, null)).Should().NotBeEmpty();
        await l.Lists.SaveRulesAsync(MaintenanceRules.Default with { WaterCost = 20m }, default);
        (await l.Jobs.GetAsync(job.Job.Id, default)).WaterCost.Should().Be(200m);
        var leaks = await new WaterWorks.Core.Reports.ReportService(l.Uow, l.Time).RunAsync("leaks", new WaterWorks.Core.Reports.ReportQuery(), default);
        leaks.Totals![leaks.Columns.ToList().IndexOf("Cost of water lost")].Should().Be(200m);
    }

    [Fact]
    public async Task CancellingAJob_GivesItsReportsBack()
    {
        await using var l = await Location.CreateAsync();
        var call = await l.Requests.ReportAsync(new ReportProblemRequest(await TypeAsync(l), RequestSource.WalkIn, "Leak", "Ben", Address: "Here"), default);
        var job = await l.Jobs.CreateAsync(await AskAsync(l) with { RequestIds = [call.Id] }, default);
        await Refuses(async () => await l.Jobs.CreateAsync(await AskAsync(l) with { RequestIds = [call.Id] }, default), "*not waiting*");
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        await Refuses(() => l.Jobs.AssignAsync(job.Job.Id, new AssignRequest(null, null, null), default), "*Choose who continues*");
        await Refuses(() => l.Jobs.CancelAsync(job.Job.Id, new DecisionRequest(null), default), "*reason*");
        await l.Jobs.CancelAsync(job.Job.Id, new DecisionRequest("Not ours"), default);
        (await l.Requests.GetAsync(call.Id, default)).Should().Match<ServiceRequestDto>(r => r.Status == ServiceRequestStatus.Open && r.JobOrderId == null);
    }

    [Fact]
    public async Task ReplacingTheMeter_ChargesTheUsage_AndTheNextBillStartsAtTheNewOne()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var l = c.L;
        var spare = await l.Meters.SaveAsync(null, new MeterRequest("M-2", null, "1/2", null), default);
        var ask = await AskAsync(l, "METER", consumerId: c.Ana.Id);
        var job = await l.Jobs.CreateAsync(ask, default);
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        await Refuses(() => l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "New meter", NewMeterId: spare.Id, OldReading: 90m), default), "*below*");
        l.Db.ChangeTracker.Clear();
        var done = await l.Jobs.FinishAsync(job.Job.Id, new FinishRequest("Worn part", "New meter", NewMeterId: spare.Id, NewMeterReading: 5m, OldReading: 126m), default);

        (done.OldMeterNo, done.OldMeterReading, done.NewMeterNo, done.MeterNo).Should().Be(("M-1", 126m, "M-2", "M-2"));
        done.MeterLastCharge.Should().BeGreaterThan(0m);
        (await l.Consumers.GetAsync(c.Ana.Id, true, default)).Balance.Should().Be(378m + done.MeterLastCharge!.Value);
        var meters = await l.Db.Meters.AsNoTracking().ToDictionaryAsync(m => m.MeterNo, m => m.MeterState);
        (meters["M-1"], meters["M-2"]).Should().Be((MeterStatus.Defective, MeterStatus.Installed));
        (await l.Db.MeterAssignments.AsNoTracking().SingleAsync(a => a.ConsumerId == c.Ana.Id && a.ToDate == null)).InitialReading.Should().Be(5m);
    }

    [Fact]
    public async Task ChargingTheConsumer_Once_AndTakingItBack_OnlyWhileUnpaid()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var l = c.L;
        var ask = await AskAsync(l, consumerId: c.Ana.Id) with { IsChargeable = true };
        var open = await l.Jobs.CreateAsync(ask, default);
        await Refuses(() => l.Jobs.ChargeAsync(open.Job.Id, new ChargeRequest(100m, null), default), "*once the job is closed*");
        (await l.Closures.PreviewAsync(c.Ana.Id, default)).Blocker.Should().Contain(open.Job.JobNumber);
        await l.Jobs.CancelAsync(open.Job.Id, new DecisionRequest("Again"), default);

        var job = (await CloseAsync(l, ask)).Job;
        Become(l, Clerk, "clerk@example.com");
        var charged = await l.Jobs.ChargeAsync(job.Id, new ChargeRequest(250m, "Damaged pipe"), default);
        charged.Charges.Single().Unpaid.Should().Be(250m);
        await Refuses(() => l.Jobs.ChargeAsync(job.Id, new ChargeRequest(250m, null), default), "*already charged*");
        (await l.Jobs.CancelChargeAsync(job.Id, new DecisionRequest("Wrong amount"), default)).Charges.Single().CancelledAt.Should().NotBeNull();
        (await l.Consumers.GetAsync(c.Ana.Id, true, default)).Balance.Should().Be(378m);

        await l.Jobs.ChargeAsync(job.Id, new ChargeRequest(200m, null), default);
        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 578m, null, null, null, "k1"), default);
        (await l.Jobs.GetAsync(job.Id, default)).Charges.First(x => x.CancelledAt is null).Unpaid.Should().Be(0m);
        await Refuses(() => l.Jobs.CancelChargeAsync(job.Id, new DecisionRequest("x"), default), "*already paid*");
    }

    [Fact]
    public async Task Installments_GoOnTheBills_AndStopWhenTakenBack()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var l = c.L;
        var job = (await CloseAsync(l, await AskAsync(l, consumerId: c.Ana.Id) with { IsChargeable = true })).Job;
        var charged = await l.Jobs.ChargeAsync(job.Id, new ChargeRequest(100m, "Damaged pipe", 3), default);
        (charged.Charges.Single().Amount, charged.Charges.Single().Unpaid).Should().Be((99.99m, null));
        var installment = await l.Db.ConsumerCharges.AsNoTracking().SingleAsync();
        (installment.Amount, installment.Bills, installment.IsActive, installment.Name).Should().Be((33.33m, 3, true, "Damaged pipe JO-000001"));
        await l.Jobs.CancelChargeAsync(job.Id, new DecisionRequest("Waived"), default);
        (await l.Db.ConsumerCharges.AsNoTracking().SingleAsync()).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task TheCrew_RecordsWhatWasUsed_ButCantChangeThePlan()
    {
        await using var l = await Location.CreateAsync();
        var job = await l.Jobs.CreateAsync(await AskAsync(l, cost: 100m), default);
        l.User.Permissions = [MaintenanceListService.Execute];
        var line = job.Lines.Single();
        await Refuses(() => l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest([]), default), "*can't change the plan*");
        await l.Jobs.StartAsync(job.Job.Id, new StepRequest(), default);
        var after = await l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest([]), default);
        after.Lines.Should().ContainSingle(x => x.Id == line.Id && x.Planned == 1m && x.Used == 0m);
        await Refuses(() => l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest([new JobLineRequest(line.Id, JobLineKind.Other, null, null, "Backhoe", "day", 100m, 1m, -1m)]), default), "*0 or more*");
        l.User.Permissions = ["waterworks:Job Order:Create"];
        await Refuses(() => l.Jobs.SaveLinesAsync(job.Job.Id, new JobLinesRequest([]), default), "*can't record*");
    }

    [Fact]
    public async Task Reports_OfTheSameProblem_AreFound_Joined_OrClosed()
    {
        await using var l = await Location.CreateAsync();
        var leak = await TypeAsync(l);
        Task<ServiceRequestDto> Call(string who, decimal lat) => l.Requests.ReportAsync(new ReportProblemRequest(leak, RequestSource.Phone, "Leak", who, Latitude: lat, Longitude: 123.5m), default);
        var first = await Call("Ben", 10.5000m);
        var near = await l.Requests.SimilarAsync(new SimilarQuery(leak, Latitude: 10.5005m, Longitude: 123.5m), default);
        near.Should().ContainSingle().Which.Why.Should().Be("56 m away");
        (await l.Requests.SimilarAsync(new SimilarQuery(leak, Latitude: 10.502m, Longitude: 123.5m), default)).Should().BeEmpty();

        var (second, third, fourth) = (await Call("Cora", 10.5001m), await Call("Dan", 10.5002m), await Call("Eva", 10.6m));
        var job = await l.Jobs.CreateAsync(await AskAsync(l) with { RequestIds = [first.Id] }, default);
        (await l.Requests.AttachAsync(second.Id, new AttachRequest(job.Job.Id), default)).JobNumber.Should().Be(job.Job.JobNumber);
        (await l.Requests.DuplicateAsync(third.Id, new DuplicateRequest(first.Id), default)).DuplicateOf.Should().Be(first.RequestNumber);
        await Refuses(() => l.Requests.DuplicateAsync(fourth.Id, new DuplicateRequest(third.Id), default), "*itself a duplicate*");
        (await l.Requests.NoActionAsync(fourth.Id, new DecisionRequest("Private pipe"), default)).Status.Should().Be(ServiceRequestStatus.NoAction);
        (await l.Jobs.GetAsync(job.Job.Id, default)).Requests.Should().HaveCount(2);
        (await l.Requests.SearchAsync(new ServiceRequestQuery(Status: "Waiting"), default)).Total.Should().Be(0);
        await Refuses(() => l.Requests.ReportAsync(new ReportProblemRequest(leak, RequestSource.Phone, "Leak", "Nowhere"), default), "*Say where*");
    }

    [Fact]
    public async Task AnotherLocation_SeesNoneOfIt()
    {
        var database = new TestDatabase();
        await using var l = await Location.CreateAsync(database);
        await using var other = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002"));
        var job = (await l.Jobs.CreateAsync(await AskAsync(l), default)).Job;
        (await other.Jobs.SearchAsync(new JobOrderQuery(), default)).Total.Should().Be(0);
        await ((Func<Task>)(() => other.Jobs.StartAsync(job.Id, new StepRequest(), default))).Should().ThrowAsync<NotFoundException>();
        (await other.Jobs.CreateAsync(await AskAsync(other), default)).Job.JobNumber.Should().Be("JO-000001");
    }
}
