using Sugarista.Domain.Common;

namespace Sugarista.Domain.Entities;

/// <summary>
/// Singleton visibility policy for the staff self-service HR page
/// (پرونده من). The admin decides which HR data types a barista may see.
/// Hidden sections are filtered out on the server before the response is built.
/// </summary>
public class HrSelfServiceSetting : BaseAuditableEntity
{
    public HrSelfServiceSetting()
    {
    }

    public bool ShowPosition { get; private set; } = true;

    public bool ShowPhoneNumber { get; private set; }

    public bool ShowNationalId { get; private set; }

    public bool ShowHireDate { get; private set; } = true;

    public bool ShowNotes { get; private set; }

    public bool ShowPayPlan { get; private set; } = true;

    public bool ShowWorkLogs { get; private set; } = true;

    public bool ShowAttendance { get; private set; } = true;

    public bool ShowShiftPlans { get; private set; } = true;

    public bool ShowPayroll { get; private set; } = true;

    public bool ShowTasks { get; private set; } = true;

    public bool ShowKpi { get; private set; } = true;

    public bool ShowFines { get; private set; } = true;

    public bool ShowRewards { get; private set; } = true;

    public void Update(
        bool showPosition,
        bool showPhoneNumber,
        bool showNationalId,
        bool showHireDate,
        bool showNotes,
        bool showPayPlan,
        bool showWorkLogs,
        bool showAttendance,
        bool showShiftPlans,
        bool showPayroll,
        bool showTasks,
        bool showKpi,
        bool showFines,
        bool showRewards)
    {
        ShowPosition = showPosition;
        ShowPhoneNumber = showPhoneNumber;
        ShowNationalId = showNationalId;
        ShowHireDate = showHireDate;
        ShowNotes = showNotes;
        ShowPayPlan = showPayPlan;
        ShowWorkLogs = showWorkLogs;
        ShowAttendance = showAttendance;
        ShowShiftPlans = showShiftPlans;
        ShowPayroll = showPayroll;
        ShowTasks = showTasks;
        ShowKpi = showKpi;
        ShowFines = showFines;
        ShowRewards = showRewards;
    }
}
