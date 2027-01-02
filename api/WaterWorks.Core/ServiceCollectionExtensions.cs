using Microsoft.Extensions.DependencyInjection;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Import;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Setup;

namespace WaterWorks.Core;

public static class ServiceCollectionExtensions
{
    /// <summary>The Water Works application services. The database context is added by the host (see the API).</summary>
    public static IServiceCollection AddWaterWorksCore(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IUnitOfWorkService, UnitOfWorkService>();
        services.AddScoped<ILocationSetupService, LocationSetupService>();
        services.AddScoped<IMigrationService, MigrationService>();
        services.AddScoped<ILocationResetService, LocationResetService>();
        services.AddScoped<INumberSeriesService, NumberSeriesService>();
        services.AddScoped<IStructureService, StructureService>();
        services.AddScoped<IConsumerMapService, ConsumerMapService>();
        services.AddScoped<IMasterDataService, MasterDataService>();
        services.AddScoped<IConsumerService, ConsumerService>();
        services.AddScoped<Shared.ISharedRecordLink, Shared.SharedRecordLink>();
        services.AddScoped<IMeterService, MeterService>();
        services.AddScoped<IAccountClosureService, AccountClosureService>();
        services.AddScoped<WaterWorks.Core.Deposits.IDepositService, WaterWorks.Core.Deposits.DepositService>();
        services.AddScoped<ISetupChecklistService, SetupChecklistService>();
        services.AddScoped<WaterWorks.Core.Reports.IReportService, WaterWorks.Core.Reports.ReportService>();
        services.AddScoped<WaterWorks.Core.Reports.IReportFiles, WaterWorks.Core.Reports.ReportFiles>();
        services.AddScoped<WaterWorks.Core.Reports.IReportScheduleService, WaterWorks.Core.Reports.ReportScheduleService>();
        services.AddScoped<WaterWorks.Core.Production.IProductionService, WaterWorks.Core.Production.ProductionService>();
        services.AddScoped<WaterWorks.Core.Surcharges.ISurchargeService, WaterWorks.Core.Surcharges.SurchargeService>();
        services.AddScoped<WaterWorks.Core.Disputes.IDisputeService, WaterWorks.Core.Disputes.DisputeService>();
        services.AddScoped<WaterWorks.Core.Aging.IAgingService, WaterWorks.Core.Aging.AgingService>();
        services.AddScoped<WaterWorks.Core.ConsumerCharges.IConsumerChargeService, WaterWorks.Core.ConsumerCharges.ConsumerChargeService>();
        services.AddScoped<WaterWorks.Core.Analytics.IAnalyticsService, WaterWorks.Core.Analytics.AnalyticsService>();
        services.AddScoped<IConsumerActivityService, ConsumerActivityService>();
        services.AddScoped<IConsumerImportService, ConsumerImportService>();
        services.AddScoped<IMasterImportService, MasterImportService>();
        services.AddScoped<IRateService, RateService>();
        services.AddScoped<IPeriodService, PeriodService>();
        services.AddScoped<IReadingService, ReadingService>();
        services.AddScoped<IBillRunService, BillRunService>();
        services.AddScoped<IReceivablesService, ReceivablesService>();
        services.AddScoped<ICashieringService, CashieringService>();
        services.AddScoped<IBillerPaymentService, BillerPaymentService>();
        services.AddScoped<IBillSettingsService, BillSettingsService>();
        services.AddScoped<IDiscountService, DiscountService>();
        services.AddScoped<IPenaltyService, PenaltyService>();
        services.AddScoped<EarlyPayments.IEarlyPaymentService, EarlyPayments.EarlyPaymentService>();
        services.AddScoped<WaterWorks.Core.Charges.IChargesService, WaterWorks.Core.Charges.ChargesService>();
        services.AddScoped<WaterWorks.Core.Charges.IChargePresetService, WaterWorks.Core.Charges.ChargePresetService>();
        services.AddScoped<IAdjustmentService, AdjustmentService>();
        services.AddScoped<IApprovalEngine, ApprovalEngine>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IApprovalWorkflowService, ApprovalWorkflowService>();
        services.AddScoped<IApprovalDelegationService, ApprovalDelegationService>();
        services.AddScoped<IApplicationService, ApplicationService>();
        services.AddScoped<IDisconnectionService, DisconnectionService>();
        services.AddScoped<IPaymentPromiseService, PaymentPromiseService>();
        services.AddScoped<Transfers.ITransferService, Transfers.TransferService>();
        services.AddScoped<Maintenance.IMaintenanceListService, Maintenance.MaintenanceListService>();
        services.AddScoped<Maintenance.IAssetService, Maintenance.AssetService>();
        services.AddScoped<Maintenance.IServiceRequestService, Maintenance.ServiceRequestService>();
        services.AddScoped<Maintenance.IJobOrderService, Maintenance.JobOrderService>();
        services.AddScoped<Maintenance.IMaintenancePlanService, Maintenance.MaintenancePlanService>();
        services.AddScoped<Maintenance.IInterruptionService, Maintenance.InterruptionService>();
        services.AddScoped<Maintenance.IInterruptionEmailService, Maintenance.InterruptionEmailService>();
        services.AddScoped<Notifications.INotificationService, Notifications.NotificationService>();
        services.AddScoped<WaterWorks.Core.Exports.IExportService, WaterWorks.Core.Exports.ExportService>();
        return services;
    }
}
