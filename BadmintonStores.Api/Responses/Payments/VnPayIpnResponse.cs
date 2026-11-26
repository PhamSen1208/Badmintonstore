using System.Text.Json.Serialization;

namespace BadmintonStores.Api.Responses.Payments;

/// <summary>Represents the acknowledgement expected by VNPAY for an IPN request.</summary>
public sealed record VnPayIpnResponse(
    [property: JsonPropertyName("RspCode")] string RspCode,
    [property: JsonPropertyName("Message")] string Message);
