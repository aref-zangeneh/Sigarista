using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Affiliates.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.DeliveryMethods.Services;
using Sugarista.Application.Packaging.Services;
using Sugarista.Application.Discounts.Engine;
using Sugarista.Application.Discounts.Security;
using Sugarista.Application.DrinkBuilder;
using Sugarista.Application.Inventory.Services;
using Sugarista.Application.MenuItems.Bundles;
using Sugarista.Application.MenuItems.OptionGroups;
using Sugarista.Application.Orders;
using Sugarista.Application.Orders.Commands.CreateOrderCheckout;
using Sugarista.Application.Orders.Services;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Pos.Commands.UpsertPosOrder;

public enum PosOrderAction
{
    Hold,
    PayCash,
    PayCard,
    PayCardToCard,
    PayWallet,
    PaySplit,
    InternalUse,
    Complimentary
}

public record PosPaymentAllocationRequest(
    string Method,
    decimal Amount,
    string? Reference = null);

public record PosCustomPackagingLineRequest(
    Guid IngredientId,
    decimal Quantity);

public record PosSmartPackagingLineRequest(
    Guid IngredientId,
    string Scope,
    string Status,
    decimal SuggestedQuantity,
    decimal Quantity,
    decimal? ManualUnitPriceOverride = null,
    bool? IsChargeableOverride = null,
    bool IsSystemGenerated = true,
    bool IsManuallyModified = false,
    Guid? SourceRuleId = null,
    string? SourceReason = null,
    Guid? RelatedMenuItemId = null,
    string? Note = null);

public record PosOrderLineRequest(
    Guid MenuItemId,
    string? SizeKey,
    int Quantity,
    IReadOnlyCollection<Guid> ModifierIds,
    string? BaristaNote = null,
    string? PayerKey = null,
    string? PayerLabel = null,
    DrinkBuilderLineRequest? CustomDrink = null,
    IReadOnlyCollection<Guid>? OptionIds = null,
    bool IsComplimentary = false,
    string? ComplimentaryReason = null,
    int ComplimentaryQuantity = 0);

public record UpsertPosOrderCommand(
    Guid? OrderId,
    string? CustomerName,
    string? CustomerPhone,
    string? Note,
    string ServiceType,
    Guid? SalonTableId,
    IReadOnlyCollection<PosOrderLineRequest> Items,
    string Action,
    bool IsSplitBill = false,
    string? SplitBillMode = null,
    int? GuestCount = null,
    IReadOnlyCollection<CheckoutSplitShareRequest>? SplitShares = null,
    Guid? ServedByAdminUserId = null,
    Guid? DeliveryMethodId = null,
    bool PersonalCup = false,
    bool UseSubscription = false,
    string? OrderKind = null,
    string? ComplimentaryReason = null,
    bool ExcludeFromAccounting = false,
    string? ManualDiscountType = null,
    decimal? ManualDiscountValue = null,
    string? ManualDiscountReason = null,
    IReadOnlyCollection<PosPaymentAllocationRequest>? PaymentAllocations = null,
    string? PaymentReference = null,
    string? DiscountCode = null,
    int RedeemPoints = 0,
    string? ManagerNote = null,
    IReadOnlyCollection<PosCustomPackagingLineRequest>? CustomPackagings = null,
    decimal? CustomPackagingFee = null,
    IReadOnlyCollection<PosSmartPackagingLineRequest>? SmartPackagings = null,
    IReadOnlyCollection<Guid>? SettleDebtOrderIds = null,
    decimal? ManualExtraAmount = null,
    string? ManualExtraReason = null,
    IReadOnlyCollection<string>? ExcludedAutoDiscounts = null) : IRequest<UpsertPosOrderResultDto>;

public static class PosAutoDiscountExclusions
{
    public const string Stamp = "stamp";
    public const string Tier = "tier";
    public const string Birthday = "birthday";
    public const string Group = "group";
    public const string AllCampaigns = "all_campaigns";
    public const string CampaignPrefix = "campaign:";

    public static string ForCampaign(Guid discountId) => $"{CampaignPrefix}{discountId:D}";

    public static HashSet<string> Normalize(IReadOnlyCollection<string>? keys)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (keys is null)
        {
            return set;
        }

        foreach (var raw in keys)
        {
            var trimmed = raw?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                set.Add(trimmed);
            }
        }

        return set;
    }

    public static bool IsCampaignExcluded(HashSet<string> excluded, Guid? discountId) =>
        excluded.Contains(AllCampaigns) ||
        (discountId.HasValue && excluded.Contains(ForCampaign(discountId.Value)));
}

public class UpsertPosOrderCommandValidator : AbstractValidator<UpsertPosOrderCommand>
{
    public UpsertPosOrderCommandValidator()
    {
        RuleFor(c => c.Items).NotEmpty().WithMessage("At least one item is required.");
        RuleForEach(c => c.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.MenuItemId).NotEmpty();
            item.RuleFor(i => i.Quantity).GreaterThan(0);
            item.RuleFor(i => i.BaristaNote).MaximumLength(500);
            item.RuleFor(i => i.ComplimentaryReason).MaximumLength(250);
            item.RuleFor(i => i.ComplimentaryQuantity)
                .GreaterThanOrEqualTo(0)
                .Must((i, compQty) => compQty <= i.Quantity)
                .WithMessage("تعداد آیتم رایگان نمی‌تواند از تعداد کل آیتم بیشتر باشد.");
        });
        RuleFor(c => c.ServiceType)
            .Must(value => Enum.TryParse<PosServiceType>(value, true, out _))
            .WithMessage("Service type must be DineIn or TakeAway.");
        RuleFor(c => c.Action)
            .Must(value => Enum.TryParse<PosOrderAction>(value, true, out _))
            .WithMessage("Action must be Hold, PayCash, PayCard, PayCardToCard, PayWallet, PaySplit, InternalUse, or Complimentary.");
        RuleFor(c => c.OrderKind)
            .Must(value => string.IsNullOrWhiteSpace(value) || Enum.TryParse<OrderKind>(value, true, out _))
            .WithMessage("OrderKind must be Standard, InternalUse, or Complimentary.");
        RuleFor(c => c.ComplimentaryReason).MaximumLength(300);
        RuleFor(c => c.Note).MaximumLength(500);
        RuleFor(c => c.ManagerNote).MaximumLength(1000);
        RuleFor(c => c.PaymentReference).MaximumLength(100);
        RuleFor(c => c.DiscountCode).MaximumLength(64);
        RuleFor(c => c.RedeemPoints).GreaterThanOrEqualTo(0);
        RuleFor(c => c.ManualDiscountType)
            .Must(value => string.IsNullOrWhiteSpace(value) || Enum.TryParse<ManualDiscountType>(value, true, out _))
            .WithMessage("ManualDiscountType must be Amount or Percent.");
        RuleFor(c => c.ManualDiscountValue)
            .GreaterThanOrEqualTo(0m)
            .When(c => c.ManualDiscountValue.HasValue)
            .WithMessage("Manual discount value cannot be negative.");
        RuleFor(c => c.ManualDiscountValue)
            .LessThanOrEqualTo(100m)
            .When(c => c.ManualDiscountValue.HasValue &&
                string.Equals(c.ManualDiscountType, nameof(Domain.Entities.ManualDiscountType.Percent), StringComparison.OrdinalIgnoreCase))
            .WithMessage("Manual discount percentage cannot exceed 100.");
        RuleFor(c => c.ManualDiscountReason).MaximumLength(300);

        When(c => string.Equals(c.Action, nameof(PosOrderAction.PaySplit), StringComparison.OrdinalIgnoreCase), () =>
        {
            RuleFor(c => c.PaymentAllocations)
                .NotEmpty()
                .WithMessage("در پرداخت ترکیبی باید حداقل یک ردیف پرداخت ثبت شود.");

            RuleForEach(c => c.PaymentAllocations!).ChildRules(leg =>
            {
                leg.RuleFor(l => l.Method)
                    .NotEmpty()
                    .Must(IsAllowedPosTenderMethod)
                    .WithMessage("روش پرداخت باید نقدی (Cash)، کارت‌خوان (Card)، کارت به کارت (CardToCard) یا کیف پول (Wallet) باشد.");
                leg.RuleFor(l => l.Amount)
                    .GreaterThan(0m)
                    .WithMessage("مبلغ هر ردیف پرداخت ترکیبی باید بزرگ‌تر از صفر باشد.");
                leg.RuleFor(l => l.Reference).MaximumLength(100);
            });
        });
    }

    private static bool IsAllowedPosTenderMethod(string? method) =>
        Enum.TryParse<PosPaymentMethod>(method, true, out var parsed) &&
        parsed is PosPaymentMethod.Cash or PosPaymentMethod.Card or PosPaymentMethod.CardToCard or PosPaymentMethod.Wallet;
}

