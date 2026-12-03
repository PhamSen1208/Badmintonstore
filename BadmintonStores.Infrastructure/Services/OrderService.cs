using BadmintonStores.Application.DTOs.Orders;
using BadmintonStores.Application.Interfaces;
using BadmintonStores.Infrastructure.Data;
using BadmintonStores.Application.Common.Exceptions;
using Microsoft.EntityFrameworkCore;
using BadmintonStores.Domain.Enums;
using BadmintonStores.Domain.Entities;
namespace BadmintonStores.Infrastructure.Services;

public class OrderService : IOrderService
{
    private readonly AppDbContext _dbContext;
    private readonly ICouponService _couponService;

    public OrderService(AppDbContext dbContext, ICouponService couponService)
    {
        _dbContext = dbContext;
        _couponService = couponService;
    }

    public async Task<CreateOrderResult> CreateOrderAsync(CreateOrderDto request, CancellationToken cancellationToken = default)
    {
        //Tự động lấy userId của người dùng đăng nhập
        if(request.UserId.HasValue)
        {
            var customer = await _dbContext.Customers
                .FirstOrDefaultAsync(x => x.UserId == request.UserId.Value , cancellationToken);
            if(customer == null)
            {
                throw new NotFoundException("CUSTOMER_NOT_FOUND", "Khách hàng không tồn tại");
            }
            request.CustomerId = customer.Id;
        }

        ValidateRequest(request);
        var customerExists = await _dbContext.Customers.AnyAsync(c => c.Id == request.CustomerId, cancellationToken);
        if(!customerExists)
        {
            throw new NotFoundException("CUSTOMER_NOT_FOUND", "Khách hàng không tồn tại");
        }

        var warehouseExists = await _dbContext.Warehouses.AnyAsync(w => w.Id == request.WarehouseId, cancellationToken);
        if(!warehouseExists)
        {
            throw new NotFoundException("WAREHOUSE_NOT_FOUND", "Kho hàng không tồn tại");
        }

        PaymentMethod? paymentMethod = null;
        if (request.Payment != null)
        {
            paymentMethod = ParsePaymentMethod(request.Payment.PaymentMethod);
        }

        // Nhóm các item theo product variant id và tính tổng số lượng cho mỗi product variant để kiểm tra tồn kho (từ client)
        var orderItems = request.Items
            .GroupBy(i => i.ProductVariantId)
            .Select(g => new
            {
                ProductVariantId = g.Key,
                Quantity = g.Sum(i => i.Quantity)
            })
            .ToList();
        //Lấy danh sách product variant id (từ client)
        var productVariantIds = orderItems
            .Select(i => i.ProductVariantId)
            .Distinct()
            .ToList();

        // Truy vấn database để lấy thông tin chi tiết của các product variant (từ database)
        var variants = await _dbContext.ProductVariants
            .Include(v => v.Product)
            .Where(v => productVariantIds.Contains(v.Id))
            .ToListAsync(cancellationToken);

        // Kiểm tra xem tất cả product variant trong request có tồn tại trong database hay không
        if(variants.Count != productVariantIds.Count)
        {
            throw new NotFoundException("PRODUCT_VARIANTS_NOT_FOUND", "Một hoặc nhiều sản phẩm biến thể không tồn tại");
        }

        //Lấy thông tin tồn kho của các product variant trong warehouse chỉ định (từ database)
        var stocks = await _dbContext.Stocks
            .Where(s => s.WarehouseId == request.WarehouseId && productVariantIds.Contains(s.ProductVariantId))
            .ToListAsync(cancellationToken);

        var insufficientStockDetails = new List<object>(); // Danh sách chi tiết sản phẩm thiếu hàng
        foreach(var item in orderItems)
        {
            // Tìm thông tin tồn kho của product variant hiện tại
            var stock = stocks.FirstOrDefault(s => s.ProductVariantId == item.ProductVariantId);
            var availableQuantity = stock?.Quantity ?? 0;

            if(availableQuantity < item.Quantity)
            {
                insufficientStockDetails.Add(new
                {
                    productVariantId = item.ProductVariantId,
                    requestedQuantity = item.Quantity,
                    availableQuantity,
                    warehouseId = request.WarehouseId
                });
            }
        }

        if(insufficientStockDetails.Count > 0)
        {
            throw new InsufficientStockException(insufficientStockDetails);
        }

        // Tính toán subtotal, discount và total cho đơn hàng
        var subTotal = orderItems.Sum(item =>
        {
            var variant = variants.First(v => v.Id == item.ProductVariantId);
            var unitPrice = variant.SalePrice ?? variant.Price; // Nếu có giá sale thì dùng giá sale, không thì dùng giá gốc
            return unitPrice * item.Quantity;
        });

        decimal discountAmount = 0;
        int? usedCouponId = null;

        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            var couponValidation = await _couponService.ValidateAndCalculateCouponAsync(new BadmintonStores.Application.DTOs.Coupons.ValidateCouponRequestDto
            {
                CouponCode = request.CouponCode,
                OrderSubtotal = subTotal,
                CustomerId = request.CustomerId
            }, cancellationToken);

            if (couponValidation.IsValid)
            {
                discountAmount = couponValidation.DiscountAmount;
                usedCouponId = couponValidation.CouponId;
            }
        }

