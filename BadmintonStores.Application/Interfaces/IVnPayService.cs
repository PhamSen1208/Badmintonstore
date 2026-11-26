using BadmintonStores.Application.DTOs.Payments;

namespace BadmintonStores.Application.Interfaces;

public interface IVnPayService
{
    void ValidateConfiguration();

    Task<string> CreatePaymentUrlAsync(int orderId, string clientIpAddress, CancellationToken cancellationToken = default);

    Task<VnPayCallbackResult> ProcessCallbackAsync(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken = default);
}