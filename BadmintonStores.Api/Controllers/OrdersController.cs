using BadmintonStores.Api.Requests.Orders;
using BadmintonStores.Api.Responses.Orders;
using BadmintonStores.Api.Responses;
using BadmintonStores.Application.DTOs.Orders;
using BadmintonStores.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using BadmintonStores.Application.Common.Security;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace BadmintonStores.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]

public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly IVnPayService _vnPayService;

    public OrdersController(IOrderService orderService, IVnPayService vnPayService)
    {
        _orderService = orderService;
        _vnPayService = vnPayService;
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var isVnPayPayment = string.Equals(
            request.Payment?.PaymentMethod,
            "vnpay",
            StringComparison.OrdinalIgnoreCase);
        if (isVnPayPayment)
        {
            _vnPayService.ValidateConfiguration();
        }

        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }
        var canManageAll = User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Staff);

        // Map CreateOrderRequest sang CreateOrderDto
        var dto = new CreateOrderDto
        {
            CustomerId = request.CustomerId,
            UserId = userId,
            WarehouseId = request.WarehouseId,
             RecipientName = !string.IsNullOrWhiteSpace(request.RecipientName) 
                ? request.RecipientName 
                : request.FullName,
            ShippingPhone = request.ShippingPhone,
            ShippingAddress = request.ShippingAddress,
            ShippingFee = request.ShippingFee,
            TaxRate = request.TaxRate,
            Note = request.Note,
            CouponCode = request.CouponCode,
            Items = request.Items.Select(i => new CreateOrderItemDto
            {
                ProductVariantId = i.ProductVariantId,
                Quantity = i.Quantity
            }).ToList(),
            Payment = request.Payment == null ? null : new CreatePaymentDto
            {
                PaymentMethod = request.Payment.PaymentMethod
            }
        }; 

        // Gọi service để tạo đơn hàng
        var result = await _orderService.CreateOrderAsync(dto, cancellationToken);
        var paymentUrl = isVnPayPayment
            ? await _vnPayService.CreatePaymentUrlAsync(
                result.OrderId,
                userId,
                canManageAll,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1",
                cancellationToken)
            : null;
        // Map CreateOrderResult sang CreateOrderResponse
        var response = new CreateOrderResponse
        {
            OrderId = result.OrderId,
            OrderCode = result.OrderCode,
            Status = result.Status,
            PaymentStatus = result.PaymentStatus,
            Subtotal = result.Subtotal,
            DiscountAmount = result.DiscountAmount,
            TotalAmount = result.TotalAmount,
            Items = result.Items.Select(i => new CreateOrderItemResponse
            {
                ProductVariantId = i.ProductVariantId,
                SKU = i.SKU,
                ProductName = i.ProductName,
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity,
                LineTotal = i.LineTotal
            }).ToList(),
            Payment = result.Payment == null ? null : new CreateOrderPaymentResponse 
            {
                PaymentMethod = result.Payment.PaymentMethod,
                PaymentStatus = result.Payment.PaymentStatus,
                Amount = result.Payment.Amount,
                PaymentUrl = paymentUrl
            }
        };
        return Ok(ApiResponse<CreateOrderResponse>.Ok(response, "Tạo đơn hàng thành công"));
    }

    [Authorize]
    [HttpGet("{orderId:int}")]
    public async Task<IActionResult> GetOrderDetail(int orderId, CancellationToken cancellationToken)
    {
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }

        var canManageAll = User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Staff);

        var result = await _orderService.GetOrderByIdAsync(orderId, userId, canManageAll, cancellationToken);
        var response = new GetOrderDetailResponse
        {
            OrderId = result.OrderId,
            OrderCode = result.OrderCode,
            Status = result.Status,
            PaymentStatus = result.PaymentStatus,
            CustomerId = result.CustomerId,
            CustomerName = result.CustomerName,
            RecipientName = result.RecipientName,
            ShippingPhone = result.ShippingPhone,
            ShippingAddress = result.ShippingAddress,
            Note = result.Note,
            Subtotal = result.Subtotal,
            DiscountAmount = result.DiscountAmount,
            ShippingFee = result.ShippingFee,
            TaxRate = result.TaxRate,
            TaxAmount = result.TaxAmount,
            TotalAmount = result.TotalAmount,
            Items = result.Items.Select(i => new GetOrderDetailItemResponse
            {
                ProductVariantId = i.ProductVariantId,
                SKU = i.SKU,
                ProductName = i.ProductName,
                ImageUrl = i.ImageUrl,
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity,
                LineTotal = i.LineTotal
            }).ToList(),
            Payment = result.Payment == null ? null : new GetOrderDetailPaymentResponse
            {
                PaymentMethod = result.Payment.PaymentMethod,
                PaymentStatus = result.Payment.PaymentStatus,
                Amount = result.Payment.Amount
            }
        };
        return Ok(ApiResponse<GetOrderDetailResponse>.Ok(response, "Lấy thông tin đơn hàng thành công"));
    }
    
    [Authorize(Roles = RoleNames.AdminOrStaff)]
    [HttpGet]
    public async Task<IActionResult> GetOrders([FromQuery] GetOrdersRequest request, CancellationToken cancellationToken)
    {
        var query = new GetOrdersQuery // Map GetOrdersRequest sang GetOrdersQuery
        {
            CustomerId = request.CustomerId,
            PaymentStatus = request.PaymentStatus,
            Status = request.Status,
            PageNumber = request.PageNumber,
            PageSize = request.PageSize
        }; 

        var result = await _orderService.GetOrdersAsync(query, cancellationToken); // Gọi service để lấy danh sách đơn hàng theo filter và phân trang
        // Map GetOrdersResult sang GetOrdersResponse
        var response = new GetOrdersResponse
        {
            PageNumber = result.PageNumber,
            PageSize = result.PageSize,
            TotalItems = result.TotalItems,
            TotalPages = result.TotalPages,
            
            Items = result.Items.Select(o => new GetOrderItemResponse
            {
                OrderId = o.OrderId,
                OrderCode = o.OrderCode,
                CustomerId = o.CustomerId,
                CustomerName = o.CustomerName,
                Status = o.Status,
                PaymentStatus = o.PaymentStatus,
                PaymentMethod = o.PaymentMethod,
                TotalAmount = o.TotalAmount,
                OrderDate = o.OrderDate
            }).ToList(),
        };
        return Ok(ApiResponse<GetOrdersResponse>.Ok(response, "Lấy danh sách đơn hàng thành công"));
    }

    [Authorize]
    [HttpGet("my-orders")]
    public async Task<IActionResult> GetMyOrders([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10, CancellationToken cancellationToken = default)
    {
        // 1. Lấy userId từ JWT Token an toàn
        var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }

        // 2. Gọi Service xử lý logic
        var result = await _orderService.GetMyOrdersAsync(userId, pageNumber, pageSize, cancellationToken);

        // 3. Map từ DTO sang Response model quen thuộc của bạn
        var response = new GetOrdersResponse
        {
            PageNumber = result.PageNumber,
            PageSize = result.PageSize,
            TotalItems = result.TotalItems,
            TotalPages = result.TotalPages,
            Items = result.Items.Select(o => new GetOrderItemResponse
            {
                OrderId = o.OrderId,
                OrderCode = o.OrderCode,
                CustomerId = o.CustomerId,
                CustomerName = o.CustomerName,
                Status = o.Status,
                PaymentStatus = o.PaymentStatus,
                PaymentMethod = o.PaymentMethod,
                TotalAmount = o.TotalAmount,
                OrderDate = o.OrderDate
            }).ToList()
        };
        return Ok(ApiResponse<GetOrdersResponse>.Ok(response, "Lấy danh sách đơn hàng của tôi thành công"));
    }



    [Authorize]
    [HttpPatch("{orderId:int}/cancel")]
    public async Task<IActionResult> CancelOrder(int orderId, CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }
        var canManageAll = User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Staff);
        var result = await _orderService.CancelOrderResultAsync(orderId, userId, canManageAll, cancellationToken);
        var response = new CancelOrderResponse
        {
            OrderId = result.OrderId,
            OrderCode = result.OrderCode,
            Status = result.Status
        };
        return Ok(ApiResponse<CancelOrderResponse>.Ok(response, "Hủy đơn hàng thành công"));
    }

    [Authorize(Roles = RoleNames.AdminOrStaff)]
    [HttpPatch("{orderId:int}/note")]
    public async Task<IActionResult> UpdateOrderNote(int orderId, [FromBody] UpdateOrderNoteRequest request, CancellationToken cancellationToken)
    {
        var dto = new UpdateOrderNoteDto
        {
            OrderId = orderId,
            Note = request.Note
        };
        var result = await _orderService.UpdateOrderNoteAsync(dto, cancellationToken);
        var response = new UpdateOrderNoteResponse
        {
            OrderId = result.OrderId,
            OrderCode = result.OrderCode,
            Note = result.Note
        };
        return Ok(ApiResponse<UpdateOrderNoteResponse>.Ok(response, "Cập nhật ghi chú đơn hàng thành công"));
    }

    [Authorize(Roles = RoleNames.AdminOrStaff)]
    [HttpPatch("{orderId:int}/status")]
    public async Task<IActionResult> UpdateOrderStatus(int orderId, [FromBody] UpdateOrderStatusRequest request, CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }
        var canManageAll = User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Staff);
        var result = await _orderService.UpdateOrderStatusAsync(orderId, request.Status, userId, canManageAll, cancellationToken);
        return Ok(ApiResponse<UpdateOrderStatusResult>.Ok(result, "Cập nhật trạng thái đơn hàng thành công"));
    }

    [Authorize(Roles = RoleNames.AdminOrStaff)]
    [HttpPatch("{orderId:int}/payment-status")]
    public async Task<IActionResult> UpdatePaymentStatus(int orderId, [FromBody] UpdatePaymentStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await _orderService.UpdatePaymentStatusAsync(orderId, request.PaymentStatus, cancellationToken);
        return Ok(ApiResponse<UpdatePaymentStatusResult>.Ok(result, "Cập nhật trạng thái thanh toán đơn hàng thành công"));
    }
}


