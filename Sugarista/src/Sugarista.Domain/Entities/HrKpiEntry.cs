using Sugarista.Domain.Common;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Domain.Entities;

/// <summary>
/// One recorded value of an admin-defined KPI / fine / reward for one
/// employee in one Shamsi month (مقدار ثبت‌شدهٔ شاخص/جریمه/پاداش).
/// </summary>
public class HrKpiEntry : BaseAuditableEntity
{
    private HrKpiEntry()
    {
    }

    public HrKpiEntry(
        Guid definitionId,
        Guid employeeId,
        int periodYear,
        int periodMonth,
        decimal amount,
        string? note)
    {
        Update(definitionId, employeeId, periodYear, periodMonth, amount, note);
    }

    public Guid DefinitionId { get; private set; }

    public HrKpiDefinition? Definition { get; private set; }

    public Guid EmployeeId { get; private set; }

    public Employee? Employee { get; private set; }

    /// <summary>Shamsi year of the evaluated month.</summary>
    public int PeriodYear { get; private set; }

    /// <summary>Shamsi month (1–12).</summary>
    public int PeriodMonth { get; private set; }

    /// <summary>For KPI: achieved value; for fine/reward: amount in the item's unit.</summary>
    public decimal Amount { get; private set; }

    public string? Note { get; private set; }

    public void Update(
        Guid definitionId,
        Guid employeeId,
        int periodYear,
        int periodMonth,
        decimal amount,
        string? note)
    {
        if (definitionId == Guid.Empty)
        {
            throw new DomainException("مورد KPI باید انتخاب شود.");
        }

        if (employeeId == Guid.Empty)
        {
            throw new DomainException("پرسنل باید انتخاب شود.");
        }

        if (periodYear is < 1300 or > 1500)
        {
            throw new DomainException("سال شمسی نامعتبر است.");
        }

        if (periodMonth is < 1 or > 12)
        {
            throw new DomainException("ماه شمسی باید بین ۱ تا ۱۲ باشد.");
        }

        if (amount < 0)
        {
            throw new DomainException("مقدار نمی‌تواند منفی باشد.");
        }

        DefinitionId = definitionId;
        EmployeeId = employeeId;
        PeriodYear = periodYear;
        PeriodMonth = periodMonth;
        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

        if (string.IsNullOrWhiteSpace(note))
        {
            Note = null;
        }
        else
        {
            var trimmedNote = note.Trim();
            Note = trimmedNote.Length > 800 ? trimmedNote[..800] : trimmedNote;
        }
    }
}
