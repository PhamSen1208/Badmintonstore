using BadmintonStores.Application.DTOs.Payment;
using Microsoft.AspNetCore.Http;

namespace BadmintonStores.Application.Interfaces;

public interface IVnPayService
{
    VnPaymentResponseDto PaymentExecute(IQueryCollection collections);
}