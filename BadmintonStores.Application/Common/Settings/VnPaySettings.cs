namespace BadmintonStores.Application.Common.Settings;

public sealed class VnPaySettings
{
    public string TmnCode { get; set; } = string.Empty;
    public string HashSecret { get; set; } = string.Empty;
    public string PaymentUrl { get; set; } = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    public string RefundUrl { get; set; } = "https://sandbox.vnpayment.vn/merchant_webapi/api/transaction";
    public string ReturnUrl { get; set; } = "http://localhost:5006/api/payments/vnpay/return";
    public string FrontendReturnUrl { get; set; } = "http://localhost:5173/payment-result";
}
