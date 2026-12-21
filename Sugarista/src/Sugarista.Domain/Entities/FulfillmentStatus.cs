namespace Sugarista.Domain.Entities;

public enum FulfillmentStatus
{
    None,
    Registered,
    Preparing,
    Ready,
    OutForDelivery,
    Completed,
}
