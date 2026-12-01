using System.Reflection.Metadata;

namespace BadmintonStores.Application.DTOs.Payment;

public class VnPaymentResponseDto
{
    public bool Success { get; set; }
    public string PaymentMethod { get; set; } = "Vnpay";
    public string OrderDescription { get; set; } = string.Empty;
    public string OrderId {get; set;} = string.Empty;
    public string PaymentId {get; set;} = string.Empty;
    public string TransactionId {get; set;} = string.Empty;
    public string Token {get; set;} = string.Empty;
    public string VnPayResponsesCode {get; set;} = string.Empty;
}