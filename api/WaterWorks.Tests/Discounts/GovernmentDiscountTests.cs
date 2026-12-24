using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Charges;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Discounts;

/// <summary>Government-mandated discounts (senior citizen, PWD, solo parent): the ID is recorded, belongs to one person, and the starters exist.</summary>
public class GovernmentDiscountTests
{
    private static DiscountTypeRequest Pwd() =>
        new("PWD", "Person with disability", DiscountMethod.Percent, 5m, 30m, ["PWD ID"], 12, true, LegalBasis: "RA 7277", RequiresIdNumber: true);

    [Fact]
    public async Task ADiscountThatRequiresAnId_RefusesAnApplicationWithoutOne_AndKeepsTheLegalBasis()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var type = await l.Discounts.SaveTypeAsync(null, Pwd(), default);
        (type.LegalBasis, type.RequiresIdNumber).Should().Be(("RA 7277", true));

        var without = () => l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, ["PWD ID"], null), default);
        await without.Should().ThrowAsync<RuleException>().WithMessage("*needs the ID number*");

        var enrolled = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, ["PWD ID"], null, " 07-1234-567 ", "Lito Reyes"), default);
        (enrolled.IdNumber, enrolled.BeneficiaryName).Should().Be(("07-1234-567", "Lito Reyes"));
    }

    [Fact]
    public async Task OneId_CannotBackTwoLiveEnrollments_OfTheSameDiscount()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var ben = await l.AddConsumerAsync("Ben Cruz", await l.AddRouteAsync());
        var type = await l.Discounts.SaveTypeAsync(null, Pwd(), default);
        await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, ["PWD ID"], null, "ID-1"), default);

        var again = () => l.EnrollByClerkAsync(new EnrollRequest(ben.Id, type.Id, ["PWD ID"], null, "ID-1"), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already used*Ana Reyes*");
        (await l.EnrollByClerkAsync(new EnrollRequest(ben.Id, type.Id, ["PWD ID"], null, "ID-2"), default)).IdNumber.Should().Be("ID-2");
    }

    [Fact]
    public async Task TheIdAndBeneficiary_CanBeCorrectedWhilePending_ButNotAfterTheDecision()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var type = await l.Discounts.SaveTypeAsync(null, Pwd() with { RequiresIdNumber = false }, default);
        var pending = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, ["PWD ID"], null), default);
        pending.IdNumber.Should().BeNull();

        var fixedUp = await l.Discounts.SetDetailsAsync(pending.Id, new DetailsRequest("ID-9", "Lito Reyes"), default);
        (fixedUp.IdNumber, fixedUp.BeneficiaryName).Should().Be(("ID-9", "Lito Reyes"));

        await l.Discounts.SaveTypeAsync(type.Id, Pwd(), default); // now the type requires an ID
        var blank = () => l.Discounts.SetDetailsAsync(pending.Id, new DetailsRequest(null, null), default);
        await blank.Should().ThrowAsync<RuleException>().WithMessage("*needs the ID number*");

        await l.Discounts.ApproveAsync(pending.Id, new ApproveRequest(null, null), default);
        var late = () => l.Discounts.SetDetailsAsync(pending.Id, new DetailsRequest("ID-10", null), default);
        await late.Should().ThrowAsync<RuleException>().WithMessage("*pending*");
    }

    [Fact]
    public async Task AnEnrollmentWithoutTheIdCannotBeApproved_WhenTheTypeLaterRequiresOne()
    {
        await using var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        var type = await l.Discounts.SaveTypeAsync(null, Pwd() with { RequiresIdNumber = false }, default);
        var pending = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, ["PWD ID"], null), default);
        await l.Discounts.SaveTypeAsync(type.Id, Pwd(), default);

        var approve = () => l.Discounts.ApproveAsync(pending.Id, new ApproveRequest(null, null), default);
        await approve.Should().ThrowAsync<RuleException>().WithMessage("*needs the ID number*");
    }

    [Fact]
    public async Task TheStarters_IncludeSeniorPwdAndSoloParent_WithTheirLegalBasisAndAnIdRequired()
    {
        await using var l = await Location.CreateAsync();
        var discounts = (await new ChargePresetService(l.Uow).ListAsync(default)).Discounts.ToDictionary(d => d.Values.Code);
        foreach (var code in new[] { "SENIOR", "PWD", "SOLOPARENT" })
        {
            discounts.Should().ContainKey(code);
            discounts[code].Values.RequiresIdNumber.Should().BeTrue(code);
            discounts[code].Values.LegalBasis.Should().NotBeNullOrWhiteSpace(code);
        }
        discounts["SENIOR"].Values.LegalBasis.Should().Contain("9994");
    }

    [Fact]
    public async Task ALocationSeededBeforeThem_IsToppedUpOnce_AndItsUneditedOldSeniorIsReplaced()
    {
        await using var l = await Location.CreateAsync();
        // What version 1 left behind: the old senior starter as first given, an edited preset, and the version marker "true".
        l.Db.LocationSettings.Add(new LocationSetting { Key = SettingKeys.ChargePresetsSeeded, Value = "true" });
        var old = ChargePresetCatalog.Retired.Single(r => r.Kind == ChargeKind.Discount);
        var json = JsonSerializer.Serialize(new DiscountTypeRequest("SENIOR", "Senior citizen", DiscountMethod.Percent, 20m, 30m, null, 12, true), ChargePresetService.Json);
        l.Db.ChargePresets.Add(new ChargePreset { Kind = old.Kind, Title = old.Title, Description = old.Description, Values = json });
        l.Db.ChargePresets.Add(new ChargePreset { Kind = ChargeKind.Discount, Title = "Lifeline", Description = "Edited by the location", Values = json, SortOrder = 5 });
        await l.Db.SaveChangesAsync();

        var service = new ChargePresetService(l.Uow);
        var presets = await service.ListAsync(default);
        presets.Discounts.Select(d => d.Title).Should().BeEquivalentTo(["Lifeline", "Senior citizen (RA 9994)", "Person with disability (PWD)", "Solo parent", "Indigent household (4Ps)"]);
        presets.Discounts.Single(d => d.Title == "Lifeline").Description.Should().Be("Edited by the location");
        presets.Penalties.Should().BeEmpty("version 1 starters aren't given again");
        (await l.Db.LocationSettings.SingleAsync(s => s.Key == SettingKeys.ChargePresetsSeeded)).Value.Should().Be(ChargePresetCatalog.Version.ToString());

        (await service.ListAsync(default)).Discounts.Should().HaveCount(5);
    }

    [Fact]
    public async Task AnUneditedSeniorPreset_StopsCombining_AnEditedOneIsLeftAlone_AndTheOldVatPresetGoes()
    {
        await using var l = await Location.CreateAsync();
        l.Db.LocationSettings.Add(new LocationSetting { Key = SettingKeys.ChargePresetsSeeded, Value = "3" });
        var (senior, pwd) = (ChargePresetCatalog.Changed[0], ChargePresetCatalog.Changed[1]);
        var vat = ChargePresetCatalog.Retired.Single(r => r.Kind == ChargeKind.Surcharge);
        void Add(ChargePresetCatalog.Old old, object values) => l.Db.ChargePresets.Add(new ChargePreset { Kind = old.Kind, Title = old.Title, Description = old.Description, Values = JsonSerializer.Serialize(values, ChargePresetService.Json) });
        Add(senior, senior.Values!);
        Add(pwd, (DiscountTypeRequest)pwd.Values! with { Value = 7m });
        Add(vat, vat.Values!);
        await l.Db.SaveChangesAsync();

        var presets = await new ChargePresetService(l.Uow).ListAsync(default);

        var now = presets.Discounts.Single(d => d.Title == senior.Title);
        (now.Values.CanStack, now.Values.Value, now.Description.Contains("E-VAT is still charged")).Should().Be((false, 5m, true));
        var edited = presets.Discounts.Single(d => d.Title == pwd.Title);
        (edited.Values.CanStack, edited.Values.Value).Should().Be((true, 7m));
        presets.Surcharges.Should().BeEmpty();
    }
}
