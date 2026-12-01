using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Orders.Commands.UpdateAdminOrder;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Orders.Commands.SetOrderAccountingExclusion;

public record SetOrderAccountingExclusionCommand(
    Guid OrderId,
    bool Exclude,
    string? Reason = null) : IRequest<AdminOrderDetailDto>;

public class SetOrderAccountingExclusionCommandValidator : AbstractValidator<SetOrderAccountingExclusionCommand>
{
    public SetOrderAccountingExclusionCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty();
        RuleFor(c => c.Reason).MaximumLength(300);
    }
}

public class SetOrderAccountingExclusionCommandHandler
    : IRequestHandler<SetOrderAccountingExclusionCommand, AdminOrderDetailDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService _accountingService;
    private readonly ICurrentUserService? _currentUserService;

    public SetOrderAccountingExclusionCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService accountingService,
        ICurrentUserService? currentUserService = null)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
        _currentUserService = currentUserService;
    }

    public async Task<AdminOrderDetailDto> Handle(
        SetOrderAccountingExclusionCommand request,
        CancellationToken cancellationToken)
    {
        if (_currentUserService is not null &&
            !_currentUserService.HasPermission(AdminPermissions.Accounting.Update))
        {
            throw new DomainException("شما مجوز تغییر وضعیت حسابداری سفارش را ندارید.");
        }
        var order = await _dbContext.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order was not found.");

        if (request.Exclude)
        {
            order.ExcludeFromAccounting(request.Reason);
            await _accountingService.RemoveOrderJournalEntriesAsync(order.Id, cancellationToken);
        }
        else
        {
            order.IncludeInAccounting();
            if (order.Status == OrderStatus.Paid)
            {
                await _accountingService.PostOrderPaymentAsync(order, cancellationToken);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return AdminOrderMapper.ToDetail(order);
    }
}
