using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Payments;

/// <summary>
/// Dynamically routes online checkout payments to the active default gateway
/// configured in Admin → روش‌های پرداخت و درگاه‌ها (Saman SEP, Sandbox, etc.),
/// so switching between Sandbox and live Saman SEP requires zero code changes.
/// </summary>
public sealed class DynamicPaymentGatewayRouter : IPaymentGateway
{
    private readonly IApplicationDbContext _dbContext;
    private readonly MockPaymentGateway _mockGateway;
    private readonly ISepPaymentService _sepPaymentService;

    public DynamicPaymentGatewayRouter(
        IApplicationDbContext dbContext,
        MockPaymentGateway mockGateway,
        ISepPaymentService sepPaymentService)
    {
        _dbContext = dbContext;
        _mockGateway = mockGateway;
        _sepPaymentService = sepPaymentService;
    }

    public async Task<PaymentRequestResult> RequestPaymentAsync(
        Guid orderId,
        decimal amount,
        string callbackUrl,
        string description,
        CancellationToken cancellationToken = default)
    {
        var activeGateway = await _dbContext.PaymentGatewayConfigs
            .AsNoTracking()
            .Where(g => g.IsEnabled)
            .OrderByDescending(g => g.IsDefault)
            .ThenBy(g => g.DisplayOrder)
            .ThenBy(g => g.Title)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeGateway is { ProviderType: PaymentGatewayProviderType.Saman, IsSandbox: false })
        {
            var order = await _dbContext.Orders
                .Include(o => o.Payments)
                .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

            if (order is not null)
            {
                Guid? splitPaymentId = null;
                if (order.IsSplitBill)
                {
                    // Extract payment={guid} if initiated by split-bill checkout
                    if (Uri.TryCreate(callbackUrl, UriKind.Absolute, out var cbUri))
                    {
                        var query = System.Web.HttpUtility.ParseQueryString(cbUri.Query);
                        if (Guid.TryParse(query["payment"], out var parsedPid))
                        {
                            splitPaymentId = parsedPid;
                        }
                    }
                }

                return await _sepPaymentService.RequestTokenAsync(
                    activeGateway,
                    order,
                    splitPaymentId,
                    amount,
                    order.CustomerPhone,
                    cancellationToken);
            }
        }

        return await _mockGateway.RequestPaymentAsync(orderId, amount, callbackUrl, description, cancellationToken);
    }

    public async Task<PaymentVerifyResult> VerifyPaymentAsync(
        string authority,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(authority))
        {
            var sepTx = await _dbContext.PaymentTransactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.ResNum == authority.Trim(), cancellationToken);

            if (sepTx is not null)
            {
                return sepTx.Status == PaymentTransactionStatus.Verified
                    ? new PaymentVerifyResult(true, sepTx.Rrn ?? sepTx.RefNum, "تراکنش درگاه سامان (سپ) با موفقیت تایید شده است.")
                    : new PaymentVerifyResult(false, sepTx.RefNum, sepTx.ErrorMessage ?? "تراکنش درگاه سامان تایید نشده است.");
            }
        }

        return await _mockGateway.VerifyPaymentAsync(authority, amount, cancellationToken);
    }
}
