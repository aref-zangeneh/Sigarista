using Sugarista.Application.DrinkBuilder;
using Sugarista.Application.Menu.Queries.GetPublicMenu;
using Sugarista.Application.MenuItems.Bundles;

namespace Sugarista.Application.Pos;

public record PosPackagingOptionDto(
    Guid Id,
    string PersianName,
    string EnglishName,
    string Unit,
    decimal UnitCost,
    decimal CurrentStock);

public record PosBootstrapDto(
    PublicMenuDto Menu,
    IReadOnlyCollection<PosTableDto> Tables,
    IReadOnlyCollection<PosOrderSummaryDto> HeldOrders,
    IReadOnlyCollection<PosOrderSummaryDto> RecentOrders,
    IReadOnlyCollection<PosPackagingOptionDto>? PackagingOptions = null);

public record PosTableDto(
    Guid Id,
    string Name,
    int Capacity,
    int DisplayOrder,
    bool IsActive,
    bool IsOccupied,
    Guid? ActiveSessionId,
    int PeopleCount,
    DateTimeOffset? StartedAt,
    int DurationMinutes,
    string? Note,
    decimal CurrentBalance);

public record PosPaymentLegDto(
    string Method,
    string Label,
    decimal Amount,
    string? Reference = null);

public record PosCustomerDebtOrderDto(
    Guid OrderId,
    string TrackingCode,
    decimal TotalAmount,
    decimal AmountPaid,
    decimal RemainingAmount,
    string Status,
    string Channel,
    DateTimeOffset CreatedAt,
    string? ItemsSummary = null);

public record PosSettledDebtSummaryDto(
    Guid OrderId,
    string TrackingCode,
    decimal AmountSettled,
    string? ItemsSummary,
    DateTimeOffset CreatedAt,
    DateTimeOffset SettledAt);

public record PosCustomerLookupDto(
    bool Exists,
    Guid? CustomerId,
    string NormalizedPhone,
    string? PersianName,
    bool InSmsContacts,
    decimal LoyaltyPoints,
    bool LoyaltyEnabled,
    decimal LoyaltyRedeemTomanPerPoint,
    decimal WalletBalance,
    bool WalletEnabled,
    string? MembershipTierName,
    decimal MembershipTierDiscountPercent,
    string? ActiveGroupName,
    decimal ActiveGroupDiscountPercent,
    bool IsBirthdayDiscountActive,
    decimal BirthdayDiscountPercent,
    bool HasActiveStampReward,
    decimal StampRewardPercent,
    int PaidOrdersCount,
    int StampOrdersPerCard,
    string? ActiveSubscriptionName,
    int SubscriptionRemainingUnits,
    decimal? RemainingDailyDiscountAllowance,
    string? Note = null,
    decimal TotalDebtAmount = 0m,
    int UnpaidOrdersCount = 0,
    IReadOnlyList<PosCustomerDebtOrderDto>? UnpaidOrders = null);

public record PosOrderSummaryDto(
    Guid Id,
    string TrackingCode,
    string CustomerName,
    string? ServiceType,
    string Status,
    decimal TotalAmount,
    decimal AmountPaid,
    int LineCount,
    Guid? SalonTableId,
    string? TableName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HeldAt,
    string OrderKind = "Standard",
    string? ComplimentaryReason = null,
    bool IsExcludedFromAccounting = false,
    decimal DiscountTotal = 0m,
    string? ManualDiscountType = null,
    decimal? ManualDiscountValue = null,
    decimal ManualDiscountAmount = 0m,
    string? ManualDiscountReason = null,
    string? ManualDiscountAppliedBy = null,
    string? PaymentMethod = null,
    IReadOnlyCollection<PosPaymentLegDto>? PaymentLegs = null,
    string? ManagerNote = null,
    string? CustomerPhone = null,
    int ComplimentaryLineCount = 0);

public record PosOrderDetailDto(
    Guid Id,
    string TrackingCode,
    string CustomerName,
    string CustomerPhone,
    string? Note,
    string Status,
    string? ServiceType,
    string? PaymentMethod,
    decimal TotalAmount,
    decimal AmountPaid,
    bool IsSplitBill,
    string? SplitBillMode,
    int? GuestCount,
    Guid? SalonTableId,
    string? TableName,
    Guid? TableSessionId,
    Guid? DeliveryMethodId,
    string? DeliveryMethodName,
    decimal DeliveryFee,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HeldAt,
    IReadOnlyCollection<PosOrderLineDto> Lines,
    IReadOnlyCollection<PosSplitShareDto> SplitShares,
    string OrderKind = "Standard",
    string? ComplimentaryReason = null,
    bool IsExcludedFromAccounting = false,
    decimal DiscountTotal = 0m,
    string? ManualDiscountType = null,
    decimal? ManualDiscountValue = null,
    decimal ManualDiscountAmount = 0m,
    string? ManualDiscountReason = null,
    string? ManualDiscountAppliedBy = null,
    Guid? CustomerId = null,
    IReadOnlyCollection<PosPaymentLegDto>? PaymentLegs = null,
    string? ManagerNote = null,
    decimal PreservedBurnedDiscountTotal = 0m);

public record PosOrderLineDto(
    Guid Id,
    Guid MenuItemId,
    string PersianName,
    string EnglishName,
    string? SizeKey,
    string? SizeLabel,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    string? BaristaNote,
    string? PayerKey,
    string? PayerLabel,
    IReadOnlyCollection<string> ModifierLabels,
    IReadOnlyCollection<Guid> ModifierIds,
    IReadOnlyCollection<string> CustomDrinkSummary,
    DrinkBuilderSnapshot? CustomDrink,
    IReadOnlyCollection<string>? OptionLabels = null,
    IReadOnlyCollection<Guid>? OptionIds = null,
    OrderLineBundleSnapshot? Bundle = null,
    bool IsComplimentary = false,
    string? ComplimentaryReason = null,
    decimal? OriginalUnitPrice = null,
    int ComplimentaryQuantity = 0);

public record PosSplitShareDto(
    string PayerKey,
    string PayerLabel,
    decimal? SharePercentage,
    decimal? ShareAmount);

public record UpsertPosOrderResultDto(
    Guid OrderId,
    string TrackingCode,
    string Status,
    decimal TotalAmount,
    string? PaymentMethod,
    string OrderKind = "Standard",
    string? ComplimentaryReason = null,
    bool IsExcludedFromAccounting = false,
    decimal DiscountTotal = 0m,
    string? ManualDiscountType = null,
    decimal? ManualDiscountValue = null,
    decimal ManualDiscountAmount = 0m,
    string? ManualDiscountReason = null,
    string? ManualDiscountAppliedBy = null,
    Guid? CustomerId = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    IReadOnlyCollection<PosPaymentLegDto>? PaymentLegs = null,
    string? ManagerNote = null,
    IReadOnlyList<PosSettledDebtSummaryDto>? SettledDebts = null);
