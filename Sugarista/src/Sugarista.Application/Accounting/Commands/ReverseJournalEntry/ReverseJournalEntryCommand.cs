using Sugarista.Application.Accounting.Services;

namespace Sugarista.Application.Accounting.Commands.ReverseJournalEntry;

public record ReverseJournalEntryCommand(
    Guid JournalEntryId,
    DateOnly ReversalDate,
    string? Reason = null) : IRequest<Guid>;

public class ReverseJournalEntryCommandValidator : AbstractValidator<ReverseJournalEntryCommand>
{
    public ReverseJournalEntryCommandValidator()
    {
        RuleFor(c => c.JournalEntryId).NotEmpty();
        RuleFor(c => c.Reason).MaximumLength(500);
    }
}

public class ReverseJournalEntryCommandHandler : IRequestHandler<ReverseJournalEntryCommand, Guid>
{
    private readonly IAccountingService _accountingService;

    public ReverseJournalEntryCommandHandler(IAccountingService accountingService)
    {
        _accountingService = accountingService;
    }

    public Task<Guid> Handle(ReverseJournalEntryCommand request, CancellationToken cancellationToken) =>
        _accountingService.ReverseJournalEntryAsync(
            request.JournalEntryId,
            request.ReversalDate,
            request.Reason,
            cancellationToken);
}
