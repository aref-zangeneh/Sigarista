using Sugarista.Domain.Entities;

namespace Sugarista.Application.Common.Interfaces;

public sealed record SepCallbackPayload(
    string? Mid,
    string? TerminalId,
    string? State,
    int? Status,
    string? RefNum,
    string? ResNum,
    string? Rrn,
    string? TraceNo,
    long? Amount,
    long? Wage,
    long? AffectiveAmount,
    string? SecurePan,
    string? HashedCardNumber,
    string? Token);

public sealed record SepCallbackHandleResult(
    bool IsSuccessful,
    Guid? OrderId,
    string? TrackingCode,
    Guid? TransactionId,
    string? RefNum,
    string? Rrn,
    string? TraceNo,
    string? MaskedPan,
    string Message,
    bool IsSplitPayment = false,
    bool IsDoubleSpendAttempt = false);

public sealed record SepReverseResult(
    bool IsSuccessful,
    int? ResultCode,
    string Message);

public sealed record SepGatewayHealthTestResult(
    bool ConfigValid,
    bool EndpointReachable,
    int? HttpStatusCode,
    long LatencyMs,
    IReadOnlyList<string> ValidationErrors,
    string Summary);

public interface ISepPaymentService
{
    Task<PaymentRequestResult> RequestTokenAsync(
        PaymentGatewayConfig config,
        Order order,
        Guid? orderPaymentId,
        decimal amountToman,
        string? customerPhone,
        CancellationToken cancellationToken = default);

    Task<SepCallbackHandleResult> HandleCallbackAndVerifyAsync(
        SepCallbackPayload callback,
        CancellationToken cancellationToken = default);

    Task<SepReverseResult> ReverseTransactionAsync(
        Guid transactionId,
        CancellationToken cancellationToken = default);

    Task<SepGatewayHealthTestResult> TestGatewayAsync(
        PaymentGatewayConfig config,
        CancellationToken cancellationToken = default);
}
