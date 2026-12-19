using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;

namespace Sugarista.Application.Pos.Commands.UpdatePosCustomerNote;

public record UpdatePosCustomerNoteCommand(
    Guid CustomerId,
    string? Note) : IRequest<string?>;

public class UpdatePosCustomerNoteCommandValidator : AbstractValidator<UpdatePosCustomerNoteCommand>
{
    public UpdatePosCustomerNoteCommandValidator()
    {
        RuleFor(command => command.CustomerId).NotEmpty();
        RuleFor(command => command.Note).MaximumLength(1000);
    }
}

public class UpdatePosCustomerNoteCommandHandler : IRequestHandler<UpdatePosCustomerNoteCommand, string?>
{
    private readonly IApplicationDbContext _dbContext;

    public UpdatePosCustomerNoteCommandHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<string?> Handle(UpdatePosCustomerNoteCommand request, CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .FirstOrDefaultAsync(entry => entry.Id == request.CustomerId, cancellationToken)
            ?? throw new KeyNotFoundException("مشتری مورد نظر یافت نشد.");

        customer.SetNotes(request.Note);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return customer.Notes;
    }
}
