using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

public interface IMasterDataService
{
    Task<IReadOnlyList<ClassificationDto>> GetClassificationsAsync(CancellationToken token);
    Task<ClassificationDto> SaveClassificationAsync(Guid? id, ClassificationRequest request, CancellationToken token);
    Task<IReadOnlyList<MeterBrandDto>> GetMeterBrandsAsync(CancellationToken token);
    Task<MeterBrandDto> SaveMeterBrandAsync(Guid? id, MeterBrandRequest request, CancellationToken token);
    Task<IReadOnlyList<PaymentAppDto>> GetPaymentAppsAsync(CancellationToken token);
    Task<PaymentAppDto> SavePaymentAppAsync(Guid? id, PaymentAppRequest request, CancellationToken token);
}

/// <summary>Classifications, meter brands and payment apps. Like the structure, they are made inactive, never deleted.</summary>
public sealed class MasterDataService(IUnitOfWorkService uow) : IMasterDataService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<ClassificationDto>> GetClassificationsAsync(CancellationToken token) =>
        await db.Classifications.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new ClassificationDto(x.Id, x.Code, x.Name, x.SortOrder, x.IsActive)).ToListAsync(token);

    public async Task<ClassificationDto> SaveClassificationAsync(Guid? id, ClassificationRequest request, CancellationToken token)
    {
        var code = Text.Code(request.Code, "Code");
        var name = Text.Required(request.Name, "Name", 100);
        var row = id is null ? new Classification() : await db.Classifications.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The classification");
        if (await db.Classifications.AnyAsync(x => x.Code == code && x.Id != row.Id, token)) throw new RuleException($"A classification with code {code} already exists.");
        if (id is not null && row.IsActive && !request.IsActive && await db.Consumers.AnyAsync(c => c.ClassificationId == row.Id && c.ConsumerState != ConsumerStatus.Closed, token))
            throw new RuleException("Consumers still use this classification. Change their classification first.");

        row.Code = code; row.Name = name; row.SortOrder = request.SortOrder; row.IsActive = request.IsActive;
        if (id is null) db.Classifications.Add(row);
        await uow.CommitChangesAsync("", token);
        return new ClassificationDto(row.Id, row.Code, row.Name, row.SortOrder, row.IsActive);
    }

    public async Task<IReadOnlyList<MeterBrandDto>> GetMeterBrandsAsync(CancellationToken token) =>
        await db.MeterBrands.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new MeterBrandDto(x.Id, x.Code, x.Name, x.IsActive)).ToListAsync(token);

    public async Task<MeterBrandDto> SaveMeterBrandAsync(Guid? id, MeterBrandRequest request, CancellationToken token)
    {
        var code = Text.Code(request.Code, "Code");
        var name = Text.Required(request.Name, "Name", 100);
        var row = id is null ? new MeterBrand() : await db.MeterBrands.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The meter brand");
        if (await db.MeterBrands.AnyAsync(x => x.Code == code && x.Id != row.Id, token)) throw new RuleException($"A meter brand with code {code} already exists.");

        row.Code = code; row.Name = name; row.IsActive = request.IsActive;
        if (id is null) db.MeterBrands.Add(row);
        await uow.CommitChangesAsync("", token);
        return new MeterBrandDto(row.Id, row.Code, row.Name, row.IsActive);
    }

    public async Task<IReadOnlyList<PaymentAppDto>> GetPaymentAppsAsync(CancellationToken token) =>
        await db.PaymentChannels.AsNoTracking().Where(x => x.IsBiller).OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new PaymentAppDto(x.Id, x.Code, x.Name, x.SortOrder, x.IsActive)).ToListAsync(token);

    public async Task<PaymentAppDto> SavePaymentAppAsync(Guid? id, PaymentAppRequest request, CancellationToken token)
    {
        var code = Text.Code(request.Code, "Code");
        var name = Text.Required(request.Name, "Name", 100);
        var row = id is null ? new PaymentChannel { IsBiller = true } : await db.PaymentChannels.FirstOrDefaultAsync(x => x.Id == id && x.IsBiller, token) ?? throw new NotFoundException("The payment app");
        // Cash and check share the list, and an upload finds the app by its name or its code.
        if (await db.PaymentChannels.AnyAsync(x => x.Id != row.Id && (x.Code == code || x.Name == code), token)) throw new RuleException($"{code} is already used.");
        if (await db.PaymentChannels.AnyAsync(x => x.Id != row.Id && (x.Name == name || x.Code == name), token)) throw new RuleException($"{name} is already used.");

        row.Code = code; row.Name = name; row.SortOrder = request.SortOrder; row.IsActive = request.IsActive;
        if (id is null) db.PaymentChannels.Add(row);
        await uow.CommitChangesAsync("", token);
        return new PaymentAppDto(row.Id, row.Code, row.Name, row.SortOrder, row.IsActive);
    }
}
