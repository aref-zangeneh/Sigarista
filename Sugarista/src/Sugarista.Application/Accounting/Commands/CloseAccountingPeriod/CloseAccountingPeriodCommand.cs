using Sugarista.Application.Accounting.Services;

namespace Sugarista.Application.Accounting.Commands.CloseAccountingPeriod;

public record CloseAccountingPeriodCommand(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string? Description = null) : IRequest<CloseAccountingPeriodResult>;

public class CloseAccountingPeriodCommandValidator : AbstractValidator<CloseAccountingPeriodCommand>
{
    public CloseAccountingPeriodCommandValidator()
    {
        RuleFor(c => c.PeriodEnd)
            .GreaterThanOrEqualTo(c => c.PeriodStart)
            .WithMessage("تاریخ پایان دوره نمی‌تواند قبل از تاریخ شروع باشد.");
        RuleFor(c => c.Description).MaximumLength(500);
    }
}

public class CloseAccountingPeriodCommandHandler
    : IRequestHandler<CloseAccountingPeriodCommand, CloseAccountingPeriodResult>
{
    private readonly IAccountingService _accountingService;

    public CloseAccountingPeriodCommandHandler(IAccountingService accountingService)
    {
        _accountingService = accountingService;
    }

    public Task<CloseAccountingPeriodResult> Handle(
        CloseAccountingPeriodCommand request,
        CancellationToken cancellationToken) =>
        _accountingService.CloseAccountingPeriodAsync(
            request.PeriodStart,
            request.PeriodEnd,
            request.Description,
            cancellationToken);
}
