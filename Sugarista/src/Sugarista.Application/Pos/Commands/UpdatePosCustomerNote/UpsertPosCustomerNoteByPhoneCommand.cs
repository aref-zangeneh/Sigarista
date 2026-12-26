using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Sms;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Pos.Commands.UpdatePosCustomerNote;

public record UpsertPosCustomerNoteByPhoneResultDto(
    Guid? CustomerId,
    string? Note,
    string NormalizedPhone,
    string? PersianName,
    bool CreatedNewCustomer);

public record UpsertPosCustomerNoteByPhoneCommand(
    string CustomerPhone,
    string? CustomerName,
    string? Note) : IRequest<UpsertPosCustomerNoteByPhoneResultDto>;

public class UpsertPosCustomerNoteByPhoneCommandValidator : AbstractValidator<UpsertPosCustomerNoteByPhoneCommand>
{
    public UpsertPosCustomerNoteByPhoneCommandValidator()
    {
        RuleFor(command => command.CustomerPhone)
            .NotEmpty()
            .WithMessage("وارد کردن شماره موبایل مشتری الزامی است.")
            .Must(phone => CustomerDirectoryService.NormalizePhone(phone).Length >= 4)
            .WithMessage("شماره موبایل مشتری معتبر نیست.");
        RuleFor(command => command.CustomerName).MaximumLength(150);
        RuleFor(command => command.Note).MaximumLength(1000);
    }
}

public class UpsertPosCustomerNoteByPhoneCommandHandler
    : IRequestHandler<UpsertPosCustomerNoteByPhoneCommand, UpsertPosCustomerNoteByPhoneResultDto>
{
    private readonly IApplicationDbContext _dbContext;

    public UpsertPosCustomerNoteByPhoneCommandHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<UpsertPosCustomerNoteByPhoneResultDto> Handle(
        UpsertPosCustomerNoteByPhoneCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedPhone = CustomerDirectoryService.NormalizePhone(request.CustomerPhone);
        if (string.IsNullOrWhiteSpace(normalizedPhone) || normalizedPhone.Length < 4)
        {
            throw new DomainException("شماره موبایل مشتری معتبر نیست.");
        }

        var trimmedNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var smsMobile = SmsTextUtilities.NormalizeMobile(normalizedPhone);
        var altPlusMobile = smsMobile is not null ? $"+{smsMobile}" : null;

        var existingBefore = await _dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                entry => entry.PhoneNumber == normalizedPhone ||
                         (smsMobile != null && (entry.PhoneNumber == smsMobile || entry.PhoneNumber == altPlusMobile)),
                cancellationToken);

        // Avoid creating a brand-new customer record solely to save an empty/cleared note.
        if (existingBefore is null && trimmedNote is null)
        {
            return new UpsertPosCustomerNoteByPhoneResultDto(
                CustomerId: null,
                Note: null,
                NormalizedPhone: normalizedPhone,
                PersianName: request.CustomerName?.Trim(),
                CreatedNewCustomer: false);
        }

        var customer = await CustomerDirectoryService.ResolveCustomerAsync(
            _dbContext,
            request.CustomerName,
            normalizedPhone,
            "POS",
            cancellationToken)
            ?? throw new DomainException("شماره موبایل مشتری معتبر نیست.");

        customer.SetNotes(trimmedNote);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new UpsertPosCustomerNoteByPhoneResultDto(
            CustomerId: customer.Id,
            Note: customer.Notes,
            NormalizedPhone: customer.PhoneNumber,
            PersianName: CustomerDirectoryService.IsMeaningfulCustomerName(customer.PersianName, customer.PhoneNumber)
                ? customer.PersianName
                : null,
            CreatedNewCustomer: existingBefore is null);
    }
}
