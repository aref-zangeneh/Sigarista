using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Sugarista.Application.Accounting.Services;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Customers.Services;
using Sugarista.Application.Discounts.Engine;
using Sugarista.Application.Discounts.Security;
using Sugarista.Application.MenuItems.Bundles;
using Sugarista.Application.MenuItems.OptionGroups;
using Sugarista.Application.Orders;
using Sugarista.Application.Orders.Services;
using Sugarista.Application.Pos.Commands.UpsertPosOrder;
using Sugarista.Domain.Constants;
using Sugarista.Domain.Entities;
using Sugarista.Domain.Exceptions;

namespace Sugarista.Application.Pos.Commands.AmendPaidPosOrder;

public sealed record AmendPaidPosOrderCommand(
    Guid OrderId,
    IReadOnlyCollection<PosOrderLineRequest> Items,
    string ServiceType,
    Guid? SalonTableId = null,
    Guid? DeliveryMethodId = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    string? Note = null,
    string? ManagerNote = null,
    string? SettlementMethod = null,
    string? SettlementReference = null,
    string? Reason = null,
    bool PersonalCup = false,
    string? ManualDiscountType = null,
    decimal? ManualDiscountValue = null,
    string? ManualDiscountReason = null,
    decimal? ManualExtraAmount = null,
    string? ManualExtraReason = null,
    IReadOnlyCollection<string>? ExcludedAutoDiscounts = null,
    Guid? AmendedByAdminUserId = null) : IRequest<AmendPaidPosOrderResultDto>;

public sealed record AmendPaidPosOrderResultDto(
    Guid OrderId,
    string TrackingCode,
    string Status,
    decimal PreviousTotalAmount,
    decimal NewTotalAmount,
    decimal DifferenceAmount,
    string Direction, // "Collect" | "Refund" | "Even"
    string? SettlementMethod,
    string? SettlementReference,
    decimal DiscountTotal,
    string? ManualDiscountType,
    decimal? ManualDiscountValue,
    decimal ManualDiscountAmount,
    string? ManualDiscountReason,
    string? PaymentMethod,
    IReadOnlyCollection<PosPaymentLegDto> PaymentLegs,
    Guid? CustomerId,
    string CustomerName,
    string? CustomerPhone,
    string? ManagerNote,
    DateTimeOffset AmendedAt);

public sealed class AmendPaidPosOrderCommandValidator : AbstractValidator<AmendPaidPosOrderCommand>
{
    public AmendPaidPosOrderCommandValidator()
    {
        RuleFor(c => c.OrderId).NotEmpty();
        RuleFor(c => c.Items).NotEmpty().WithMessage("حداقل یک آیتم باید در سفارش باقی بماند.");
        RuleForEach(c => c.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.MenuItemId).NotEmpty();
            item.RuleFor(i => i.Quantity).GreaterThan(0);
            item.RuleFor(i => i.BaristaNote).MaximumLength(500);
            item.RuleFor(i => i.ComplimentaryReason).MaximumLength(250);
            item.RuleFor(i => i.ComplimentaryQuantity)
                .GreaterThanOrEqualTo(0)
                .LessThanOrEqualTo(i => i.Quantity)
                .WithMessage("تعداد رایگان نمی‌تواند منفی یا بیشتر از تعداد آیتم باشد.");
        });
        RuleFor(c => c.ServiceType)
            .Must(value => Enum.TryParse<PosServiceType>(value, true, out _))
            .WithMessage("نوع سرو باید DineIn یا TakeAway باشد.");
        RuleFor(c => c.Note).MaximumLength(500);
        RuleFor(c => c.ManagerNote).MaximumLength(1000);
        RuleFor(c => c.Reason).MaximumLength(300);
        RuleFor(c => c.SettlementReference).MaximumLength(100);
        RuleFor(c => c.ManualDiscountValue).GreaterThanOrEqualTo(0m).When(c => c.ManualDiscountValue.HasValue);
        RuleFor(c => c.ManualExtraAmount).GreaterThanOrEqualTo(0m).When(c => c.ManualExtraAmount.HasValue);
    }
}

