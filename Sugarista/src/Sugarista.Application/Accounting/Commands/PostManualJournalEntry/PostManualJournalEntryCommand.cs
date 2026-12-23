using Sugarista.Application.Accounting.Services;

namespace Sugarista.Application.Accounting.Commands.PostManualJournalEntry;

public record PostManualJournalEntryCommand(
    DateOnly EntryDate,
    string Description,
    IReadOnlyCollection<ManualJournalLineInput> Lines) : IRequest<Guid>;

public class PostManualJournalEntryCommandValidator : AbstractValidator<PostManualJournalEntryCommand>
{
    public PostManualJournalEntryCommandValidator()
    {
        RuleFor(c => c.Description).NotEmpty().MaximumLength(1000);
        RuleFor(c => c.Lines).NotEmpty().Must(l => l.Count >= 2)
            .WithMessage("سند حسابداری باید حداقل دو ردیف (بدهکار و بستانکار) داشته باشد.");
        RuleForEach(c => c.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.AccountId).NotEmpty();
            line.RuleFor(l => l.Debit).GreaterThanOrEqualTo(0);
            line.RuleFor(l => l.Credit).GreaterThanOrEqualTo(0);
        });
    }
}

public class PostManualJournalEntryCommandHandler : IRequestHandler<PostManualJournalEntryCommand, Guid>
{
    private readonly IAccountingService _accountingService;

    public PostManualJournalEntryCommandHandler(IAccountingService accountingService)
    {
        _accountingService = accountingService;
    }

    public Task<Guid> Handle(PostManualJournalEntryCommand request, CancellationToken cancellationToken) =>
        _accountingService.PostManualJournalEntryAsync(
            request.EntryDate,
            request.Description,
            request.Lines,
            cancellationToken);
}