        decimal shippingFee = request.ShippingFee >= 0 ? request.ShippingFee : 0;
        decimal taxRate = request.TaxRate > 0 ? request.TaxRate : 0.08m; // Mặc định 8% VAT nếu không chỉ định
        decimal taxAmount = Math.Round((subTotal - discountAmount) * taxRate, 2);
        var totalAmount = Math.Round(
            subTotal - discountAmount + shippingFee + taxAmount,
            0,
            MidpointRounding.AwayFromZero);

        // Bắt đầu transaction để đảm bảo tính toàn vẹn dữ liệu
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Tạo đơn hàng
        var order = new Order
        {
            OrderCode = await GenerateOrderCodeAsync(cancellationToken),
            CustomerId = request.CustomerId,
            RecipientName = request.RecipientName,
            ShippingPhone = request.ShippingPhone,
            ShippingAddress = request.ShippingAddress,
            OrderDate = DateTime.UtcNow,
            Status = OrderStatus.Confirmed,
            PaymentStatus = PaymentStatus.Unpaid,
            Subtotal = subTotal,
            DiscountAmount = discountAmount,
            ShippingFee = shippingFee,
            TaxRate = taxRate,
            TaxAmount = taxAmount,
            TotalAmount = totalAmount,
            CreatedAt = DateTime.UtcNow,
            Note = request.Note
        };

        _dbContext.Orders.Add(order);
        await _dbContext.SaveChangesAsync(cancellationToken);

        // Tạo chi tiết đơn hàng
        var resultItems = new List<CreateOrderItemResult>();
        foreach(var item in orderItems)
        {
            var variant = variants.First(v => v.Id == item.ProductVariantId); // Lấy thông tin product variant từ database để đảm bảo dữ liệu chính xác, tránh việc client gửi sai thông tin như giá cả, tên sản phẩm, SKU,... (từ database)
            var product = variant.Product;
            var stock = stocks.First(s => s.ProductVariantId == item.ProductVariantId);
            var unitPrice = variant.SalePrice ?? variant.Price;
            var lineTotal = unitPrice * item.Quantity;
            var quantityBefore = stock.Quantity;
            var quantityAfter = quantityBefore - item.Quantity;

            var orderDetail = new OrderDetail
            {
                OrderId = order.Id,
                ProductId = product.Id,
                ProductVariantId = variant.Id,
                ProductName = product.ProductName,
                VariantName = BuildVariantName(variant),
                SKU = variant.SKU,
                Quantity = item.Quantity,
                UnitPrice = unitPrice,
                DiscountAmount = 0,
                LineTotal = lineTotal,
                CreatedAt = DateTime.UtcNow
            };

            _dbContext.OrderDetails.Add(orderDetail);
            stock.Quantity = quantityAfter;
            stock.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            // Tạo bản ghi inventory transaction để ghi nhận việc xuất kho do bán hàng
            var inventoryTransaction = new InventoryTransaction
            {
                TransactionCode = await GenerateInventoryTransactionCodeAsync(cancellationToken),
                WarehouseId = request.WarehouseId,
                ProductVariantId = variant.Id,
                TransactionType = InventoryTransactionType.Sale,
                Quantity = -item.Quantity,
                QuantityBefore = quantityBefore,
                QuantityAfter = quantityAfter,
                ReferenceType = InventoryReferenceType.Order,
                ReferenceId = order.Id,
                OrderId = order.Id,
                OrderDetailId = orderDetail.Id,
                Note = $"Sale order {order.OrderCode}",
                CreatedAt = DateTime.UtcNow
            };

            await _dbContext.InventoryTransactions.AddAsync(inventoryTransaction, cancellationToken);

            resultItems.Add(new CreateOrderItemResult // Trả response cho client
            {
                ProductVariantId = variant.Id,
                SKU = variant.SKU,
                ProductName = product.ProductName,
                UnitPrice = unitPrice,
                Quantity = item.Quantity,
                LineTotal = lineTotal
            });
        }

