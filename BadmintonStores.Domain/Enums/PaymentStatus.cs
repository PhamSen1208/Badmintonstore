namespace BadmintonStores.Domain.Enums;

public enum PaymentStatus
{
    Unpaid = 0,
    Paid = 1,
    Refunded = 2,
    Failed = 3,
    Pending = 4,
    RefundPending = 5,
    RefundFailed = 6,
}