public class UpsertPosOrderCommandHandler : IRequestHandler<UpsertPosOrderCommand, UpsertPosOrderResultDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService _accountingService;
    private readonly IPrintJobService _printJobService;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILoyaltyService _loyaltyService;
    private readonly IDiscountEngine _discountEngine;
    private readonly IAffiliateTrackingService? _affiliateTrackingService;

    public UpsertPosOrderCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService accountingService,
        IPrintJobService printJobService,
        ICurrentUserService currentUserService,
        ILoyaltyService loyaltyService,
        IDiscountEngine discountEngine,
        IAffiliateTrackingService? affiliateTrackingService = null)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
        _printJobService = printJobService;
        _currentUserService = currentUserService;
        _loyaltyService = loyaltyService;
        _discountEngine = discountEngine;
        _affiliateTrackingService = affiliateTrackingService;
    }

    public async Task<UpsertPosOrderResultDto> Handle(UpsertPosOrderCommand request, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PosOrderAction>(request.Action, true, out var action))
        {
            throw new InvalidOperationException("Invalid POS action.");
        }

        if (!Enum.TryParse<PosServiceType>(request.ServiceType, true, out var serviceType))
        {
            throw new InvalidOperationException("Invalid service type.");
        }

        var canManageManagerNote = _currentUserService.HasPermission(AdminPermissions.Pos.ManagerNote);
        if (!canManageManagerNote && !string.IsNullOrWhiteSpace(request.ManagerNote))
        {
            throw new DomainException("شما مجوز ثبت یا ویرایش یادداشت مدیریت را ندارید.");
        }

        var isComplimentaryOrInternal =
            action is PosOrderAction.InternalUse or PosOrderAction.Complimentary ||
            string.Equals(request.OrderKind, nameof(OrderKind.InternalUse), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.OrderKind, nameof(OrderKind.Complimentary), StringComparison.OrdinalIgnoreCase);
        if (isComplimentaryOrInternal &&
            !_currentUserService.HasPermission(AdminPermissions.Pos.ApplyManualDiscount) &&
            !_currentUserService.HasPermission(AdminPermissions.Accounting.Update))
        {
            throw new DomainException("شما مجوز ثبت سفارش رایگان یا مصرف داخلی را ندارید.");
        }

        if (request.ExcludeFromAccounting &&
            !_currentUserService.HasPermission(AdminPermissions.Accounting.Update))
        {
            throw new DomainException("شما مجوز ثبت سفارش خارج از حسابداری را ندارید.");
        }

        var excludedAutoDiscounts = PosAutoDiscountExclusions.Normalize(request.ExcludedAutoDiscounts);
        if (excludedAutoDiscounts.Count > 0 &&
            !_currentUserService.IsSuperAdmin &&
            !_currentUserService.HasPermission(AdminPermissions.Pos.ApplyManualDiscount) &&
            !_currentUserService.HasPermission(AdminPermissions.Discounts.Update))
        {
            throw new DomainException("شما مجوز حذف یا لغو تخفیف‌های خودکار در صندوق را ندارید.");
        }

        var splitBillMode = ResolveSplitBillMode(request);
        var isSplitBill = splitBillMode != SplitBillMode.Single;
        var resolvedLines = await ResolveLinesAsync(request.Items, cancellationToken);
        var itemsTotal = resolvedLines.Sum(line => line.resolved.UnitPrice * Math.Max(0, line.resolved.Quantity - line.compQty));
        var taxTotal = resolvedLines.Sum(line =>
            Math.Round(line.resolved.UnitPrice * Math.Max(0, line.resolved.Quantity - line.compQty) * line.resolved.TaxPercent / 100m, 2));

        Domain.Entities.DeliveryMethod? deliveryMethod = null;
        if (request.DeliveryMethodId.HasValue)
        {
            deliveryMethod = await _dbContext.DeliveryMethods
                .FirstOrDefaultAsync(method => method.Id == request.DeliveryMethodId.Value, cancellationToken)
                ?? throw new KeyNotFoundException("Delivery method was not found.");

            if (!deliveryMethod.IsActive)
            {
                throw new InvalidOperationException($"Delivery method '{deliveryMethod.PersianName}' is inactive.");
            }
        }

        OrderPackagingCalculationResult? smartPackagingCalc = null;
        if (request.SmartPackagings is { Count: > 0 })
        {
            smartPackagingCalc = await EvaluateSmartPackagingForPosOrderAsync(request.SmartPackagings, cancellationToken);
        }

        var customPackagingFee = smartPackagingCalc is not null
            ? smartPackagingCalc.TotalCustomerCharge
            : (serviceType == PosServiceType.TakeAway && request.CustomPackagingFee is > 0m
                ? Math.Round(request.CustomPackagingFee.Value, 2, MidpointRounding.AwayFromZero)
                : 0m);
        var isNonRevenueForExtra = action is PosOrderAction.InternalUse or PosOrderAction.Complimentary
            || (request.OrderKind != null &&
                (string.Equals(request.OrderKind, "InternalUse", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(request.OrderKind, "Complimentary", StringComparison.OrdinalIgnoreCase)));
        var manualExtraAmount = !isNonRevenueForExtra && request.ManualExtraAmount is > 0m
            ? Math.Round(request.ManualExtraAmount!.Value, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var manualExtraReason = string.IsNullOrWhiteSpace(request.ManualExtraReason)
            ? null
            : request.ManualExtraReason.Trim();
        var deliveryFee = (deliveryMethod?.DeliveryFee ?? 0m) + customPackagingFee + manualExtraAmount;
        var totalAmount = itemsTotal + deliveryFee + taxTotal;

        var customer = await CustomerDirectoryService.ResolveCustomerAsync(
            _dbContext,
            request.CustomerName,
            request.CustomerPhone,
            "pos",
            cancellationToken);

        var normalizedPhone = CustomerDirectoryService.NormalizePhone(request.CustomerPhone);
        var effectivePhone = customer?.PhoneNumber ?? (string.IsNullOrWhiteSpace(normalizedPhone) ? null : normalizedPhone);
        var effectiveName = !string.IsNullOrWhiteSpace(request.CustomerName)
            ? request.CustomerName.Trim()
            : customer is not null && CustomerDirectoryService.IsMeaningfulCustomerName(customer.PersianName, customer.PhoneNumber)
                ? customer.PersianName
                : null;

        var tableSessionId = await ResolveTableSessionIdAsync(request.SalonTableId, serviceType, cancellationToken);

        Order order;
        if (request.OrderId.HasValue)
        {
            order = await _dbContext.Orders
                .Include(o => o.Lines)
                .Include(o => o.Payments)
                .Include(o => o.SplitShares)
                .FirstOrDefaultAsync(o => o.Id == request.OrderId.Value, cancellationToken)
                ?? throw new KeyNotFoundException("Order was not found.");

            if (order.Channel != OrderChannel.Pos)
            {
                throw new InvalidOperationException("Only POS orders can be edited here.");
            }

            if (order.Status is OrderStatus.Cancelled or OrderStatus.Failed or OrderStatus.Paid)
            {
                throw new InvalidOperationException($"Order in status '{order.Status}' cannot be modified.");
            }

            await ReplaceLinesAsync(order, resolvedLines, cancellationToken);
            ReplaceSplitShares(order, request, splitBillMode, isSplitBill);
            order.RecalculateTotal();
        }
        else
        {
            var trackingCode = await OrderTrackingCodeGenerator.GenerateAsync(_dbContext, cancellationToken);
            order = Order.CreatePosDraft(
                trackingCode,
                effectiveName,
                effectivePhone,
                request.Note,
                totalAmount,
                serviceType,
                request.SalonTableId,
                tableSessionId,
                request.ServedByAdminUserId,
                splitBillMode,
                request.GuestCount);

            foreach (var (resolved, lineRequest, snapshot, optionSnapshot, bundleSnapshotJson, originalUnitPrice, compQty) in resolvedLines)
            {
                order.AddLine(CreateLine(order.Id, resolved, lineRequest, snapshot, optionSnapshot, bundleSnapshotJson, originalUnitPrice, compQty));
            }

            if (isSplitBill && request.SplitShares is { Count: > 0 })
            {
                AddSplitShares(order, request.SplitShares);
            }

            _dbContext.Orders.Add(order);
        }

        order.UpdateCustomerForPos(effectiveName, effectivePhone, request.Note);
        if (manualExtraAmount > 0m)
        {
            var extraLabel = manualExtraReason is not null
                ? $"مبلغ اضافه دستی ({manualExtraReason}): {manualExtraAmount:N0} تومان"
                : $"مبلغ اضافه دستی: {manualExtraAmount:N0} تومان";
            order.AppendNote(extraLabel);
            order.AppendManagerNote(extraLabel);
        }
        if (canManageManagerNote && request.ManagerNote is not null)
        {
            order.SetManagerNote(request.ManagerNote);
        }

        order.ConfigurePos(
            OrderChannel.Pos,
            serviceType,
            request.SalonTableId,
            tableSessionId,
            request.ServedByAdminUserId);

        if (order.PackagingDeducted && order.DeliveryMethodId != deliveryMethod?.Id)
        {
            await DeliveryMethodInventoryService.RestoreForOrderAsync(_dbContext, order, cancellationToken);
        }

        order.ApplyDeliveryMethod(deliveryMethod?.Id, deliveryFee);
        order.AssignCustomer(customer?.Id);

        var siteSettings = await _dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        if (request.OrderId.HasValue)
        {
            var existingDiscounts = await _dbContext.OrderDiscounts
                .Where(discount => discount.OrderId == order.Id)
                .ToListAsync(cancellationToken);

            foreach (var existingDiscount in existingDiscounts)
            {
                order.Discounts.Remove(existingDiscount);
            }

            if (existingDiscounts.Count > 0)
            {
                _dbContext.OrderDiscounts.RemoveRange(existingDiscounts);
            }
        }

        var isNonRevenueAction = action is PosOrderAction.InternalUse or PosOrderAction.Complimentary;
        var isPaidRevenueAction = action is PosOrderAction.PayCash or PosOrderAction.PayCard or PosOrderAction.PayCardToCard or PosOrderAction.PayWallet or PosOrderAction.PaySplit;
        var resolvedOrderKind = action switch
        {
            PosOrderAction.InternalUse => Domain.Entities.OrderKind.InternalUse,
            PosOrderAction.Complimentary => Domain.Entities.OrderKind.Complimentary,
            _ => !string.IsNullOrWhiteSpace(request.OrderKind) &&
                 Enum.TryParse<Domain.Entities.OrderKind>(request.OrderKind, true, out var parsedKind)
                ? parsedKind
                : Domain.Entities.OrderKind.Standard
        };

        var adjustedCodeApplications = new List<DiscountApplication>();
        AffiliateCouponResolution? posAffiliateCoupon = null;
        var posCategoryByMenuItem = resolvedLines
            .GroupBy(line => line.resolved.MenuItemId)
            .ToDictionary(group => group.Key, group => group.First().resolved.CategoryId);

        if (!isNonRevenueAction)
        {
            var remainingDailyCap = await DiscountDailyCapService.GetRemainingAllowanceAsync(
                _dbContext,
                siteSettings,
                customer?.Id,
                siteSettings?.TimeZoneId,
                DateTimeOffset.UtcNow,
                request.OrderId,
                cancellationToken);

            var discountTracker = new OrderDiscountTracker(
                order,
                customer?.Id,
                remainingDailyCap,
                _dbContext.OrderDiscounts);

            var categoryByMenuItem = resolvedLines
                .GroupBy(line => line.resolved.MenuItemId)
                .ToDictionary(group => group.Key, group => (Guid?)group.First().resolved.CategoryId);

            // 1. Discount Engine (automatic POS campaigns + optional promo code)
            var requestedDiscountCode = string.IsNullOrWhiteSpace(request.DiscountCode)
                ? null
                : Discount.NormalizeCode(request.DiscountCode);

            var customerGroups = new List<DiscountCustomerGroup>();
            if (customer is not null)
            {
                var hasPriorPaidOrders = await _dbContext.Orders
                    .AnyAsync(o => o.CustomerId == customer.Id && o.Id != order.Id && o.Status == OrderStatus.Paid, cancellationToken);
                customerGroups.Add(hasPriorPaidOrders
                    ? DiscountCustomerGroup.Returning
                    : DiscountCustomerGroup.New);
            }

            var discountLines = resolvedLines
                .Where(entry => entry.resolved.Quantity - entry.compQty > 0)
                .Select(entry => new DiscountLineInput(
                    entry.resolved.MenuItemId,
                    entry.resolved.CategoryId,
                    entry.resolved.PersianName,
                    entry.resolved.SizeKey,
                    entry.resolved.Quantity - entry.compQty,
                    entry.resolved.UnitPrice,
                    entry.request.PayerKey))
                .ToList();

            var discountEvaluation = await _discountEngine.EvaluateAsync(
                new DiscountEvaluationContext(
                    discountLines,
                    DeliveryFee: deliveryFee,
                    Code: requestedDiscountCode,
                    CustomerId: customer?.Id,
                    CustomerGroups: customerGroups,
                    Now: DateTimeOffset.UtcNow,
                    Channel: "pos",
                    IsOnlinePayment: false,
                    TimeZoneId: siteSettings?.TimeZoneId ?? "Asia/Tehran"),
                cancellationToken);

            var posItemsGrossSubtotal = discountLines.Sum(line => line.UnitPrice * line.Quantity);
            if (requestedDiscountCode is not null && _affiliateTrackingService is not null)
            {
                posAffiliateCoupon = await _affiliateTrackingService.TryResolveCouponAsync(
                    requestedDiscountCode,
                    posItemsGrossSubtotal,
                    customer?.Id,
                    throwOnInvalidCoupon: true,
                    cancellationToken,
                    customerPhone: request.CustomerPhone);
            }

            if (requestedDiscountCode is not null &&
                posAffiliateCoupon is null &&
                discountEvaluation.Applications.Count == 0 &&
                discountEvaluation.Rejections.Count > 0)
            {
                throw new DomainException(
                    discountEvaluation.CodeRejection?.Message ?? "این کد تخفیف معتبر نیست.");
            }

            foreach (var application in discountEvaluation.Applications)
            {
                // Guard: if the same code matched an AffiliateCoupon, never double-apply it via regular Discounts!
                if (posAffiliateCoupon is not null &&
                    !string.IsNullOrWhiteSpace(application.Code) &&
                    string.Equals(application.Code, posAffiliateCoupon.Code, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Allow authorized admins to explicitly exclude/revert auto-applied campaign discounts
                if (string.IsNullOrWhiteSpace(application.Code) &&
                    PosAutoDiscountExclusions.IsCampaignExcluded(excludedAutoDiscounts, application.DiscountId))
                {
                    continue;
                }

                var scopes = application.LineShares
                    .GroupBy(share => categoryByMenuItem.GetValueOrDefault(share.MenuItemId))
                    .Select(group => new DiscountScopeAmount(group.Key, group.Sum(share => share.Amount)))
                    .ToList();

                var applied = discountTracker.Apply(
                    OrderDiscountKind.Code,
                    application.Name,
                    application.Amount,
                    application.DiscountId,
                    application.Code,
                    scopes);

                if (applied > 0)
                {
                    adjustedCodeApplications.Add(application with { Amount = applied });
                }
            }

            if (posAffiliateCoupon is not null && posAffiliateCoupon.DiscountAmount > 0m)
            {
                discountTracker.Apply(
                    OrderDiscountKind.Code,
                    $"کد معرف {posAffiliateCoupon.Code}",
                    posAffiliateCoupon.DiscountAmount,
                    discountId: null,
                    code: posAffiliateCoupon.Code,
                    scopes: null);
            }

            if (requestedDiscountCode is not null &&
                posAffiliateCoupon is null &&
                discountEvaluation.Applications.Count > 0 &&
                adjustedCodeApplications.Count == 0)
            {
                throw new DomainException("سقف تخفیف روزانهٔ این مشتری تکمیل شده است.");
            }

            // 2. Loyalty Points Redemption (only burned at final payment, not on Hold)
            if (isPaidRevenueAction &&
                request.RedeemPoints > 0 &&
                customer is not null &&
                siteSettings is { LoyaltyEnabled: true } &&
                siteSettings.LoyaltyRedeemTomanPerPoint > 0)
            {
                var points = Math.Min(request.RedeemPoints, (int)Math.Floor(customer.LoyaltyPoints));
                var maxPointsByOrder = (int)Math.Floor(order.TotalAmount / siteSettings.LoyaltyRedeemTomanPerPoint);
                points = Math.Min(points, maxPointsByOrder);
                if (discountTracker.RemainingCap is { } loyaltyCap)
                {
                    var maxPointsByCap = (int)Math.Floor(loyaltyCap / siteSettings.LoyaltyRedeemTomanPerPoint);
                    points = Math.Min(points, maxPointsByCap);
                }

                if (points > 0)
                {
                    var loyaltyDiscount = points * siteSettings.LoyaltyRedeemTomanPerPoint;
                    var appliedLoyalty = discountTracker.Apply(
                        OrderDiscountKind.LoyaltyPoints,
                        "امتیاز باشگاه مشتریان",
                        loyaltyDiscount);

                    if (appliedLoyalty > 0)
                    {
                        customer.DeductLoyaltyPoints(points);
                        _dbContext.LoyaltyTransactions.Add(new LoyaltyTransaction(
                            customer.Id,
                            LoyaltyTransactionType.Redeem,
                            -points,
                            customer.LoyaltyPoints,
                            $"مصرف امتیاز در سفارش صندوق {order.TrackingCode}",
                            order.Id,
                            null));
                    }
                }
            }

            // 3. Stamp Card Reward (only burned at final payment when no manual discount code was typed and not excluded by admin)
            if (isPaidRevenueAction &&
                !excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Stamp) &&
                string.IsNullOrWhiteSpace(request.DiscountCode) &&
                customer is not null &&
                siteSettings is { StampCardEnabled: true } &&
                siteSettings.StampCardRewardPercent > 0)
            {
                var stampPercent = await StampCardService.SpendActiveRewardAsync(_dbContext, customer, order.Id, cancellationToken);
                if (stampPercent > 0)
                {
                    var stampDiscount = Math.Round(itemsTotal * stampPercent / 100m, 0, MidpointRounding.AwayFromZero);
                    if (stampDiscount > 0)
                    {
                        discountTracker.Apply(OrderDiscountKind.StampCard, "پاداش کارت مهر", stampDiscount);
                    }
                }
            }

            // 4. Membership Tier Standing Discount
            if (!excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Tier) &&
                customer is not null &&
                siteSettings is { MembershipTiersEnabled: true } &&
                customer.MembershipTierId is not null)
            {
                var tier = await _dbContext.MembershipTiers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(entry => entry.Id == customer.MembershipTierId, cancellationToken);
                if (tier is { IsEnabled: true } && tier.DiscountPercent > 0)
                {
                    var tierDiscount = Math.Round(itemsTotal * tier.DiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
                    if (tierDiscount > 0)
                    {
                        discountTracker.Apply(OrderDiscountKind.Tier, tier.Name, tierDiscount);
                    }
                }
            }

            // 5. Birthday Automatic Benefit
            if (!excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Birthday) &&
                customer is not null &&
                siteSettings is { BirthdayDiscountEnabled: true, BirthdayDiscountMode: BirthdayDiscountMode.Automatic } &&
                siteSettings.BirthdayDiscountPercent > 0 &&
                customer.DateOfBirth is not null &&
                BirthdayDiscountService.IsBirthdayActive(customer.DateOfBirth.Value, siteSettings.BirthdayDiscountWindowDays))
            {
                var birthdayDiscount = Math.Round(itemsTotal * siteSettings.BirthdayDiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
                if (birthdayDiscount > 0)
                {
                    discountTracker.Apply(OrderDiscountKind.Birthday, "هدیهٔ تولد", birthdayDiscount);
                }
            }

            // 6. Customer Group Standing Discount
            if (!excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Group) &&
                customer is not null)
            {
                var groupMembership = await CustomerGroupService.GetActiveMembershipAsync(
                    _dbContext, customer.Id, cancellationToken);
                if (groupMembership is { } membership && membership.Group.DiscountPercent > 0)
                {
                    var groupDiscount = Math.Round(itemsTotal * membership.Group.DiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
                    if (groupDiscount > 0)
                    {
                        discountTracker.Apply(
                            OrderDiscountKind.Group,
                            membership.Group.Name,
                            groupDiscount);
                    }
                }
            }

            // 7. Personal Cup Discount
            if (request.PersonalCup &&
                siteSettings is { PersonalCupDiscountEnabled: true } &&
                siteSettings.PersonalCupDiscountAmount > 0)
            {
                var cupCategories = SubscriptionService.ParseCategoryIds(siteSettings.PersonalCupCategoryIds);
                var eligibleLines = resolvedLines
                    .Where(line => cupCategories.Count == 0 || cupCategories.Contains(line.resolved.CategoryId))
                    .ToList();
                var eligibleAmount = eligibleLines.Sum(line => line.resolved.UnitPrice * Math.Max(0, line.resolved.Quantity - line.compQty));
                var cupDiscount = Math.Min(siteSettings.PersonalCupDiscountAmount, eligibleAmount);
                if (cupDiscount > 0)
                {
                    var cupScopes = eligibleLines
                        .GroupBy(line => line.resolved.CategoryId)
                        .Select(group => new DiscountScopeAmount(
                            group.Key,
                            group.Sum(line => line.resolved.UnitPrice * Math.Max(0, line.resolved.Quantity - line.compQty))))
                        .ToList();

                    discountTracker.Apply(
                        OrderDiscountKind.Cup,
                        "لیوان شخصی",
                        cupDiscount,
                        scopes: cupScopes);
                }
            }

            // 8. Monthly Subscription (burned only at final payment)
            if (request.UseSubscription &&
                customer is not null &&
                order.TotalAmount > 0 &&
                isPaidRevenueAction)
            {
                var subscription = await SubscriptionService.GetActiveAsync(
                    _dbContext, customer.Id, cancellationToken);
                if (subscription is not null)
                {
                    var plan = SubscriptionService.PlanRedemption(
                        subscription,
                        resolvedLines
                            .Where(line => line.resolved.Quantity - line.compQty > 0)
                            .Select(line => (
                                line.resolved.MenuItemId,
                                line.resolved.Quantity - line.compQty,
                                line.resolved.UnitPrice,
                                (IReadOnlyCollection<Guid>)new[] { line.resolved.CategoryId })));

                    var unitsToConsume = 0;
                    foreach (var unit in plan.Units)
                    {
                        var quantity = unit.Quantity;

                        if (discountTracker.RemainingCap is { } unitCap && unit.UnitPrice > 0)
                        {
                            quantity = Math.Min(
                                quantity,
                                (int)Math.Floor(unitCap / unit.UnitPrice));
                        }

                        if (quantity <= 0)
                        {
                            continue;
                        }

                        var unitAmount = unit.UnitPrice * quantity;
                        var applied = discountTracker.Apply(
                            OrderDiscountKind.Subscription,
                            "اشتراک ماهانه",
                            unitAmount,
                            scopes:
                            [
                                new DiscountScopeAmount(
                                    categoryByMenuItem.GetValueOrDefault(unit.MenuItemId),
                                    unitAmount)
                            ]);

                        if (applied <= 0)
                        {
                            continue;
                        }

                        unitsToConsume += quantity;
                    }

                    if (unitsToConsume > 0)
                    {
                        subscription.Consume(unitsToConsume, DateOnly.FromDateTime(DateTime.UtcNow));
                    }
                }
            }

            // 9. Authorized Manual POS Discount
            if (request.ManualDiscountValue is > 0m)
            {
                if (!_currentUserService.HasPermission(AdminPermissions.Pos.ApplyManualDiscount))
                {
                    throw new DomainException("شما مجوز اعمال تخفیف دلخواه روی سفارش در صندوق فروش را ندارید.");
                }

                var parsedManualType = ManualDiscountType.Amount;
                if (!string.IsNullOrWhiteSpace(request.ManualDiscountType) &&
                    !Enum.TryParse<ManualDiscountType>(request.ManualDiscountType, true, out parsedManualType))
                {
                    throw new DomainException("نوع تخفیف دلخواه نامعتبر است.");
                }

                var appliedBy = await ResolveAdminDisplayNameAsync(request.ServedByAdminUserId, cancellationToken);
                var appliedManual = order.ApplyManualDiscount(
                    parsedManualType,
                    request.ManualDiscountValue.Value,
                    request.ManualDiscountReason,
                    appliedBy);

                if (appliedManual > 0m)
                {
                    var label = BuildManualDiscountLabel(
                        parsedManualType,
                        request.ManualDiscountValue.Value,
                        request.ManualDiscountReason);
                    var manualRow = new OrderDiscount(
                        order.Id,
                        customer?.Id,
                        OrderDiscountKind.ManualPos,
                        label,
                        appliedManual);
                    order.Discounts.Add(manualRow);
                    _dbContext.OrderDiscounts.Add(manualRow);
                }
            }
        }

        if (!isNonRevenueAction)
        {
            ValidateSplitBill(request, splitBillMode, order.TotalAmount);
        }

        if (request.ExcludeFromAccounting)
        {
            order.ExcludeFromAccounting(
                string.IsNullOrWhiteSpace(request.ComplimentaryReason)
                    ? "خارج از حسابداری (صندوق)"
                    : request.ComplimentaryReason);
        }

        var settledDebtSummaries = new List<PosSettledDebtSummaryDto>();
        var debtOrdersToSettle = new List<(Order DebtOrder, decimal RemainingAmount, string ItemsSummary)>();

        if (isPaidRevenueAction && request.SettleDebtOrderIds is { Count: > 0 })
        {
            var distinctDebtIds = request.SettleDebtOrderIds
                .Where(id => id != Guid.Empty && id != order.Id)
                .Distinct()
                .ToList();

            if (distinctDebtIds.Count > 0)
            {
                var loadedDebts = await _dbContext.Orders
                    .Include(o => o.Lines)
                    .Include(o => o.Payments)
                    .Where(o => distinctDebtIds.Contains(o.Id))
                    .ToListAsync(cancellationToken);

                foreach (var debtOrder in loadedDebts)
                {
                    if (debtOrder.OrderKind != OrderKind.Standard ||
                        debtOrder.Status is not (OrderStatus.Held or OrderStatus.PendingPayment or OrderStatus.PartiallyPaid) ||
                        debtOrder.TotalAmount <= debtOrder.AmountPaid)
                    {
                        throw new DomainException($"سفارش #{debtOrder.TrackingCode} قابل تسویه نیست یا قبلاً تسویه شده است.");
                    }

                    var belongsToCustomer =
                        (customer is not null && debtOrder.CustomerId == customer.Id) ||
                        (!string.IsNullOrWhiteSpace(effectivePhone) &&
                         string.Equals(debtOrder.CustomerPhone, effectivePhone, StringComparison.OrdinalIgnoreCase));

                    if (!belongsToCustomer && (customer is not null || !string.IsNullOrWhiteSpace(effectivePhone)))
                    {
                        throw new DomainException($"سفارش بدهکار #{debtOrder.TrackingCode} متعلق به این مشتری نیست.");
                    }

                    var remaining = Math.Round(debtOrder.TotalAmount - debtOrder.AmountPaid, 2, MidpointRounding.AwayFromZero);
                    var itemsSummary = debtOrder.Lines.Count == 0
                        ? "سفارش بدون ردیف"
                        : string.Join("، ", debtOrder.Lines.Take(4).Select(l => $"{l.Quantity}× {l.PersianName}"))
                          + (debtOrder.Lines.Count > 4 ? $" (+{debtOrder.Lines.Count - 4})" : string.Empty);

                    debtOrdersToSettle.Add((debtOrder, remaining, itemsSummary));
                }
            }
        }

        var totalDebtToSettle = debtOrdersToSettle.Sum(x => x.RemainingAmount);
        var effectiveSettlementTime = DateTimeOffset.UtcNow;
        var settlementCashierName = (debtOrdersToSettle.Count > 0 || (request.OrderId.HasValue && isPaidRevenueAction))
            ? await ResolveAdminDisplayNameAsync(request.ServedByAdminUserId, cancellationToken)
            : null;
        var tehranOffset = TimeSpan.FromHours(3.5);
        var persianCalendar = new System.Globalization.PersianCalendar();
        string FormatShamsi(DateTimeOffset dto)
        {
            var local = dto.ToOffset(tehranOffset);
            return $"{persianCalendar.GetYear(local.DateTime):0000}/{persianCalendar.GetMonth(local.DateTime):00}/{persianCalendar.GetDayOfMonth(local.DateTime):00} {local.Hour:00}:{local.Minute:00}";
        }

        switch (action)
        {
            case PosOrderAction.Hold:
                order.ConfigureOrderKind(resolvedOrderKind, request.ComplimentaryReason);
                order.Hold();
                // Reserve stock immediately when an order is placed on Hold so held items
                // cannot be oversold. Editing replaces/reconciles cleanly via ReplaceLinesAsync,
                // cancelling restores all reserved stock, and paying finalizes without double-deducting.
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;

            case PosOrderAction.PayCash:
                RecordSinglePosPayment(order, PosPaymentMethod.Cash, request.PaymentReference);
                SettleAttachedDebtsSingleMethod(debtOrdersToSettle, PosPaymentMethod.Cash, request.PaymentReference);
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;

            case PosOrderAction.PayCard:
                RecordSinglePosPayment(order, PosPaymentMethod.Card, request.PaymentReference);
                SettleAttachedDebtsSingleMethod(debtOrdersToSettle, PosPaymentMethod.Card, request.PaymentReference);
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;

            case PosOrderAction.PayCardToCard:
                RecordSinglePosPayment(order, PosPaymentMethod.CardToCard, request.PaymentReference);
                SettleAttachedDebtsSingleMethod(debtOrdersToSettle, PosPaymentMethod.CardToCard, request.PaymentReference);
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;

            case PosOrderAction.PayWallet:
            {
                var cashierName = settlementCashierName ?? await ResolveAdminDisplayNameAsync(request.ServedByAdminUserId, cancellationToken);
                var requiredWalletTotal = order.TotalAmount + totalDebtToSettle;
                await DebitCustomerWalletForPosAsync(
                    order,
                    customer,
                    requiredWalletTotal,
                    isSplit: false,
                    siteSettings,
                    cashierName,
                    cancellationToken);
                RecordSinglePosPayment(order, PosPaymentMethod.Wallet, request.PaymentReference);
                SettleAttachedDebtsSingleMethod(debtOrdersToSettle, PosPaymentMethod.Wallet, request.PaymentReference);
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;
            }

            case PosOrderAction.PaySplit:
            {
                var walletSplitAmount = debtOrdersToSettle.Count > 0
                    ? RecordCombinedSplitPosPayments(order, debtOrdersToSettle, request.PaymentAllocations)
                    : RecordSplitPosPayments(order, request.PaymentAllocations);
                if (walletSplitAmount > 0m)
                {
                    var cashierName = settlementCashierName ?? await ResolveAdminDisplayNameAsync(request.ServedByAdminUserId, cancellationToken);
                    await DebitCustomerWalletForPosAsync(
                        order,
                        customer,
                        walletSplitAmount,
                        isSplit: true,
                        siteSettings,
                        cashierName,
                        cancellationToken);
                }
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;
            }

            case PosOrderAction.InternalUse:
            case PosOrderAction.Complimentary:
                order.CompleteWithoutCharge(resolvedOrderKind, request.ComplimentaryReason);
                await DeductPosOrderInventoryAsync(order, request.CustomPackagings, cancellationToken);
                break;
        }

        if (isPaidRevenueAction && debtOrdersToSettle.Count > 0)
        {
            var shamsiNow = FormatShamsi(effectiveSettlementTime);
            var cashierLabel = string.IsNullOrWhiteSpace(settlementCashierName) ? "صندوق‌دار" : settlementCashierName;

            foreach (var (debtOrder, remainingAmount, itemsSummary) in debtOrdersToSettle)
            {
                var shamsiDebtCreated = FormatShamsi(debtOrder.CreatedAt);
                debtOrder.AppendNote(
                    $"تسویه شده همراه با سفارش #{order.TrackingCode} ({shamsiNow}) — مبلغ: {remainingAmount:N0} تومان");
                debtOrder.AppendManagerNote(
                    $"تسویه بدهی در سفارش #{order.TrackingCode} | ایجاد بدهی: {shamsiDebtCreated} | تسویه: {shamsiNow} | توسط: {cashierLabel}");

                order.AppendNote(
                    $"تسویه بدهی سفارش #{debtOrder.TrackingCode} ({itemsSummary} — {shamsiDebtCreated}): {remainingAmount:N0} تومان");
                order.AppendManagerNote(
                    $"شامل تسویه بدهی #{debtOrder.TrackingCode} (ثبت بدهی: {shamsiDebtCreated}، تسویه: {shamsiNow}، توسط: {cashierLabel}): {remainingAmount:N0} تومان");

                settledDebtSummaries.Add(new PosSettledDebtSummaryDto(
                    debtOrder.Id,
                    debtOrder.TrackingCode,
                    remainingAmount,
                    itemsSummary,
                    debtOrder.CreatedAt,
                    effectiveSettlementTime));
            }
        }
        else if (isPaidRevenueAction &&
                 request.OrderId.HasValue &&
                 order.CreatedAt < effectiveSettlementTime.AddMinutes(-2))
        {
            var shamsiCreated = FormatShamsi(order.CreatedAt);
            var shamsiNow = FormatShamsi(effectiveSettlementTime);
            var cashierLabel = string.IsNullOrWhiteSpace(settlementCashierName) ? "صندوق‌دار" : settlementCashierName;
            order.AppendManagerNote(
                $"تسویه مستقیم بدهی | ثبت سفارش: {shamsiCreated} | تسویه: {shamsiNow} | توسط: {cashierLabel} | مبلغ: {order.TotalAmount:N0} تومان");
        }

        if (isPaidRevenueAction && adjustedCodeApplications.Count > 0)
        {
            await _discountEngine.RecordRedemptionsAsync(
                order.Id,
                customer?.Id,
                adjustedCodeApplications,
                cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (smartPackagingCalc is not null && order.Status != OrderStatus.Cancelled)
        {
            await PersistSmartPackagingsAsync(order.Id, smartPackagingCalc, cancellationToken);
            if (isPaidRevenueAction || isNonRevenueAction)
            {
                await SmartPackagingInventoryService.DeductForOrderAsync(
                    _dbContext,
                    order.Id,
                    _currentUserService.UserId,
                    cancellationToken);
            }
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        if (isPaidRevenueAction || isNonRevenueAction)
        {
            await _accountingService.PostOrderPaymentAsync(order, cancellationToken);
            foreach (var (debtOrder, _, _) in debtOrdersToSettle)
            {
                await _accountingService.PostOrderPaymentAsync(debtOrder, cancellationToken);
            }
            await _dbContext.SaveChangesAsync(cancellationToken);

            // Queue the thermal receipt copies (customer + barista) for the print agent.
            await _printJobService.EnqueueOrderReceiptsAsync(order, cancellationToken);
        }

        if (isPaidRevenueAction)
        {
            // Award loyalty points, stamp cards, badges, membership tiers, and wallet cashback.
            await _loyaltyService.AwardForPaidOrderAsync(order, cancellationToken);
            foreach (var (debtOrder, _, _) in debtOrdersToSettle)
            {
                await _loyaltyService.AwardForPaidOrderAsync(debtOrder, cancellationToken);
            }

            // In-store POS affiliate commission is immediately Approved since payment is settled.
            if (posAffiliateCoupon is not null && _affiliateTrackingService is not null)
            {
                await _affiliateTrackingService.RecordOrderCommissionAsync(
                    order,
                    AffiliateOrderSource.Pos,
                    posAffiliateCoupon.AffiliateId,
                    cookieTrackingToken: null,
                    posCategoryByMenuItem,
                    autoApprove: true,
                    cancellationToken);
            }
        }

        return new UpsertPosOrderResultDto(
            order.Id,
            order.TrackingCode,
            order.Status.ToString(),
            order.TotalAmount,
            order.PaymentMethod?.ToString(),
            order.OrderKind.ToString(),
            order.ComplimentaryReason,
            order.IsExcludedFromAccounting,
            order.DiscountTotal,
            order.ManualDiscountType?.ToString(),
            order.ManualDiscountValue,
            order.ManualDiscountAmount,
            order.ManualDiscountReason,
            order.ManualDiscountAppliedBy,
            order.CustomerId,
            order.CustomerName,
            string.Equals(order.CustomerPhone, "POS", StringComparison.OrdinalIgnoreCase) ? null : order.CustomerPhone,
            PosOrderMapper.MapPaymentLegs(order),
            canManageManagerNote ? order.ManagerNote : null,
            settledDebtSummaries.Count > 0 ? settledDebtSummaries : null);
    }

    private void SettleAttachedDebtsSingleMethod(
        List<(Order DebtOrder, decimal RemainingAmount, string ItemsSummary)> debts,
        PosPaymentMethod method,
        string? reference)
    {
        foreach (var (debtOrder, remainingAmount, _) in debts)
        {
            debtOrder.PayAtPos(method);
            var payment = new OrderPayment(
                debtOrder.Id,
                payerKey: $"debt-settle-{debtOrder.Payments.Count + 1}",
                payerLabel: Order.GetPaymentMethodLabel(method),
                amount: remainingAmount,
                paymentAuthority: $"POS-DEBT-{method}-{Guid.NewGuid():N}",
                paymentMethod: method);
            payment.MarkPaid(string.IsNullOrWhiteSpace(reference) ? null : reference);
            debtOrder.AddPayment(payment);
            _dbContext.OrderPayments.Add(payment);
        }
    }

    private decimal RecordCombinedSplitPosPayments(
        Order order,
        List<(Order DebtOrder, decimal RemainingAmount, string ItemsSummary)> debts,
        IReadOnlyCollection<PosPaymentAllocationRequest>? allocations)
    {
        if (allocations is null || allocations.Count == 0)
        {
            throw new DomainException("در پرداخت ترکیبی باید حداقل یک ردیف پرداخت ثبت شود.");
        }

        var parsed = new List<(PosPaymentMethod Method, decimal Amount, string? Reference)>(allocations.Count);
        foreach (var item in allocations)
        {
            if (!Enum.TryParse<PosPaymentMethod>(item.Method, true, out var method) ||
                method is not (PosPaymentMethod.Cash or PosPaymentMethod.Card or PosPaymentMethod.CardToCard or PosPaymentMethod.Wallet))
            {
                throw new DomainException("روش پرداخت نامعتبر است. فقط نقدی، کارت‌خوان، کارت به کارت یا کیف پول مجاز است.");
            }

            if (item.Amount <= 0m)
            {
                continue;
            }

            parsed.Add((method, Math.Round(item.Amount, 2, MidpointRounding.AwayFromZero), item.Reference));
        }

        var debtTotal = Math.Round(debts.Sum(d => d.RemainingAmount), 2, MidpointRounding.AwayFromZero);
        var currentTotal = Math.Round(order.TotalAmount, 2, MidpointRounding.AwayFromZero);
        var grandTotal = currentTotal + debtTotal;
        var paidSum = Math.Round(parsed.Sum(p => p.Amount), 2, MidpointRounding.AwayFromZero);

        if (paidSum != grandTotal)
        {
            throw new DomainException(
                $"مجموع مبالغ پرداختی ({paidSum:N0} تومان) باید دقیقاً برابر جمع سفارش فعلی و بدهی‌های اضافه‌شده ({grandTotal:N0} تومان) باشد.");
        }

        var walletTotal = Math.Round(
            parsed.Where(p => p.Method == PosPaymentMethod.Wallet).Sum(p => p.Amount),
            2,
            MidpointRounding.AwayFromZero);

        // Mutable queue of payment legs allocated cleanly across current order then each debt order.
        var remainingLegs = parsed
            .Select(p => new { p.Method, p.Reference, Amount = p.Amount })
            .ToList();
        var cursor = 0;
        var legAvailable = remainingLegs.Count > 0 ? remainingLegs[0].Amount : 0m;

        List<(PosPaymentMethod Method, decimal Amount, string? Reference)> Take(decimal needed)
        {
            var result = new List<(PosPaymentMethod Method, decimal Amount, string? Reference)>();
            var left = Math.Round(needed, 2, MidpointRounding.AwayFromZero);
            while (left > 0m && cursor < remainingLegs.Count)
            {
                var current = remainingLegs[cursor];
                var take = Math.Min(left, legAvailable);
                if (take > 0m)
                {
                    result.Add((current.Method, take, current.Reference));
                    left = Math.Round(left - take, 2, MidpointRounding.AwayFromZero);
                    legAvailable = Math.Round(legAvailable - take, 2, MidpointRounding.AwayFromZero);
                }
                if (legAvailable <= 0m)
                {
                    cursor++;
                    legAvailable = cursor < remainingLegs.Count ? remainingLegs[cursor].Amount : 0m;
                }
            }
            return result;
        }

        var currentLegs = Take(currentTotal);
        if (currentTotal <= 0m)
        {
            order.PayAtPos(parsed[0].Method);
        }
        else
        {
            var created = order.RecordPosPayments(currentLegs);
            _dbContext.OrderPayments.AddRange(created);
        }

        foreach (var (debtOrder, remainingAmount, _) in debts)
        {
            var debtLegs = Take(remainingAmount);
            var distinctMethods = debtLegs.Select(l => l.Method).Distinct().ToList();
            var effectiveMethod = distinctMethods.Count switch
            {
                0 => parsed[0].Method,
                1 => distinctMethods[0],
                _ => PosPaymentMethod.Split
            };
            debtOrder.PayAtPos(effectiveMethod);
            var idx = debtOrder.Payments.Count + 1;
            foreach (var leg in debtLegs)
            {
                var payment = new OrderPayment(
                    debtOrder.Id,
                    payerKey: $"debt-settle-{idx}",
                    payerLabel: Order.GetPaymentMethodLabel(leg.Method),
                    amount: leg.Amount,
                    paymentAuthority: $"POS-DEBT-{leg.Method}-{Guid.NewGuid():N}",
                    paymentMethod: leg.Method);
                payment.MarkPaid(string.IsNullOrWhiteSpace(leg.Reference) ? null : leg.Reference);
                debtOrder.AddPayment(payment);
                _dbContext.OrderPayments.Add(payment);
                idx++;
            }
        }

        return walletTotal;
    }

    private void RecordSinglePosPayment(Order order, PosPaymentMethod method, string? reference)
    {
        if (order.TotalAmount <= 0m)
        {
            order.PayAtPos(method);
            return;
        }

        var created = order.RecordPosPayments([(method, order.TotalAmount, reference)]);
        _dbContext.OrderPayments.AddRange(created);
    }

    private decimal RecordSplitPosPayments(Order order, IReadOnlyCollection<PosPaymentAllocationRequest>? allocations)
    {
        if (allocations is null || allocations.Count == 0)
        {
            throw new DomainException("در پرداخت ترکیبی باید حداقل یک ردیف پرداخت ثبت شود.");
        }

        var parsed = new List<(PosPaymentMethod Method, decimal Amount, string? Reference)>(allocations.Count);
        foreach (var item in allocations)
        {
            if (!Enum.TryParse<PosPaymentMethod>(item.Method, true, out var method) ||
                method is not (PosPaymentMethod.Cash or PosPaymentMethod.Card or PosPaymentMethod.CardToCard or PosPaymentMethod.Wallet))
            {
                throw new DomainException("روش پرداخت نامعتبر است. فقط نقدی، کارت‌خوان، کارت به کارت یا کیف پول مجاز است.");
            }

            parsed.Add((method, item.Amount, item.Reference));
        }

        var walletTotal = Math.Round(
            parsed.Where(p => p.Method == PosPaymentMethod.Wallet).Sum(p => p.Amount),
            2,
            MidpointRounding.AwayFromZero);

        if (order.TotalAmount <= 0m)
        {
            order.PayAtPos(parsed[0].Method);
            return 0m;
        }

        var created = order.RecordPosPayments(parsed);
        _dbContext.OrderPayments.AddRange(created);
        return walletTotal;
    }

    private async Task DebitCustomerWalletForPosAsync(
        Order order,
        Customer? customer,
        decimal walletAmount,
        bool isSplit,
        Domain.Entities.SiteSettings? siteSettings,
        string? cashierName,
        CancellationToken cancellationToken)
    {
        var amount = Math.Round(walletAmount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0m)
        {
            return;
        }

        if (siteSettings is { WalletEnabled: false })
        {
            throw new DomainException("کیف پول مشتریان در تنظیمات سیستم غیرفعال است.");
        }

        if (customer is null)
        {
            throw new DomainException("برای پرداخت از کیف پول، ابتدا باید مشتری را انتخاب کنید.");
        }

        var maxPercent = siteSettings?.WalletPaymentMaxPercent ?? 100m;
        if (maxPercent > 0m && maxPercent < 100m && order.TotalAmount > 0m)
        {
            var maxAllowed = Math.Round(order.TotalAmount * maxPercent / 100m, 0, MidpointRounding.AwayFromZero);
            if (amount > maxAllowed)
            {
                throw new DomainException(
                    $"حداکثر {maxPercent:0.##}٪ مبلغ سفارش ({maxAllowed:N0} تومان) قابل پرداخت از کیف پول است.");
            }
        }

        var wallet = await _dbContext.CustomerWallets
            .FirstOrDefaultAsync(w => w.CustomerId == customer.Id, cancellationToken);

        if (wallet is null || wallet.Balance < amount)
        {
            var available = wallet?.Balance ?? 0m;
            throw new DomainException(
                $"موجودی کیف پول مشتری کافی نیست (موجودی فعلی: {available:N0} تومان، مبلغ درخواستی: {amount:N0} تومان).");
        }

        wallet.Debit(amount);

        var cashierSuffix = string.IsNullOrWhiteSpace(cashierName) ? string.Empty : $" — صندوقدار: {cashierName.Trim()}";
        var description = isSplit
            ? $"پرداخت ترکیبی سفارش صندوق (POS) — کد {order.TrackingCode}{cashierSuffix}"
            : $"پرداخت سفارش صندوق (POS) — کد {order.TrackingCode}{cashierSuffix}";

        var tx = new WalletTransaction(
            wallet.Id,
            WalletTransactionType.Purchase,
            amount: -amount,
            balanceAfter: wallet.Balance,
            description: description,
            orderId: order.Id);

        _dbContext.WalletTransactions.Add(tx);
    }

    private async Task DeductPosOrderInventoryAsync(
        Order order,
        IReadOnlyCollection<PosCustomPackagingLineRequest>? customPackagings,
        CancellationToken cancellationToken)
    {
        await OrderInventoryService.DeductInventoryForOrderLinesAsync(
            _dbContext,
            order,
            order.Lines.ToList(),
            cancellationToken);
        await DeliveryMethodInventoryService.DeductForOrderAsync(_dbContext, order, cancellationToken);
        await SmartPackagingInventoryService.DeductForOrderAsync(_dbContext, order.Id, _currentUserService.UserId, cancellationToken);

        var hasSmartPackagings = await _dbContext.OrderPackagings
            .AsNoTracking()
            .AnyAsync(p => p.OrderId == order.Id, cancellationToken);

        if (!hasSmartPackagings && customPackagings is { Count: > 0 })
        {
            var validLines = customPackagings
                .Where(p => p.IngredientId != Guid.Empty && p.Quantity > 0m)
                .GroupBy(p => p.IngredientId)
                .Select(g => (IngredientId: g.Key, Quantity: g.Sum(x => x.Quantity)))
                .ToList();

            if (validLines.Count > 0)
            {
                const string customPackagingLabel = "بسته‌بندی سفارشی صندوق";
                var alreadyDeducted = await _dbContext.StockMovements
                    .AnyAsync(m => m.OrderId == order.Id && m.Note != null && m.Note.Contains(customPackagingLabel), cancellationToken);

                if (!alreadyDeducted)
                {
                    var ids = validLines.Select(v => v.IngredientId).ToList();
                    var stocks = await _dbContext.InventoryStocks
                        .Where(s => ids.Contains(s.IngredientId))
                        .ToListAsync(cancellationToken);

                    foreach (var (ingredientId, qty) in validLines)
                    {
                        var stock = stocks.FirstOrDefault(s => s.IngredientId == ingredientId);
                        if (stock is null)
                        {
                            stock = new InventoryStock(ingredientId, 0m);
                            _dbContext.InventoryStocks.Add(stock);
                            stocks.Add(stock);
                        }
                        var movement = stock.DeductForPackaging(qty, customPackagingLabel, order.Id);
                        await InventoryLotAllocator.DeductAsync(_dbContext, ingredientId, qty, cancellationToken);
                        _dbContext.StockMovements.Add(movement);
                    }
                }
            }
        }
    }

    private async Task<OrderPackagingCalculationResult> EvaluateSmartPackagingForPosOrderAsync(
        IReadOnlyCollection<PosSmartPackagingLineRequest> incomingLines,
        CancellationToken cancellationToken)
    {
        var ids = incomingLines
            .Where(l => l.IngredientId != Guid.Empty)
            .Select(l => l.IngredientId)
            .Distinct()
            .ToList();

        var ingredients = await _dbContext.Ingredients
            .AsNoTracking()
            .Where(i => ids.Contains(i.Id))
            .ToListAsync(cancellationToken);

        var profiles = await _dbContext.PackagingCatalogProfiles
            .AsNoTracking()
            .Where(p => ids.Contains(p.IngredientId))
            .ToDictionaryAsync(p => p.IngredientId, cancellationToken);

        var catalogById = ingredients.ToDictionary(
            i => i.Id,
            i =>
            {
                profiles.TryGetValue(i.Id, out var p);
                return new PackagingCatalogItemInfo(
                    IngredientId: i.Id,
                    Name: i.PersianName,
                    Code: p?.Code,
                    Unit: i.Unit,
                    UnitCost: i.UnitCost,
                    CustomerPrice: p?.CustomerPrice ?? i.UnitCost,
                    IsChargeable: p?.IsChargeable ?? true,
                    Category: p?.Category,
                    InventoryTrackingEnabled: p?.InventoryTrackingEnabled ?? true,
                    IsOptionalAvailable: p?.IsOptionalAvailable ?? true,
                    IsActive: i.IsActive);
            });

        var states = incomingLines
            .Where(l => l.IngredientId != Guid.Empty)
            .Select(l =>
            {
                var scope = Enum.TryParse<PackagingScope>(l.Scope, true, out var parsedScope)
                    ? parsedScope
                    : PackagingScope.Order;
                var status = Enum.TryParse<OrderPackagingStatus>(l.Status, true, out var parsedStatus)
                    ? parsedStatus
                    : OrderPackagingStatus.Accepted;

                return new ExistingOrderPackagingState(
                    IngredientId: l.IngredientId,
                    Scope: scope,
                    Status: status,
                    SuggestedQuantity: Math.Max(0m, l.SuggestedQuantity),
                    Quantity: Math.Max(0m, l.Quantity),
                    ManualUnitPriceOverride: l.ManualUnitPriceOverride,
                    IsChargeableOverride: l.IsChargeableOverride,
                    IsSystemGenerated: l.IsSystemGenerated,
                    IsManuallyModified: l.IsManuallyModified,
                    SourceRuleId: l.SourceRuleId,
                    SourceReason: l.SourceReason,
                    RelatedMenuItemId: l.RelatedMenuItemId,
                    Note: l.Note);
            })
            .ToList();

        return SmartPackagingEngine.CalculatePricing(states, catalogById);
    }

    private async Task PersistSmartPackagingsAsync(
        Guid orderId,
        OrderPackagingCalculationResult calculation,
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.OrderPackagings
            .Where(x => x.OrderId == orderId)
            .ToListAsync(cancellationToken);

        // Protect finalized/deducted packaging rows from being overwritten
        if (existing.Any(x => x.InventoryDeducted))
        {
            return;
        }

        if (existing.Count > 0)
        {
            _dbContext.OrderPackagings.RemoveRange(existing);
        }

        var changedBy = _currentUserService.UserId;
        foreach (var line in calculation.Lines)
        {
            var entity = new OrderPackaging(
                orderId: orderId,
                ingredientId: line.IngredientId,
                packagingNameSnapshot: line.PackagingName,
                packagingCodeSnapshot: line.PackagingCode,
                scope: line.Scope,
                status: line.Status,
                suggestedQuantity: line.SuggestedQuantity,
                quantity: line.Quantity,
                unitCostSnapshot: line.UnitCostSnapshot,
                unitCustomerPriceSnapshot: line.UnitCustomerPriceSnapshot,
                isChargeable: line.IsChargeable,
                isSystemGenerated: line.IsSystemGenerated,
                isManuallyModified: line.IsManuallyModified,
                sourceRuleId: line.SourceRuleId,
                sourceReason: line.SourceReason,
                relatedMenuItemId: line.RelatedMenuItemId,
                note: line.Note);

            _dbContext.OrderPackagings.Add(entity);

            var action = line.Status switch
            {
                OrderPackagingStatus.Removed => "Removed",
                OrderPackagingStatus.Rejected => "Rejected",
                OrderPackagingStatus.Modified => "ManualOverride",
                _ => line.IsSystemGenerated ? "Added" : "ManualAdd"
            };

            _dbContext.OrderPackagingAuditLogs.Add(new OrderPackagingAuditLog(
                orderId: orderId,
                ingredientId: line.IngredientId,
                packagingName: line.PackagingName,
                action: action,
                oldQuantity: line.IsSystemGenerated ? line.SuggestedQuantity : null,
                newQuantity: line.Quantity,
                oldPrice: null,
                newPrice: line.UnitCustomerPriceSnapshot,
                source: line.IsManuallyModified || !line.IsSystemGenerated ? "Admin" : "System",
                changedBy: changedBy,
                reason: line.SourceReason ?? line.Note));
        }
    }

    private async Task<string?> ResolveAdminDisplayNameAsync(Guid? adminUserId, CancellationToken cancellationToken)
    {
        var resolvedId = adminUserId;
        if (!resolvedId.HasValue && Guid.TryParse(_currentUserService.UserId, out var claimId))
        {
            resolvedId = claimId;
        }

        if (!resolvedId.HasValue)
        {
            return null;
        }

        var adminUser = await _dbContext.AdminUsers
            .AsNoTracking()
            .Where(u => u.Id == resolvedId.Value)
            .Select(u => new { u.DisplayName, u.Username })
            .FirstOrDefaultAsync(cancellationToken);

        if (adminUser is null)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(adminUser.DisplayName)
            ? adminUser.Username
            : adminUser.DisplayName;
    }

    private static string BuildManualDiscountLabel(ManualDiscountType type, decimal value, string? reason)
    {
        var baseLabel = type == ManualDiscountType.Percent
            ? $"تخفیف دلخواه صندوق ({value:0.##}٪)"
            : "تخفیف دلخواه صندوق";

        if (string.IsNullOrWhiteSpace(reason))
        {
            return baseLabel;
        }

        var combined = $"{baseLabel} — {reason.Trim()}";
        return combined.Length <= 180 ? combined : combined[..180];
    }

    private async Task ReplaceLinesAsync(
        Order order,
        IReadOnlyCollection<(OrderPricing.ResolvedLine resolved, PosOrderLineRequest request, DrinkBuilderSnapshot? snapshot, MenuItemOptionSnapshot? optionSnapshot, string? bundleSnapshotJson, decimal? originalUnitPrice, int compQty)> resolvedLines,
        CancellationToken cancellationToken)
    {
        foreach (var existingLine in order.Lines.ToList())
        {
            if (existingLine.InventoryDeductedQuantity > 0)
            {
                await OrderInventoryService.RestoreInventoryForOrderLinesAsync(
                    _dbContext,
                    order,
                    [existingLine],
                    cancellationToken);
            }

            _dbContext.OrderLines.Remove(existingLine);
        }

        order.Lines.Clear();

        foreach (var (resolved, lineRequest, snapshot, optionSnapshot, bundleSnapshotJson, originalUnitPrice, compQty) in resolvedLines)
        {
            var line = CreateLine(order.Id, resolved, lineRequest, snapshot, optionSnapshot, bundleSnapshotJson, originalUnitPrice, compQty);
            order.AddLine(line);
            _dbContext.OrderLines.Add(line);
        }
    }

    private static OrderLine CreateLine(
        Guid orderId,
        OrderPricing.ResolvedLine resolved,
        PosOrderLineRequest lineRequest,
        DrinkBuilderSnapshot? snapshot,
        MenuItemOptionSnapshot? optionSnapshot,
        string? bundleSnapshotJson,
        decimal? originalUnitPrice,
        int compQty) =>
        new(
            orderId,
            resolved.MenuItemId,
            resolved.PersianName,
            resolved.EnglishName,
            resolved.SizeKey,
            resolved.SizeLabel,
            resolved.Quantity,
            resolved.UnitPrice,
            resolved.ModifierLabels,
            lineRequest.PayerKey,
            lineRequest.PayerLabel,
            lineRequest.BaristaNote,
            resolved.TaxPercent,
            snapshot is null ? null : DrinkBuilderPricing.Serialize(snapshot),
            snapshot?.SummaryLabels,
            resolved.OptionLabels,
            optionSnapshot is { Components.Count: > 0 } ? MenuItemOptionPricing.Serialize(optionSnapshot) : null,
            bundleSnapshotJson,
            compQty > 0,
            compQty > 0 ? lineRequest.ComplimentaryReason : null,
            compQty > 0 ? originalUnitPrice : null,
            compQty);

    private async Task<IReadOnlyCollection<(OrderPricing.ResolvedLine resolved, PosOrderLineRequest request, DrinkBuilderSnapshot? snapshot, MenuItemOptionSnapshot? optionSnapshot, string? bundleSnapshotJson, decimal? originalUnitPrice, int compQty)>> ResolveLinesAsync(
        IReadOnlyCollection<PosOrderLineRequest> items,
        CancellationToken cancellationToken)
    {
        var menuItemIds = items.Select(item => item.MenuItemId).Distinct().ToList();
        var modifierIds = items.SelectMany(item => item.ModifierIds).Distinct().ToList();

        var menuItems = await _dbContext.MenuItems
            .Include(item => item.BundleItems)
            .ThenInclude(b => b.ComponentMenuItem)
            .Where(item => menuItemIds.Contains(item.Id) && item.IsActive)
            .ToListAsync(cancellationToken);

        if (menuItems.Count != menuItemIds.Count)
        {
            throw new KeyNotFoundException("One or more menu items were not found or are inactive.");
        }

        var modifiers = modifierIds.Count == 0
            ? []
            : await _dbContext.MenuModifiers
                .Where(modifier => modifierIds.Contains(modifier.Id) && modifier.IsActive)
                .ToListAsync(cancellationToken);

        var modifiersById = modifiers.ToDictionary(modifier => modifier.Id);

        var optionGroups = await _dbContext.MenuItemOptionGroups
            .AsNoTracking()
            .Include(group => group.Options)
                .ThenInclude(option => option.Ingredients)
                    .ThenInclude(ingredientRow => ingredientRow.Ingredient)
            .Where(group => menuItemIds.Contains(group.MenuItemId) && group.IsActive)
            .OrderBy(group => group.DisplayOrder)
            .ToListAsync(cancellationToken);

        var optionGroupsByItem = optionGroups
            .GroupBy(group => group.MenuItemId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<MenuItemOptionGroup>)group.ToList());

        var customDrinkItems = items
            .Where(item => item.CustomDrink is not null)
            .ToList();

        var builderProfilesById = new Dictionary<Guid, DrinkBuilderProfile>();
        if (customDrinkItems.Count > 0)
        {
            var builderEnabled = await _dbContext.SiteSettings
                .AsNoTracking()
                .Select(settings => (bool?)settings.CustomDrinkBuilderEnabled)
                .FirstOrDefaultAsync(cancellationToken) ?? true;

            if (!builderEnabled)
            {
                throw new DomainException("ساخت نوشیدنی سفارشی در حال حاضر غیرفعال است.");
            }

            var profileIds = customDrinkItems
                .Select(item => item.CustomDrink!.ProfileId)
                .Distinct()
                .ToList();

            var profiles = await _dbContext.DrinkBuilderProfiles
                .Include(profile => profile.Groups)
                .ThenInclude(group => group.Options)
                .Where(profile => profileIds.Contains(profile.Id) && profile.IsEnabled)
                .ToListAsync(cancellationToken);

            if (profiles.Count != profileIds.Count)
            {
                throw new DomainException("پروفایل نوشیدنی انتخاب‌شده در دسترس نیست.");
            }

            builderProfilesById = profiles.ToDictionary(profile => profile.Id);
        }

        return items
            .Select(item =>
            {
                var menuItem = menuItems.First(entry => entry.Id == item.MenuItemId);
                var resolved = OrderPricing.ResolveLine(
                    menuItem,
                    item.SizeKey,
                    item.Quantity,
                    modifiersById,
                    item.ModifierIds);

                MenuItemOptionSnapshot? optionSnapshot = null;
                if (item.OptionIds is { Count: > 0 } || optionGroupsByItem.ContainsKey(item.MenuItemId))
                {
                    optionSnapshot = MenuItemOptionPricing.Resolve(
                        optionGroupsByItem.GetValueOrDefault(item.MenuItemId),
                        item.OptionIds?
                            .Select(optionId => new MenuItemOptionSelectionRequest(optionId))
                            .ToList());

                    if (optionSnapshot.Components.Count > 0)
                    {
                        resolved = resolved with
                        {
                            UnitPrice = Math.Round(resolved.UnitPrice + optionSnapshot.OptionsTotal, 2, MidpointRounding.AwayFromZero),
                            OptionLabels = optionSnapshot.Labels,
                        };
                    }
                }

                DrinkBuilderSnapshot? snapshot = null;
                if (item.CustomDrink is not null)
                {
                    var profile = builderProfilesById[item.CustomDrink.ProfileId];

                    if (profile.MenuItemId != item.MenuItemId)
                    {
                        throw new DomainException("نوشیدنی سفارشی انتخاب‌شده با آیتم منو هم‌خوانی ندارد.");
                    }

                    snapshot = DrinkBuilderPricing.Resolve(profile, resolved.UnitPrice, item.CustomDrink.Selections);

                    resolved = resolved with
                    {
                        UnitPrice = snapshot.UnitPrice,
                        ModifierLabels = resolved.ModifierLabels
                            .Concat(snapshot.SummaryLabels)
                            .ToArray(),
                    };
                }

                string? bundleSnapshotJson = null;
                if (menuItem.IsBundle)
                {
                    if (menuItem.BundleItems.Count == 0 ||
                        menuItem.BundleItems.Any(b => b.ComponentMenuItem is null || !b.ComponentMenuItem.IsActive || !b.ComponentMenuItem.IsOrderable))
                    {
                        throw new DomainException($"برخی آیتم‌های زیرمجموعه باندل «{menuItem.PersianName}» در حال حاضر غیرفعال یا ناموجود هستند.");
                    }

                    var valuation = BundlePricingService.Evaluate(
                        menuItem,
                        menuItem.BundleItems.ToList(),
                        overrideBundleSellingPrice: resolved.UnitPrice);
                    bundleSnapshotJson = BundlePricingService.SerializeSnapshot(valuation);
                }

                var compQty = item.ComplimentaryQuantity > 0
                    ? Math.Min(item.ComplimentaryQuantity, resolved.Quantity)
                    : (item.IsComplimentary ? resolved.Quantity : 0);

                decimal? originalUnitPrice = null;
                if (compQty > 0)
                {
                    originalUnitPrice = resolved.UnitPrice;
                    if (compQty >= resolved.Quantity)
                    {
                        resolved = resolved with { UnitPrice = 0m };
                    }
                }

                return (resolved, item, snapshot, optionSnapshot, bundleSnapshotJson, originalUnitPrice, compQty);
            })
            .ToArray();
    }

    private async Task<Guid?> ResolveTableSessionIdAsync(
        Guid? salonTableId,
        PosServiceType serviceType,
        CancellationToken cancellationToken)
    {
        if (serviceType != PosServiceType.DineIn || !salonTableId.HasValue)
        {
            return null;
        }

        var session = await _dbContext.TableSessions
            .AsNoTracking()
            .Where(entry => entry.TableId == salonTableId.Value && entry.EndedAt == null)
            .OrderByDescending(entry => entry.StartedAt)
            .Select(entry => new { entry.Id })
            .FirstOrDefaultAsync(cancellationToken);

        return session?.Id;
    }

    private static void ValidateSplitBill(
        UpsertPosOrderCommand request,
        SplitBillMode splitBillMode,
        decimal totalAmount)
    {
        if (splitBillMode == SplitBillMode.ByCustomAmount)
        {
            var shareTotal = request.SplitShares?.Sum(share => share.ShareAmount ?? 0) ?? 0;
            if (shareTotal != totalAmount)
            {
                throw new InvalidOperationException("Custom share amounts must sum to the order total.");
            }
        }

        if (splitBillMode == SplitBillMode.ByPercentage)
        {
            var percentageTotal = request.SplitShares?.Sum(share => share.SharePercentage ?? 0) ?? 0;
            if (percentageTotal != 100)
            {
                throw new InvalidOperationException("Share percentages must sum to 100.");
            }
        }
    }

    private static SplitBillMode ResolveSplitBillMode(UpsertPosOrderCommand command)
    {
        if (!string.IsNullOrWhiteSpace(command.SplitBillMode) &&
            Enum.TryParse<SplitBillMode>(command.SplitBillMode, true, out var parsedMode))
        {
            return parsedMode;
        }

        return command.IsSplitBill ? SplitBillMode.ByItem : SplitBillMode.Single;
    }

    private void ReplaceSplitShares(
        Order order,
        UpsertPosOrderCommand request,
        SplitBillMode splitBillMode,
        bool isSplitBill)
    {
        foreach (var share in order.SplitShares.ToList())
        {
            _dbContext.OrderSplitShares.Remove(share);
        }

        order.SplitShares.Clear();
        order.ConfigureSplitBill(splitBillMode, request.GuestCount);

        if (isSplitBill && request.SplitShares is { Count: > 0 })
        {
            AddSplitShares(order, request.SplitShares);
        }
    }

    private static void AddSplitShares(
        Order order,
        IReadOnlyCollection<CheckoutSplitShareRequest> splitShares)
    {
        var sortOrder = 0;
        foreach (var share in splitShares)
        {
            order.AddSplitShare(new OrderSplitShare(
                order.Id,
                share.PayerKey,
                share.PayerLabel,
                share.SharePercentage,
                share.ShareAmount,
                sortOrder++));
        }
    }
}