public sealed class AmendPaidPosOrderCommandHandler
    : IRequestHandler<AmendPaidPosOrderCommand, AmendPaidPosOrderResultDto>
{
    private readonly IApplicationDbContext _dbContext;
    private readonly IAccountingService _accountingService;
    private readonly IPrintJobService _printJobService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IDiscountEngine _discountEngine;
    private readonly IDateTime _dateTime;

    public AmendPaidPosOrderCommandHandler(
        IApplicationDbContext dbContext,
        IAccountingService accountingService,
        IPrintJobService printJobService,
        ICurrentUserService currentUserService,
        IDiscountEngine discountEngine,
        IDateTime dateTime)
    {
        _dbContext = dbContext;
        _accountingService = accountingService;
        _printJobService = printJobService;
        _currentUserService = currentUserService;
        _discountEngine = discountEngine;
        _dateTime = dateTime;
    }

    public async Task<AmendPaidPosOrderResultDto> Handle(
        AmendPaidPosOrderCommand request,
        CancellationToken cancellationToken)
    {
        if (!_currentUserService.IsSuperAdmin &&
            !_currentUserService.HasPermission(AdminPermissions.Pos.Update) &&
            !_currentUserService.HasPermission(AdminPermissions.Orders.Update))
        {
            throw new DomainException("شما مجوز اصلاح سفارش‌های پرداخت‌شده را ندارید.");
        }

        if (!Enum.TryParse<PosServiceType>(request.ServiceType, true, out var serviceType))
        {
            throw new DomainException("نوع سرو نامعتبر است.");
        }

        var canManageManagerNote = _currentUserService.IsSuperAdmin || _currentUserService.HasPermission(AdminPermissions.Pos.ManagerNote);
        var canApplyManualDiscount = _currentUserService.IsSuperAdmin || _currentUserService.HasPermission(AdminPermissions.Pos.ApplyManualDiscount);
        var canOverrideAutoDiscounts = canApplyManualDiscount || _currentUserService.HasPermission(AdminPermissions.Discounts.Update);

        var excludedAutoDiscounts = PosAutoDiscountExclusions.Normalize(request.ExcludedAutoDiscounts);
        if (excludedAutoDiscounts.Count > 0 && !canOverrideAutoDiscounts)
        {
            throw new DomainException("شما مجوز حذف یا لغو تخفیف‌های خودکار را ندارید.");
        }

        var hasManualDiscountRequest = request.ManualDiscountValue is > 0m;
        if (hasManualDiscountRequest && !canApplyManualDiscount)
        {
            throw new DomainException("شما مجوز اعمال تخفیف دلخواه در صندوق را ندارید.");
        }

        var order = await _dbContext.Orders
            .Include(o => o.Lines)
            .Include(o => o.Payments)
            .Include(o => o.Discounts)
            .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("سفارش مورد نظر یافت نشد.");

        if (order.Channel != OrderChannel.Pos)
        {
            throw new DomainException("فقط سفارش‌های صندوق (POS) از این بخش قابل اصلاح هستند.");
        }

        if (order.Status != OrderStatus.Paid)
        {
            throw new DomainException("فقط سفارش‌های پرداخت‌شده (بخش اخیر) از طریق اصلاح و تسویه مابه‌التفاوت قابل ویرایش هستند.");
        }

        if (order.IsNonRevenue)
        {
            throw new DomainException("سفارش‌های رایگان یا مصرف داخلی قابل تسویه مابه‌التفاوت نیستند.");
        }

        var previousTotal = Math.Round(order.TotalAmount, 2, MidpointRounding.AwayFromZero);
        var previousCogs = await _accountingService.CalculateOrderCogsAsync(order, cancellationToken);

        // Preserve any already-burned customer redemptions (LoyaltyPoints, StampCard, Subscription)
        // so editing an order never silently forfeits points/rewards the customer already redeemed.
        var preservedBurnedDiscounts = order.Discounts
            .Where(d => d.Kind is OrderDiscountKind.LoyaltyPoints or OrderDiscountKind.StampCard or OrderDiscountKind.Subscription)
            .Select(d => (d.Kind, d.Name, d.Amount, d.DiscountId, d.Code))
            .ToList();

        // Resolve new lines (MenuItems, Sizes, Modifiers, Options, Bundles)
        var resolvedLines = await ResolveLinesAsync(request.Items, cancellationToken);
        var itemsTotal = resolvedLines.Sum(entry => entry.resolved.UnitPrice * Math.Max(0, entry.resolved.Quantity - entry.compQty));
        var taxTotal = resolvedLines.Sum(entry =>
            Math.Round(entry.resolved.UnitPrice * Math.Max(0, entry.resolved.Quantity - entry.compQty) * entry.resolved.TaxPercent / 100m, 2));

        DeliveryMethod? deliveryMethod = null;
        if (request.DeliveryMethodId.HasValue)
        {
            deliveryMethod = await _dbContext.DeliveryMethods
                .FirstOrDefaultAsync(m => m.Id == request.DeliveryMethodId.Value, cancellationToken)
                ?? throw new KeyNotFoundException("روش تحویل یافت نشد.");
        }

        var manualExtraAmount = request.ManualExtraAmount is > 0m
            ? Math.Round(request.ManualExtraAmount.Value, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var deliveryFee = (deliveryMethod?.DeliveryFee ?? 0m) + manualExtraAmount;

        // Restore inventory for old lines, replace lines, and deduct inventory for new lines
        var oldLines = order.Lines.ToList();
        if (oldLines.Count > 0)
        {
            await OrderInventoryService.RestoreInventoryForOrderLinesAsync(_dbContext, order, oldLines, cancellationToken);
            _dbContext.OrderLines.RemoveRange(oldLines);
            order.Lines.Clear();
        }

        foreach (var (resolved, lineReq, optionSnapshot, bundleSnapshotJson, originalUnitPrice, compQty) in resolvedLines)
        {
            var newLine = new OrderLine(
                order.Id,
                resolved.MenuItemId,
                resolved.PersianName,
                resolved.EnglishName,
                resolved.SizeKey,
                resolved.SizeLabel,
                resolved.Quantity,
                resolved.UnitPrice,
                resolved.ModifierLabels,
                lineReq.PayerKey,
                lineReq.PayerLabel,
                lineReq.BaristaNote,
                resolved.TaxPercent,
                null,
                null,
                resolved.OptionLabels,
                optionSnapshot is { Components.Count: > 0 } ? MenuItemOptionPricing.Serialize(optionSnapshot) : null,
                bundleSnapshotJson,
                compQty > 0,
                compQty > 0 ? lineReq.ComplimentaryReason : null,
                compQty > 0 ? originalUnitPrice : null,
                compQty);
            order.AddLine(newLine);
            _dbContext.OrderLines.Add(newLine);
        }

        await OrderInventoryService.DeductInventoryForOrderLinesAsync(_dbContext, order, order.Lines.ToList(), cancellationToken);

        // Update order metadata & customer
        var customer = await ResolveOrderCustomerAsync(order, request.CustomerName, request.CustomerPhone, cancellationToken);
        if (customer is not null)
        {
            order.AssignCustomer(customer.Id);
        }

        order.UpdateCustomerForPos(
            string.IsNullOrWhiteSpace(request.CustomerName) ? order.CustomerName : request.CustomerName,
            string.IsNullOrWhiteSpace(request.CustomerPhone) ? order.CustomerPhone : request.CustomerPhone,
            request.Note ?? order.Note);

        if (canManageManagerNote && request.ManagerNote is not null)
        {
            order.SetManagerNote(request.ManagerNote);
        }

        order.ConfigurePos(
            OrderChannel.Pos,
            serviceType,
            serviceType == PosServiceType.DineIn ? request.SalonTableId : null,
            order.TableSessionId,
            order.ServedByAdminUserId);
        order.ApplyDeliveryMethod(deliveryMethod?.Id, deliveryFee);

        // Recompute totals and discounts cleanly
        var existingDiscountRows = order.Discounts.ToList();
        if (existingDiscountRows.Count > 0)
        {
            _dbContext.OrderDiscounts.RemoveRange(existingDiscountRows);
            order.Discounts.Clear();
        }

        order.ClearManualDiscount();
        order.RecalculateTotal();

        var siteSettings = await _dbContext.SiteSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        var remainingDailyCap = await DiscountDailyCapService.GetRemainingAllowanceAsync(
            _dbContext,
            siteSettings,
            customer?.Id,
            siteSettings?.TimeZoneId,
            _dateTime.UtcNow,
            order.Id,
            cancellationToken);

        var discountTracker = new OrderDiscountTracker(
            order,
            customer?.Id,
            remainingDailyCap,
            _dbContext.OrderDiscounts);

        var categoryByMenuItem = resolvedLines
            .GroupBy(line => line.resolved.MenuItemId)
            .ToDictionary(group => group.Key, group => (Guid?)group.First().resolved.CategoryId);

        // 1. Re-apply preserved already-redeemed customer benefits (LoyaltyPoints, StampCard unless excluded, Subscription)
        foreach (var preserved in preservedBurnedDiscounts)
        {
            if (preserved.Kind == OrderDiscountKind.StampCard && excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Stamp))
            {
                continue;
            }
            discountTracker.Apply(preserved.Kind, preserved.Name, preserved.Amount, preserved.DiscountId, preserved.Code);
        }

        // 2. Automatic DiscountEngine campaigns (respecting ExcludedAutoDiscounts, billable units only)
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

        var customerGroups = new List<DiscountCustomerGroup>();
        if (customer is not null)
        {
            var hasPriorPaid = await _dbContext.Orders
                .AsNoTracking()
                .AnyAsync(o => o.CustomerId == customer.Id && o.Id != order.Id && o.Status == OrderStatus.Paid, cancellationToken);
            customerGroups.Add(hasPriorPaid ? DiscountCustomerGroup.Returning : DiscountCustomerGroup.New);
        }

        var discountEvaluation = await _discountEngine.EvaluateAsync(
            new DiscountEvaluationContext(
                discountLines,
                DeliveryFee: deliveryFee,
                Code: null,
                CustomerId: customer?.Id,
                CustomerGroups: customerGroups,
                Now: _dateTime.UtcNow,
                Channel: "pos",
                IsOnlinePayment: false,
                TimeZoneId: siteSettings?.TimeZoneId ?? "Asia/Tehran"),
            cancellationToken);

        foreach (var app in discountEvaluation.Applications)
        {
            if (string.IsNullOrWhiteSpace(app.Code) &&
                PosAutoDiscountExclusions.IsCampaignExcluded(excludedAutoDiscounts, app.DiscountId))
            {
                continue;
            }

            var scopes = app.LineShares
                .GroupBy(share => categoryByMenuItem.GetValueOrDefault(share.MenuItemId))
                .Select(group => new DiscountScopeAmount(group.Key, group.Sum(share => share.Amount)))
                .ToList();

            discountTracker.Apply(OrderDiscountKind.Code, app.Name, app.Amount, app.DiscountId, app.Code, scopes);
        }

        // 3. Standing Club Discounts (Tier, Birthday, Group, PersonalCup)
        if (!excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Tier) &&
            customer is not null &&
            siteSettings is { MembershipTiersEnabled: true } &&
            customer.MembershipTierId is not null)
        {
            var tier = await _dbContext.MembershipTiers
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == customer.MembershipTierId, cancellationToken);
            if (tier is { IsEnabled: true } && tier.DiscountPercent > 0)
            {
                var amt = Math.Round(itemsTotal * tier.DiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
                if (amt > 0) discountTracker.Apply(OrderDiscountKind.Tier, tier.Name, amt);
            }
        }

        if (!excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Birthday) &&
            customer is not null &&
            siteSettings is { BirthdayDiscountEnabled: true, BirthdayDiscountMode: BirthdayDiscountMode.Automatic } &&
            siteSettings.BirthdayDiscountPercent > 0 &&
            customer.DateOfBirth is not null &&
            BirthdayDiscountService.IsBirthdayActive(customer.DateOfBirth.Value, siteSettings.BirthdayDiscountWindowDays))
        {
            var amt = Math.Round(itemsTotal * siteSettings.BirthdayDiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
            if (amt > 0) discountTracker.Apply(OrderDiscountKind.Birthday, "هدیهٔ تولد", amt);
        }

        if (!excludedAutoDiscounts.Contains(PosAutoDiscountExclusions.Group) && customer is not null)
        {
            var membership = await CustomerGroupService.GetActiveMembershipAsync(_dbContext, customer.Id, cancellationToken);
            if (membership is { } active && active.Group.DiscountPercent > 0)
            {
                var amt = Math.Round(itemsTotal * active.Group.DiscountPercent / 100m, 0, MidpointRounding.AwayFromZero);
                if (amt > 0) discountTracker.Apply(OrderDiscountKind.Group, active.Group.Name, amt);
            }
        }

        if (request.PersonalCup &&
            siteSettings is { PersonalCupDiscountEnabled: true } &&
            siteSettings.PersonalCupDiscountAmount > 0)
        {
            var cupAmt = Math.Min(siteSettings.PersonalCupDiscountAmount, itemsTotal);
            if (cupAmt > 0) discountTracker.Apply(OrderDiscountKind.Cup, "لیوان شخصی", cupAmt);
        }

        // 4. Optional Manual Discount
        if (hasManualDiscountRequest && canApplyManualDiscount)
        {
            var manualType = Enum.TryParse<ManualDiscountType>(request.ManualDiscountType, true, out var parsedManualType)
                ? parsedManualType
                : ManualDiscountType.Amount;
            var manualVal = request.ManualDiscountValue!.Value;
            var appliedBy = await ResolveAdminDisplayNameAsync(request.AmendedByAdminUserId, cancellationToken);
            var manualAmt = order.ApplyManualDiscount(manualType, manualVal, request.ManualDiscountReason, appliedBy);

            if (manualAmt > 0m)
            {
                var label = manualType == ManualDiscountType.Percent
                    ? $"تخفیف دلخواه صندوق ({manualVal:0.##}٪)"
                    : "تخفیف دلخواه صندوق";
                var manualDiscRow = new OrderDiscount(order.Id, customer?.Id, OrderDiscountKind.ManualPos, label, manualAmt);
                order.Discounts.Add(manualDiscRow);
                _dbContext.OrderDiscounts.Add(manualDiscRow);
            }
        }

        // 5. Settle Price Difference (Collect / Refund / Even)
        var newTotal = Math.Round(order.TotalAmount, 2, MidpointRounding.AwayFromZero);
        var difference = Math.Round(newTotal - previousTotal, 2, MidpointRounding.AwayFromZero);
        var direction = difference > 0m ? "Collect" : difference < 0m ? "Refund" : "Even";

        PosPaymentMethod? parsedSettlementMethod = null;
        if (difference != 0m)
        {
            if (string.IsNullOrWhiteSpace(request.SettlementMethod) ||
                !Enum.TryParse<PosPaymentMethod>(request.SettlementMethod, true, out var m) ||
                m is not (PosPaymentMethod.Cash or PosPaymentMethod.Card or PosPaymentMethod.CardToCard or PosPaymentMethod.Wallet))
            {
                throw new DomainException(
                    difference > 0m
                        ? "لطفاً روش دریافت مابه‌التفاوت (نقدی، کارت‌خوان، کارت به کارت یا کیف پول) را انتخاب کنید."
                        : "لطفاً روش استرداد مابه‌التفاوت (نقدی، کارت به کارت یا کیف پول) را انتخاب کنید.");
            }

            parsedSettlementMethod = m;

            if (m == PosPaymentMethod.Wallet)
            {
                if (customer is null)
                {
                    throw new DomainException("برای تسویه یا استرداد مابه‌التفاوت با کیف پول، باید شماره مشتری ثبت شده باشد.");
                }

                var wallet = await WalletService.GetOrCreateAsync(_dbContext, customer.Id, cancellationToken);
                if (difference > 0m)
                {
                    if (wallet.Balance < difference)
                    {
                        throw new DomainException(
                            $"موجودی کیف پول مشتری ({wallet.Balance:N0} تومان) برای دریافت مابه‌التفاوت ({difference:N0} تومان) کافی نیست.");
                    }

                    wallet.Debit(difference);
                    _dbContext.WalletTransactions.Add(new WalletTransaction(
                        wallet.Id,
                        WalletTransactionType.Purchase,
                        -difference,
                        wallet.Balance,
                        $"دریافت مابه‌التفاوت اصلاح سفارش {order.TrackingCode}",
                        order.Id));
                }
                else
                {
                    var refundAmt = Math.Abs(difference);
                    wallet.Credit(refundAmt);
                    _dbContext.WalletTransactions.Add(new WalletTransaction(
                        wallet.Id,
                        WalletTransactionType.Refund,
                        refundAmt,
                        wallet.Balance,
                        $"استرداد مابه‌التفاوت اصلاح سفارش {order.TrackingCode}",
                        order.Id));
                }
            }
        }

        var extraPayment = order.ApplyPaidOrderAmendment(
            newTotal,
            difference,
            parsedSettlementMethod,
            request.SettlementReference);
        if (extraPayment is not null)
        {
            _dbContext.OrderPayments.Add(extraPayment);
        }

        var amendedAt = _dateTime.UtcNow;
        var shamsiNow = FormatShamsi(amendedAt);
        var cashierName = await ResolveAdminDisplayNameAsync(request.AmendedByAdminUserId, cancellationToken) ?? "صندوق‌دار";
        var methodText = parsedSettlementMethod.HasValue ? Order.GetPaymentMethodLabel(parsedSettlementMethod.Value) : "بدون اختلاف مبلغ";
        var diffAudit = difference > 0m
            ? $"دریافت مابه‌التفاوت +{difference:N0} ت ({methodText})"
            : difference < 0m
                ? $"استرداد مابه‌التفاوت {Math.Abs(difference):N0} ت ({methodText})"
                : "تغییر اقلام بدون اختلاف مبلغ";
        var reasonSuffix = string.IsNullOrWhiteSpace(request.Reason) ? string.Empty : $" | دلیل: {request.Reason.Trim()}";

        order.AppendManagerNote(
            $"اصلاح سفارش ({shamsiNow}) توسط {cashierName}: قبلی {previousTotal:N0} ← جدید {newTotal:N0} | {diffAudit}{reasonSuffix}");

        await _dbContext.SaveChangesAsync(cancellationToken);

        // Post incremental balanced accounting adjustment (revenue + cash/card/wallet + COGS delta)
        var newCogs = await _accountingService.CalculateOrderCogsAsync(order, cancellationToken);
        var deltaCogs = newCogs - previousCogs;
        await _accountingService.PostOrderAmendmentAsync(
            order,
            difference,
            parsedSettlementMethod,
            deltaCogs,
            request.Reason,
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _printJobService.EnqueueOrderReceiptsAsync(
            order,
            copies: null,
            forceReprint: true,
            cancellationToken);

        return new AmendPaidPosOrderResultDto(
            OrderId: order.Id,
            TrackingCode: order.TrackingCode,
            Status: order.Status.ToString(),
            PreviousTotalAmount: previousTotal,
            NewTotalAmount: newTotal,
            DifferenceAmount: difference,
            Direction: direction,
            SettlementMethod: parsedSettlementMethod?.ToString(),
            SettlementReference: string.IsNullOrWhiteSpace(request.SettlementReference) ? null : request.SettlementReference.Trim(),
            DiscountTotal: order.DiscountTotal,
            ManualDiscountType: order.ManualDiscountType?.ToString(),
            ManualDiscountValue: order.ManualDiscountValue,
            ManualDiscountAmount: order.ManualDiscountAmount,
            ManualDiscountReason: order.ManualDiscountReason,
            PaymentMethod: order.PaymentMethod?.ToString(),
            PaymentLegs: PosOrderMapper.MapPaymentLegs(order),
            CustomerId: order.CustomerId,
            CustomerName: order.CustomerName,
            CustomerPhone: string.Equals(order.CustomerPhone, "POS", StringComparison.OrdinalIgnoreCase) ? null : order.CustomerPhone,
            ManagerNote: canManageManagerNote ? order.ManagerNote : null,
            AmendedAt: amendedAt);
    }

    private async Task<Customer?> ResolveOrderCustomerAsync(
        Order order,
        string? requestName,
        string? requestPhone,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(requestPhone))
        {
            var resolved = await CustomerDirectoryService.ResolveCustomerAsync(
                _dbContext,
                requestName,
                requestPhone,
                "pos",
                cancellationToken);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        if (order.CustomerId.HasValue)
        {
            return await _dbContext.Customers.FirstOrDefaultAsync(c => c.Id == order.CustomerId.Value, cancellationToken);
        }

        return null;
    }

    private async Task<IReadOnlyCollection<(OrderPricing.ResolvedLine resolved, PosOrderLineRequest request, MenuItemOptionSnapshot? optionSnapshot, string? bundleSnapshotJson, decimal? originalUnitPrice, int compQty)>> ResolveLinesAsync(
        IReadOnlyCollection<PosOrderLineRequest> items,
        CancellationToken cancellationToken)
    {
        var menuItemIds = items.Select(i => i.MenuItemId).Distinct().ToList();
        var modifierIds = items.SelectMany(i => i.ModifierIds ?? []).Distinct().ToList();

        var menuItems = await _dbContext.MenuItems
            .Include(item => item.BundleItems)
                .ThenInclude(b => b.ComponentMenuItem)
            .Where(item => menuItemIds.Contains(item.Id) && item.IsActive)
            .ToListAsync(cancellationToken);

        if (menuItems.Count != menuItemIds.Count)
        {
            throw new KeyNotFoundException("یک یا چند آیتم انتخاب‌شده یافت نشد یا غیرفعال است.");
        }

        var modifiers = modifierIds.Count == 0
            ? []
            : await _dbContext.MenuModifiers
                .Where(m => modifierIds.Contains(m.Id) && m.IsActive)
                .ToListAsync(cancellationToken);
        var modifiersById = modifiers.ToDictionary(m => m.Id);

        var optionGroups = await _dbContext.MenuItemOptionGroups
            .AsNoTracking()
            .Include(g => g.Options)
                .ThenInclude(o => o.Ingredients)
                    .ThenInclude(ing => ing.Ingredient)
            .Where(g => menuItemIds.Contains(g.MenuItemId) && g.IsActive)
            .OrderBy(g => g.DisplayOrder)
            .ToListAsync(cancellationToken);
        var optionGroupsByItem = optionGroups
            .GroupBy(g => g.MenuItemId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<MenuItemOptionGroup>)g.ToList());

        var menuById = menuItems.ToDictionary(m => m.Id);
        var results = new List<(OrderPricing.ResolvedLine, PosOrderLineRequest, MenuItemOptionSnapshot?, string?, decimal?, int)>(items.Count);

        foreach (var itemReq in items)
        {
            var menuItem = menuById[itemReq.MenuItemId];
            var resolved = OrderPricing.ResolveLine(
                menuItem,
                itemReq.SizeKey,
                itemReq.Quantity,
                modifiersById,
                itemReq.ModifierIds ?? []);

            MenuItemOptionSnapshot? optionSnapshot = null;
            if (itemReq.OptionIds is { Count: > 0 } || optionGroupsByItem.ContainsKey(menuItem.Id))
            {
                optionSnapshot = MenuItemOptionPricing.Resolve(
                    optionGroupsByItem.GetValueOrDefault(menuItem.Id),
                    itemReq.OptionIds?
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

            string? bundleJson = null;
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
                bundleJson = BundlePricingService.SerializeSnapshot(valuation);
            }

            var compQty = itemReq.ComplimentaryQuantity > 0
                ? Math.Min(itemReq.ComplimentaryQuantity, resolved.Quantity)
                : (itemReq.IsComplimentary ? resolved.Quantity : 0);
            decimal? originalUnitPrice = null;
            if (compQty > 0)
            {
                originalUnitPrice = resolved.UnitPrice;
                if (compQty >= resolved.Quantity)
                {
                    resolved = resolved with { UnitPrice = 0m };
                }
            }

            results.Add((resolved, itemReq, optionSnapshot, bundleJson, originalUnitPrice, compQty));
        }

        return results;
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

        var admin = await _dbContext.AdminUsers
            .AsNoTracking()
            .Where(u => u.Id == resolvedId.Value)
            .Select(u => new { u.DisplayName, u.Username })
            .FirstOrDefaultAsync(cancellationToken);

        return admin is null
            ? null
            : string.IsNullOrWhiteSpace(admin.DisplayName) ? admin.Username : admin.DisplayName;
    }

    private static string FormatShamsi(DateTimeOffset utc)
    {
        try
        {
            var tehran = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(utc, "Asia/Tehran");
            var pc = new PersianCalendar();
            return $"{pc.GetYear(tehran.DateTime):0000}/{pc.GetMonth(tehran.DateTime):00}/{pc.GetDayOfMonth(tehran.DateTime):00} {tehran:HH:mm}";
        }
        catch
        {
            return utc.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
