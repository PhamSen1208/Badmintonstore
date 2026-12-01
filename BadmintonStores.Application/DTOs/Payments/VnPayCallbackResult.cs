namespace BadmintonStores.Application.DTOs.Payments;

/// <summary>Represents a verified payment result returned by VNPAY.</summary>
public sealed record VnPayCallbackResult(
    string RspCode,
    string Message,
    bool IsPaid,
    int? OrderId,
    string? OrderCode,
    bool IsRefundPending = false);
