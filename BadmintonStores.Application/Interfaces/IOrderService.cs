using BadmintonStores.Application.DTOs.Orders;

namespace BadmintonStores.Application.Interfaces;

public interface IOrderService
{
    Task<CreateOrderResult> CreateOrderAsync(CreateOrderDto request, CancellationToken cancellationToken = default);
    Task<GetOrderDetailResult> GetOrderByIdAsync(int orderId, int requestingUserId, bool canManageAll, CancellationToken cancellationToken = default);
    Task<GetOrdersResult> GetOrdersAsync(GetOrdersQuery query, CancellationToken cancellationToken = default);
    Task<CancelOrderResult> CancelOrderResultAsync(int orderId, int requestingUserId, bool canManageAll, CancellationToken cancellationToken = default);
    Task<UpdateOrderNoteResult> UpdateOrderNoteAsync(UpdateOrderNoteDto request, CancellationToken cancellationToken = default);
    Task<UpdateOrderStatusResult> UpdateOrderStatusAsync(int orderId, string status, int requestingUserId, bool canManageAll,  CancellationToken cancellationToken = default);
    Task<UpdatePaymentStatusResult> UpdatePaymentStatusAsync(int orderId, string paymentStatus, CancellationToken cancellationToken = default);
    Task<GetOrdersResult> GetMyOrdersAsync(int userId, int pageNumber, int pageSize, CancellationToken cancellationToken = default);

}