        CreateOrderPaymentResult? paymentResult = null;
        if(paymentMethod.HasValue)
        {
            var payment = new Payment
            {
                PaymentCode = await GeneratePaymentTransactionCodeAsync(cancellationToken),
                OrderId = order.Id,
                Amount = totalAmount,
                PaymentMethod = paymentMethod.Value,
                PaymentStatus = PaymentStatus.Unpaid,
                CreatedAt = DateTime.UtcNow
            };

            _dbContext.Payments.Add(payment);

            paymentResult = new CreateOrderPaymentResult // Trả response cho client
            {
                PaymentMethod = paymentMethod.Value.ToString().ToLowerInvariant(),
                PaymentStatus = payment.PaymentStatus.ToString().ToLowerInvariant(),
                Amount = totalAmount
            };
        }

        if (usedCouponId.HasValue)
        {
            await _couponService.RecordCouponUsageAsync(
                usedCouponId.Value,
                request.CustomerId,
                order.Id,
                subTotal,
                discountAmount,
                cancellationToken
            );
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new CreateOrderResult // Trả response cho client
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Status = order.Status.ToString().ToLowerInvariant(),
            PaymentStatus = order.PaymentStatus.ToString().ToLowerInvariant(),
            Subtotal = order.Subtotal,
            DiscountAmount = order.DiscountAmount,
            TotalAmount = order.TotalAmount,
            Items = resultItems,
            Payment = paymentResult
        };
    }

    public async Task<GetOrderDetailResult> GetOrderByIdAsync(int orderId, int requestingUserId, bool canManageAll, CancellationToken cancellationToken = default)
    {
        if(orderId <= 0)
        {
            throw new ValidationException("INVALID_ORDER_ID", "OrderId không hợp lệ");
        }

        //Lấy thông tin đơn hàng từ database, bao gồm cả chi tiết đơn hàng, thông tin thanh toán và thông tin khách hàng
        var order = await _dbContext.Orders
            .Include(o => o.Customer)
                .ThenInclude(c => c.User)
            .Include(o => o.OrderDetails)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == orderId && (canManageAll || o.Customer.UserId == requestingUserId), cancellationToken);

        if(order == null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", "Đơn hàng không tồn tại");
        }

        //ds ảnh dại diện sp có trong đơn hàng
        var productIds = order.OrderDetails.Select(o => o.ProductId).Distinct().ToList();
        var images = await _dbContext.ProductImages.Where(pi => productIds.Contains(pi.ProductId))
                .OrderByDescending(pi => pi.IsPrimary)
                .ThenBy(pi => pi.DisplayOrder)
                .ToListAsync(cancellationToken);

        var productImages = images.GroupBy(pi => pi.ProductId).ToDictionary(g => g.Key, g => g.First().ImageUrl);

        var payment = order.Payments.OrderByDescending(x => x.CreatedAt).FirstOrDefault();

        return new GetOrderDetailResult
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Status = order.Status.ToString().ToLowerInvariant(),
            PaymentStatus = order.PaymentStatus.ToString().ToLowerInvariant(),
            CustomerId = order.CustomerId,
            CustomerName = order.Customer?.FullName ?? string.Empty,
            RecipientName = order.RecipientName ?? order.Customer?.FullName,
            ShippingPhone = order.ShippingPhone ?? order.Customer?.User?.Phone,
            ShippingAddress = order.ShippingAddress,
            Note = order.Note,
            Subtotal = order.Subtotal,
            DiscountAmount = order.DiscountAmount,
            ShippingFee = order.ShippingFee,
            TaxRate = order.TaxRate,
            TaxAmount = order.TaxAmount,
            TotalAmount = order.TotalAmount,
            Items = order.OrderDetails.Select(od => new GetOrderDetailItemResult
            {
                ProductVariantId = od.ProductVariantId,
                SKU = od.SKU,
                ProductName = od.ProductName,
                ImageUrl = productImages.TryGetValue(od.ProductId, out var img) ? img : null,
                UnitPrice = od.UnitPrice,
                Quantity = od.Quantity,
                LineTotal = od.LineTotal
            }).ToList(),
            Payment = payment == null ? null : new GetOrderDetailPaymentResult
            {
                PaymentMethod = payment.PaymentMethod.ToString().ToLowerInvariant(),
                PaymentStatus = payment.PaymentStatus.ToString().ToLowerInvariant(),
                Amount = payment.Amount
            }
        };
    }

    public async Task<GetOrdersResult> GetOrdersAsync(GetOrdersQuery query, CancellationToken cancellationToken = default)
    {
        var page = query.PageNumber <= 0 ? 1 : query.PageNumber;
        var pageSize = query.PageSize <= 0 ? 20 : query.PageSize;

        pageSize = pageSize > 100 ? 100 : pageSize; // Giới hạn page size tối đa là 100 để tránh việc client gửi giá trị quá lớn

        //Lấy danh sách đơn hàng và thông tin khách hàng
        var ordersQuery = _dbContext.Orders.Include(c => c.Customer).AsQueryable();
        if(query.CustomerId.HasValue)
        {
            ordersQuery = ordersQuery.Where(o => o.CustomerId == query.CustomerId.Value); // Lọc theo customer id nếu client gửi
        }

        if(!string.IsNullOrWhiteSpace(query.Status))
        {
            var paymentSatus = ParseOrderStatus(query.Status);
            ordersQuery = ordersQuery.Where(o => o.Status == paymentSatus); // Lọc theo order status nếu client gửi
        }

        if(!string.IsNullOrWhiteSpace(query.PaymentStatus))
        {
            var paymentSatus = ParsePaymentStatus(query.PaymentStatus);
            ordersQuery = ordersQuery.Where(o => o.PaymentStatus == paymentSatus); // Lọc theo payment status nếu client gửi
        }

        var totalItems = await ordersQuery.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalItems / (double)pageSize);

        var items = await ordersQuery
            .OrderByDescending(o => o.OrderDate)
            .Skip((page - 1) * pageSize) // Bỏ qua các bản ghi của các trang trước đó
            .Take(pageSize) // Lấy số bản ghi của trang hiện tại
            .Select(o => new GetOrdersItemResult
            {
                OrderId = o.Id,
                OrderCode = o.OrderCode,
                CustomerId = o.CustomerId,
                CustomerName = o.Customer.FullName,
                OrderDate = o.OrderDate,
                Status = o.Status.ToString().ToLowerInvariant(),
                PaymentStatus = o.PaymentStatus.ToString().ToLowerInvariant(),
                PaymentMethod = o.Payments
                    .OrderByDescending(payment => payment.CreatedAt)
                    .Select(payment => payment.PaymentMethod.ToString().ToLowerInvariant())
                    .FirstOrDefault() ?? string.Empty,
                TotalAmount = o.TotalAmount
            })
            .ToListAsync(cancellationToken);

        // Trả về kết quả phân trang cho client
        return new GetOrdersResult
        {
            Items = items,
            PageNumber = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            TotalPages = totalPages
        };
    }

    public async Task<CancelOrderResult> CancelOrderResultAsync(int orderId, int requestingUserId, bool canManageAll, CancellationToken cancellationToken = default)
    {
        if(orderId <= 0)
        {
            throw new ValidationException("INVALID_ORDER_ID", "OrderId không hợp lệ");
        }
        var order = await _dbContext.Orders
            .Include(o => o.OrderDetails)
            .Include(o => o.Payments)
            .Include(o => o.Customer)
            .FirstOrDefaultAsync(o => o.Id == orderId && (canManageAll || o.Customer.UserId == requestingUserId), cancellationToken); // Lấy thông tin đơn hàng từ database

        if(order == null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", "Đơn hàng không tồn tại");
        }

        if(order.Status == OrderStatus.Cancelled)
        {
            throw new ValidationException("ORDER_ALREADY_CANCELLED", "Đơn hàng đã được hủy trước đó");
        }

        var activeVnPayAttempt = await _dbContext.Payments.AnyAsync(
            payment => payment.OrderId == order.Id &&
                payment.PaymentMethod == PaymentMethod.VnPay &&
                payment.PaymentStatus == PaymentStatus.Unpaid &&
                payment.CreatedAt > DateTime.UtcNow.AddMinutes(-15),
            cancellationToken);

        if (activeVnPayAttempt)
        {
            throw new ValidationException(
                "VNPAY_PAYMENT_IN_PROGRESS",
                "Không thể hủy đơn hàng khi giao dịch VNPAY vẫn còn hiệu lực");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        // Tìm các giao dịch bán âm của đơn
        var saleTransactions = await _dbContext.InventoryTransactions
            .Where(t =>
                t.OrderId == order.Id &&
                t.OrderDetailId != null &&
                t.TransactionType == InventoryTransactionType.Sale &&
                t.Quantity < 0)
            .ToListAsync(cancellationToken);


        foreach(var detail in order.OrderDetails)
        {
            var sale = saleTransactions.SingleOrDefault(t => t.OrderDetailId == detail.Id);

            if(sale is null || sale.Quantity != -detail.Quantity)
            {
                throw new InvalidOperationException($"Không tìm thấy giao dịch xuất kho khớp với chi tiết đơn {detail.Id}");
            }

            var stock = await _dbContext.Stocks
                .SingleOrDefaultAsync(s => s.WarehouseId == sale.WarehouseId && s.ProductVariantId == detail.ProductVariantId, cancellationToken);
            if(stock == null)
            {
                throw new NotFoundException("STOCK_NOT_FOUND", $"Không tìm thấy thông tin tồn kho cho sản phẩm biến thể id {detail.ProductVariantId}");
            }

            var before = stock.Quantity;
            stock.Quantity += detail.Quantity;
            stock.UpdatedAt = DateTime.UtcNow;

            //Tạo bản ghi inventory transaction để ghi nhận việc nhập kho do hủy đơn hàng
            var inventoryTransaction = new InventoryTransaction
            {
                TransactionCode = await GenerateInventoryTransactionCodeAsync(cancellationToken),
                WarehouseId = stock.WarehouseId,
                TransactionType = InventoryTransactionType.SaleReversal,
                Quantity = detail.Quantity,
                QuantityBefore = before,
                QuantityAfter = stock.Quantity,
                ReferenceType = InventoryReferenceType.Order,
                ReferenceId = order.Id,
                OrderId = order.Id,
                OrderDetailId = detail.Id,
                Note = $"Hủy đơn hàng {order.OrderCode}",
                CreatedAt = DateTime.UtcNow
            };
            _dbContext.InventoryTransactions.Add(inventoryTransaction);
        }

        order.Status = OrderStatus.Cancelled;
        var paidVnPayPayment = order.Payments
            .Where(payment =>
                payment.PaymentMethod == PaymentMethod.VnPay &&
                payment.PaymentStatus == PaymentStatus.Paid)
            .OrderByDescending(payment => payment.PaidAt ?? payment.CreatedAt)
            .FirstOrDefault();

        if (paidVnPayPayment is not null)
        {
            order.PaymentStatus = PaymentStatus.RefundPending;
            paidVnPayPayment.PaymentStatus = PaymentStatus.RefundPending;
            paidVnPayPayment.RefundRequestId = null;
            paidVnPayPayment.UpdatedAt = DateTime.UtcNow;
        }

        var couponHistory =  await _dbContext.CouponHistories.FirstOrDefaultAsync(ch => ch.OrderId == orderId, cancellationToken);
        if(couponHistory != null)
        {
            var coupon = await _dbContext.Coupons.FirstOrDefaultAsync(c => c.Id == couponHistory.CouponId, cancellationToken);

            if(coupon != null && coupon.QuantityUsed > 0)
            {
                coupon.QuantityUsed--;
            }
            _dbContext.CouponHistories.Remove(couponHistory);
        }

        order.UpdatedAt = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new CancelOrderResult
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Status = order.Status.ToString().ToLowerInvariant()
        };
    }
    public async Task<UpdateOrderStatusResult> UpdateOrderStatusAsync(int orderId, string status, int requestingUserId, bool canManageAll, CancellationToken cancellationToken = default)
    {
        if(orderId <= 0)
        {
            throw new ValidationException("INVALID_ORDER_ID", "OrderId không hợp lệ");
        }

        var newStatus = ParseOrderStatus(status);
        var order = await _dbContext.Orders
            .Include(o => o.OrderDetails)
            .Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if(order == null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", $"Không tìm thấy đơn hàng với Id = {orderId}");
        }

        if(order.Status == OrderStatus.Shipping && newStatus != OrderStatus.Completed && newStatus != OrderStatus.Cancelled)
        {
            throw new ValidationException("INVALID_STATUS_TRANSITION", $"Không thể chuyển đơn hàng từ trạng thái {order.Status} sang {newStatus}");
        }

        if(order.Status == OrderStatus.Completed)
        {
            throw new ValidationException("ORDER_ALREADY_COMPLETED", "Đơn hàng đã được hoàn thành trước đó");
        }

        if(order.Status == OrderStatus.Cancelled)
        {
            throw new ValidationException("ORDER_ALREADY_CANCELLED", "Đơn hàng đã được hủy trước đó");
        }

        if(newStatus == OrderStatus.Completed && 
            order.PaymentStatus == PaymentStatus.Unpaid && 
            order.Payments.Any(payment => payment.PaymentMethod == PaymentMethod.Cash))
        {
            throw new ValidationException(
                "CASH_PAYMENT_CONFIRMATION_REQUIRED",
                "Cần xác nhận đã thu tiền mặt trước khi hoàn tất đơn hàng.");
        }

        if (newStatus == OrderStatus.Completed &&
            order.PaymentStatus == PaymentStatus.Unpaid &&
            order.Payments.Any(payment => payment.PaymentMethod == PaymentMethod.VnPay))
        {
            throw new ValidationException(
                "VNPAY_PAYMENT_REQUIRED",
                "Không thể hoàn tất đơn hàng VNPay khi chưa xác nhận thanh toán");
        }

        if(newStatus == OrderStatus.Cancelled)
        {
            var cancelResult = await CancelOrderResultAsync(orderId, requestingUserId, canManageAll, cancellationToken);

            return new UpdateOrderStatusResult
            {
                OrderId = cancelResult.OrderId,
                OrderCode = cancelResult.OrderCode,
                Status = cancelResult.Status
            };
        }
        //Cập nhật lại trạng thái đơn hàng
        order.Status = newStatus;
        order.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new UpdateOrderStatusResult
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Status = order.Status.ToString().ToLowerInvariant()
        };
    }

    public async Task<UpdateOrderNoteResult> UpdateOrderNoteAsync(UpdateOrderNoteDto request, CancellationToken cancellationToken = default)
    {
        if(request.OrderId <= 0)
        {
            throw new ValidationException("INVALID_ORDER_ID", "OrderId không hợp lệ");
        }

        if(request.Note != null && request.Note.Length > 1000)
        {
            throw new ValidationException("NOTE_TOO_LONG", "Ghi chú không được vượt quá 1000 ký tự");
        }

        var order = await _dbContext.Orders.FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if(order == null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", "Đơn hàng không tồn tại");
        }

        order.Note = request.Note;
        order.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new UpdateOrderNoteResult
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Note = order.Note
        };
    }

    public async Task<GetOrdersResult> GetMyOrdersAsync(int userId, int pageNumber, int pageSize, CancellationToken cancellationToken = default)
    {
        var customer = await _dbContext.Customers.FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if(customer == null)
        {
            return new GetOrdersResult();
        }
        var query = new GetOrdersQuery
        {
            CustomerId = customer.Id,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
        return await GetOrdersAsync(query, cancellationToken);
    }

    public async Task<UpdatePaymentStatusResult> ConfirmCashPaymentAsync (int orderId, CancellationToken cancellationToken = default)
    {
        if(orderId <= 0)
        {
            throw new ValidationException("INVALID_ORDER_ID", "OrderId không hợp lệ");
        }
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var order = await _dbContext.Orders
            .Include(p => p.Payments)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if(order == null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", $"Không tìm thấy đơn hàng với Id = {orderId}");
        }
        if(order.Status == OrderStatus.Cancelled)
        {
            throw new ValidationException("ORDER_CANCELLED", "Không thể xác nhận thanh toán khi đơn hàng đã bị hủy");
        }
        if(order.PaymentStatus != PaymentStatus.Unpaid)
        {
            throw new ValidationException("ORDER_NOT_UNPAID", "Đơn hàng không ở trạng thái chưa thanh toán");
        }

        var cashPayment = order.Payments.FirstOrDefault(p => p.PaymentMethod == PaymentMethod.Cash && p.PaymentStatus == PaymentStatus.Unpaid);
        if(cashPayment == null)
        {
            throw new ValidationException("CASH_PAYMENT_NOT_FOUND", "Không tìm thấy giao dịch thanh toán tiền mặt chưa được xác nhận");
        }

        var now = DateTime.UtcNow;
        cashPayment.PaymentStatus = PaymentStatus.Paid;
        cashPayment.PaidAt = now;
        cashPayment.UpdatedAt = now;

        order.PaymentStatus = PaymentStatus.Paid;
        order.UpdatedAt = now;

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new UpdatePaymentStatusResult
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            PaymentStatus = PaymentStatus.Paid.ToString().ToLowerInvariant()
        };
    }

    private static void ValidateRequest(CreateOrderDto request)
    {
        if(request.CustomerId <= 0)
        {
            throw new ValidationException("INVALID_CUSTOMER_ID", "CustomerId không hợp lệ");
        }

        if(request.WarehouseId <= 0)
        {
            throw new ValidationException("INVALID_WAREHOUSE_ID", "WarehouseId không hợp lệ");
        }

        if(request.Items.Count <= 0)
        {
            throw new ValidationException("ORDER_ITEMS_REQUIRED", "Đơn hàng phải có ít nhất một sản phẩm");
        }

        foreach(var item in request.Items)
        {
            if(item.ProductVariantId <= 0)
            {
                throw new ValidationException("INVALID_PRODUCT_VARIANT_ID", "ProductVariantId không hợp lệ");
            }

            if(item.Quantity <= 0)
            {
                throw new ValidationException("INVALID_QUANTITY", "Số lượng phải lớn hơn 0");
            }
        }

        if(request.Payment != null && string.IsNullOrEmpty(request.Payment.PaymentMethod))
        {
            throw new ValidationException("INVALID_PAYMENT_METHOD", "Phương thức thanh toán là bắt buộc");
        }
    }

    // Nhận payment method từ request và chuyển đổi thành enum PaymentMethod
    private static PaymentMethod ParsePaymentMethod(string paymentMethod)
    {
        return paymentMethod.Trim().ToLower() switch
        {
            "cash" => PaymentMethod.Cash,
            "bank_transfer" => PaymentMethod.BankTransfer,
            "vnpay" => PaymentMethod.VnPay,
            _ => throw new ValidationException("INVALID_PAYMENT_METHOD", $"Phương thức thanh toán '{paymentMethod}' không được hỗ trợ")
        };
    }

    private static PaymentStatus ParsePaymentStatus(string status)
    {
        return status.Trim().ToLower() switch
        {
            "paid" => PaymentStatus.Paid,
            "unpaid" => PaymentStatus.Unpaid,
            "refunded" => PaymentStatus.Refunded,
            "failed" => PaymentStatus.Failed,
            "refundpending" => PaymentStatus.RefundPending,
            "refundfailed" => PaymentStatus.RefundFailed,
            _ => throw new ValidationException("INVALID_PAYMENT_STATUS", $"Trạng thái thanh toán '{status}' không hợp lệ")
        };
    }

    private static OrderStatus ParseOrderStatus(string status)
    {
        return status.Trim().ToLower() switch
        {
            "pending" => OrderStatus.Pending,
            "confirmed" => OrderStatus.Confirmed,
            "shipping" => OrderStatus.Shipping,
            "completed" => OrderStatus.Completed,
            "cancelled" => OrderStatus.Cancelled,
            _ => throw new ValidationException("INVALID_ORDER_STATUS", $"Trạng thái đơn hàng '{status}' không hợp lệ")
        };
    }

    private static string BuildVariantName(ProductVariant variant)
    {
        var parts = new [] {variant.Color, variant.Size}
            .Where(s => !string.IsNullOrWhiteSpace(s));
        return string.Join(" - ", parts);
    }

    private async Task<string> GenerateOrderCodeAsync(CancellationToken cancellationToken)
    {
        var count = await _dbContext.Orders.CountAsync(cancellationToken);
        return $"ORD{count + 1:000000}"; // Ví dụ: ORD0000001, ORD0000002, ...
    }

    private async Task<string> GenerateInventoryTransactionCodeAsync(CancellationToken cancellationToken)
    {
        var count = await _dbContext.InventoryTransactions.CountAsync(cancellationToken);
        return $"INV{count + 1:000000}"; // Ví dụ: INV0000001, INV0000002, ...
    }

    private async Task<string> GeneratePaymentTransactionCodeAsync(CancellationToken cancellationToken)
    {
        var count = await _dbContext.Payments.CountAsync(cancellationToken);
        return $"PAY{count + 1:000000}"; // Ví dụ: PAY0000001, PAY0000002, ...
    }
}