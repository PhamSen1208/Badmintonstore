using BadmintonStores.Application.DTOs.Payments;

namespace BadmintonStores.Application.Interfaces;

public interface IVnPayService
{
    void ValidateConfiguration();

    Task<string> CreatePaymentUrlAsync(
        int orderId,
        int requestingUserId,
        bool canManageAll,
        string clientIpAddress,
        CancellationToken cancellationToken = default);

    Task<VnPayCallbackResult> ProcessCallbackAsync(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken = default);

    Task<VnPayRefundResult> RefundOrderAsync(
        int orderId,
        int requestingUserId,
        string clientIpAddress,
        CancellationToken cancellationToken = default);
}