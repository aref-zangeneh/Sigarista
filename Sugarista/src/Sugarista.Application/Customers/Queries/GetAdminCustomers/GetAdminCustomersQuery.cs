using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Extensions;
using Sugarista.Domain.Entities;

namespace Sugarista.Application.Customers.Queries.GetAdminCustomers;

public record GetAdminCustomersQuery(
    int Page = 1,
    int PageSize = 25,
    string? Search = null,
    bool? HasDebt = null)
    : IRequest<PaginatedList<AdminCustomerListItemDto>>;

public record AdminCustomerListItemDto(
    Guid Id,
    string PersianName,
    string PhoneNumber,
    string? Email,
    string? Notes,
    string FirstChannel,
    string LastChannel,
    bool IsActive,
    int TotalOrders,
    int PaidOrders,
    decimal TotalPaidAmount,
    decimal TotalTax,
    decimal AverageOrderValue,
    DateTimeOffset? FirstOrderAt,
    DateTimeOffset? LastOrderAt,
    decimal LoyaltyPoints,
    decimal TotalDebtAmount = 0m,
    int UnpaidOrdersCount = 0,
    DateTimeOffset? OldestUnpaidOrderAt = null);

public class GetAdminCustomersQueryHandler : IRequestHandler<GetAdminCustomersQuery, PaginatedList<AdminCustomerListItemDto>>
{
    private readonly IApplicationDbContext _dbContext;

    public GetAdminCustomersQueryHandler(IApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PaginatedList<AdminCustomerListItemDto>> Handle(
        GetAdminCustomersQuery request,
        CancellationToken cancellationToken)
    {
        var pagination = new PaginationQuery(request.Page, request.PageSize, request.Search);

        var query = _dbContext.Customers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(pagination.Search))
        {
            var search = pagination.Search.Trim().ToLowerInvariant();
            query = query.Where(customer =>
                customer.PersianName.ToLower().Contains(search) ||
                customer.PhoneNumber.Contains(search) ||
                (customer.Email ?? string.Empty).ToLower().Contains(search));
        }

        if (request.HasDebt == true)
        {
            query = query.Where(customer => customer.Orders.Any(order =>
                order.OrderKind == OrderKind.Standard &&
                (order.Status == OrderStatus.Held ||
                 order.Status == OrderStatus.PendingPayment ||
                 order.Status == OrderStatus.PartiallyPaid) &&
                order.TotalAmount > order.AmountPaid));
        }

        var ordered = request.HasDebt == true
            ? query
                .OrderByDescending(customer => customer.Orders
                    .Where(order =>
                        order.OrderKind == OrderKind.Standard &&
                        (order.Status == OrderStatus.Held ||
                         order.Status == OrderStatus.PendingPayment ||
                         order.Status == OrderStatus.PartiallyPaid) &&
                        order.TotalAmount > order.AmountPaid)
                    .Sum(order => (decimal?)(order.TotalAmount - order.AmountPaid)) ?? 0m)
                .ThenBy(customer => customer.PersianName)
            : query
                .OrderByDescending(customer => customer.Orders.Count(order => order.Status == OrderStatus.Paid))
                .ThenBy(customer => customer.PersianName);

        return await ordered
            .Select(customer => new AdminCustomerListItemDto(
                customer.Id,
                customer.PersianName,
                customer.PhoneNumber,
                customer.Email,
                customer.Notes,
                customer.FirstChannel,
                customer.LastChannel,
                customer.IsActive,
                customer.Orders.Count,
                customer.Orders.Count(order => order.Status == OrderStatus.Paid),
                customer.Orders.Where(order => order.Status == OrderStatus.Paid).Sum(order => order.TotalAmount),
                customer.Orders.Where(order => order.Status == OrderStatus.Paid).Sum(order => order.TaxTotal),
                customer.Orders.Any(order => order.Status == OrderStatus.Paid)
                    ? customer.Orders.Where(order => order.Status == OrderStatus.Paid).Average(order => order.TotalAmount)
                    : 0m,
                customer.Orders.Select(order => (DateTimeOffset?)order.CreatedAt).DefaultIfEmpty().Min(),
                customer.Orders.Select(order => (DateTimeOffset?)order.CreatedAt).DefaultIfEmpty().Max(),
                customer.LoyaltyPoints,
                customer.Orders
                    .Where(order =>
                        order.OrderKind == OrderKind.Standard &&
                        (order.Status == OrderStatus.Held ||
                         order.Status == OrderStatus.PendingPayment ||
                         order.Status == OrderStatus.PartiallyPaid) &&
                        order.TotalAmount > order.AmountPaid)
                    .Sum(order => (decimal?)(order.TotalAmount - order.AmountPaid)) ?? 0m,
                customer.Orders.Count(order =>
                    order.OrderKind == OrderKind.Standard &&
                    (order.Status == OrderStatus.Held ||
                     order.Status == OrderStatus.PendingPayment ||
                     order.Status == OrderStatus.PartiallyPaid) &&
                    order.TotalAmount > order.AmountPaid),
                customer.Orders
                    .Where(order =>
                        order.OrderKind == OrderKind.Standard &&
                        (order.Status == OrderStatus.Held ||
                         order.Status == OrderStatus.PendingPayment ||
                         order.Status == OrderStatus.PartiallyPaid) &&
                        order.TotalAmount > order.AmountPaid)
                    .Select(order => (DateTimeOffset?)order.CreatedAt)
                    .DefaultIfEmpty()
                    .Min()))
            .ToPaginatedListAsync(pagination, cancellationToken);
    }
}
