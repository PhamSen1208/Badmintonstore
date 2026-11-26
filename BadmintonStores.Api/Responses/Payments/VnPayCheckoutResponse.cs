namespace BadmintonStores.Api.Responses.Payments;

/// <summary>Contains the VNPAY checkout URL for an order.</summary>
public sealed record VnPayCheckoutResponse(string PaymentUrl);
