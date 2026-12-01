namespace Sugarista.Application.Common.Interfaces;

public interface ISmsService
{
    Task SendOrderReadyAsync(
        string phoneNumber,
        string trackingCode,
        string customerName,
        CancellationToken cancellationToken = default);

    Task SendPickupScheduleChangedAsync(
        string phoneNumber,
        string trackingCode,
        string customerName,
        string deliveryTimeLabel,
        CancellationToken cancellationToken = default);

    Task SendOrderPreparingAsync(
        string phoneNumber,
        string trackingCode,
        string customerName,
        int estimatedMinutes,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
