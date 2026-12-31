namespace Sugarista.Application.Common.Interfaces;

/// <summary>
/// SMS channel for internal/system notifications (reminders, alerts, marketing automations).
/// </summary>
public interface IMaintenanceSmsSender
{
    Task SendAsync(
        string phoneNumber,
        string message,
        CancellationToken cancellationToken = default);

    Task SendAsync(
        string phoneNumber,
        string message,
        string sourceAction,
        CancellationToken cancellationToken = default) =>
        SendAsync(phoneNumber, message, cancellationToken);
}
