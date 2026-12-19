using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.UnitTests;

public class HrSelfServiceEntitiesTests
{
    [Fact]
    public void KpiDefinition_ValidatesTitleAndNormalizesFields()
    {
        var exception = Assert.Throws<DomainException>(() =>
            new HrKpiDefinition(" ", null, HrKpiKind.Kpi, null, null, true, true, 0));
        Assert.Contains("عنوان", exception.Message);

        var definition = new HrKpiDefinition(
            "  فروش قهوه  ",
            "  تعداد فنجان  ",
            HrKpiKind.Fine,
            "  تومان  ",
            12.50m,
            isVisibleToEmployee: false,
            isActive: true,
            sortOrder: 3);

        Assert.Equal("فروش قهوه", definition.Title);
        Assert.Equal("تعداد فنجان", definition.Description);
        Assert.Equal(HrKpiKind.Fine, definition.Kind);
        Assert.Equal("تومان", definition.Unit);
        Assert.Equal(12.50m, definition.TargetValue);
        Assert.False(definition.IsVisibleToEmployee);
        Assert.Equal(3, definition.SortOrder);

        definition.SetActive(false);
        Assert.False(definition.IsActive);
    }

    [Fact]
    public void KpiEntry_ValidatesPeriodAndAmount()
    {
        var definitionId = Guid.NewGuid();
        var employeeId = Guid.NewGuid();

        Assert.Throws<DomainException>(() =>
            new HrKpiEntry(Guid.Empty, employeeId, 1405, 1, 10, null));
        Assert.Throws<DomainException>(() =>
            new HrKpiEntry(definitionId, Guid.Empty, 1405, 1, 10, null));
        Assert.Throws<DomainException>(() =>
            new HrKpiEntry(definitionId, employeeId, 1200, 1, 10, null));
        Assert.Throws<DomainException>(() =>
            new HrKpiEntry(definitionId, employeeId, 1405, 13, 10, null));
        Assert.Throws<DomainException>(() =>
            new HrKpiEntry(definitionId, employeeId, 1405, 1, -1, null));

        var entry = new HrKpiEntry(definitionId, employeeId, 1405, 9, 1500.555m, "  پاداش ماهانه  ");
        Assert.Equal(1500.56m, entry.Amount);
        Assert.Equal("پاداش ماهانه", entry.Note);
        Assert.Equal(9, entry.PeriodMonth);
    }

    [Fact]
    public void SelfServiceSetting_HasSafeDefaultsAndUpdatesAllToggles()
    {
        var setting = new HrSelfServiceSetting();
        Assert.True(setting.ShowPosition);
        Assert.False(setting.ShowPhoneNumber);
        Assert.False(setting.ShowNationalId);
        Assert.True(setting.ShowKpi);
        Assert.True(setting.ShowRewards);

        setting.Update(
            showPosition: false,
            showPhoneNumber: true,
            showNationalId: true,
            showHireDate: false,
            showNotes: true,
            showPayPlan: false,
            showWorkLogs: false,
            showAttendance: false,
            showShiftPlans: false,
            showPayroll: false,
            showTasks: false,
            showKpi: false,
            showFines: false,
            showRewards: false);

        Assert.False(setting.ShowPosition);
        Assert.True(setting.ShowPhoneNumber);
        Assert.True(setting.ShowNationalId);
        Assert.False(setting.ShowHireDate);
        Assert.True(setting.ShowNotes);
        Assert.False(setting.ShowPayPlan);
        Assert.False(setting.ShowKpi);
        Assert.False(setting.ShowFines);
        Assert.False(setting.ShowRewards);
    }

    [Fact]
    public void SelfViewPermission_IsRegisteredAndGrantedToAdminCashierAndHrPresets()
    {
        Assert.True(AdminPermissions.IsValid(AdminPermissions.Hr.SelfView));
        Assert.Contains(AdminPermissions.Hr.SelfView, DefaultRolePermissions.Admin);
        Assert.Contains(AdminPermissions.Hr.SelfView, DefaultRolePermissions.Cashier);
        Assert.Contains(AdminPermissions.Hr.SelfView, DefaultRolePermissions.Hr);
        Assert.DoesNotContain(AdminPermissions.Hr.SelfView, DefaultRolePermissions.InventoryManager);
    }
}
