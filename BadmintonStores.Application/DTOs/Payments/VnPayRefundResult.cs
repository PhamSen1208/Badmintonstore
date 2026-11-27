namespace BadmintonStores.Application.DTOs.Payments;

/// <summary>Describes the result of a VNPAY refund request.</summary>
public sealed record VnPayRefundResult(
    int OrderId,
    string OrderCode,
    string PaymentStatus,
    string Outcome,
    string Message);
