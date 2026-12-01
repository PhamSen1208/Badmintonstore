namespace BadmintonStores.Application.DTOs.Payment;

public class VnPaymentRequestDto
{
    public int OrderId {get; set; }
    public string OrderCode {get; set;} = string.Empty;
    public decimal Amount {get; set; }
    public string OrderDescription {get; set;} = string.Empty;
}
