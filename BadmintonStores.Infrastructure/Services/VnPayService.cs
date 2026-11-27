using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BadmintonStores.Application.Common.Exceptions;
using BadmintonStores.Application.Common.Settings;
using BadmintonStores.Application.DTOs.Payments;
using BadmintonStores.Application.Interfaces;
using BadmintonStores.Domain.Entities;
using BadmintonStores.Domain.Enums;
using BadmintonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BadmintonStores.Infrastructure.Services;

public sealed class VnPayService : IVnPayService
{
    private static readonly TimeSpan PaymentLifetime = TimeSpan.FromMinutes(15);

    private readonly AppDbContext _dbContext;
    private readonly VnPaySettings _settings;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<VnPayService> _logger;

    public VnPayService(
        AppDbContext dbContext,
        IOptions<VnPaySettings> settings,
        IHttpClientFactory httpClientFactory,
        ILogger<VnPayService> logger)
    {
        _dbContext = dbContext;
        _settings = settings.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public void ValidateConfiguration()
    {
        if (string.IsNullOrWhiteSpace(_settings.TmnCode) ||
            string.IsNullOrWhiteSpace(_settings.HashSecret))
        {
            throw new InvalidOperationException(
                "VNPAY is not configured. Set VnPay:TmnCode and VnPay:HashSecret using .NET User Secrets.");
        }

        if (_settings.TmnCode.Length != 8 ||
            !Uri.TryCreate(_settings.PaymentUrl, UriKind.Absolute, out var paymentUri) ||
            paymentUri.Scheme != Uri.UriSchemeHttps ||
        !Uri.TryCreate(_settings.RefundUrl, UriKind.Absolute, out var refundUri) ||
        refundUri.Scheme != Uri.UriSchemeHttps ||
            !Uri.TryCreate(_settings.ReturnUrl, UriKind.Absolute, out _) ||
            !Uri.TryCreate(_settings.FrontendReturnUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("VNPAY configuration contains an invalid merchant code or URL.");
        }
    }

    public async Task<string> CreatePaymentUrlAsync(
        int orderId,
        int requestingUserId,
        bool canManageAll,
        string clientIpAddress,
        CancellationToken cancellationToken = default)
    {
        ValidateConfiguration();

        var order = await _dbContext.Orders
            .Include(x => x.Payments)
            .FirstOrDefaultAsync(
                x => x.Id == orderId &&
                     (canManageAll || x.Customer.UserId == requestingUserId),
                cancellationToken);

        if (order is null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", "Đơn hàng không tồn tại");
        }

        if (order.PaymentStatus != PaymentStatus.Unpaid || order.Status is OrderStatus.Cancelled or OrderStatus.Completed)
        {
            throw new ValidationException("ORDER_NOT_PAYABLE", "Đơn hàng không còn ở trạng thái có thể thanh toán");
        }

        var latestPayment = order.Payments
            .Where(x => x.PaymentMethod == PaymentMethod.VnPay)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefault();

        if (latestPayment is null)
        {
            throw new ValidationException("VNPAY_PAYMENT_NOT_FOUND", "Không tìm thấy giao dịch VNPAY cho đơn hàng");
        }

        var now = DateTime.UtcNow;
        if (latestPayment.PaymentStatus == PaymentStatus.Unpaid && latestPayment.CreatedAt > now.Subtract(PaymentLifetime))
        {
            return BuildPaymentUrl(order, latestPayment, clientIpAddress, now);
        }

        if (latestPayment.PaymentStatus == PaymentStatus.Unpaid)
        {
            latestPayment.PaymentStatus = PaymentStatus.Failed;
            latestPayment.UpdatedAt = now;
        }

        var retryPayment = new Payment
        {
            PaymentCode = $"VNP{Guid.NewGuid():N}".ToUpperInvariant(),
            OrderId = order.Id,
            Amount = order.TotalAmount,
            PaymentMethod = PaymentMethod.VnPay,
            PaymentStatus = PaymentStatus.Unpaid,
            CreatedAt = now
        };

        _dbContext.Payments.Add(retryPayment);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return BuildPaymentUrl(order, retryPayment, clientIpAddress, now);
    }

    public async Task<VnPayCallbackResult> ProcessCallbackAsync(IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken = default)
    {
        ValidateConfiguration();

        if (!IsValidSignature(parameters))
        {
            return new VnPayCallbackResult("97", "Invalid signature", false, null, null);
        }

        var transactionReference = GetValue(parameters, "vnp_TxnRef");
        var merchantCode = GetValue(parameters, "vnp_TmnCode");
        var amountText = GetValue(parameters, "vnp_Amount");
        var responseCode = GetValue(parameters, "vnp_ResponseCode");
        var transactionStatus = GetValue(parameters, "vnp_TransactionStatus");
        var transactionId = GetValue(parameters, "vnp_TransactionNo");
        var transactionDate = GetValue(parameters, "vnp_PayDate");

        if (string.IsNullOrWhiteSpace(transactionReference) ||
            string.IsNullOrWhiteSpace(merchantCode) ||
            string.IsNullOrWhiteSpace(amountText) ||
            string.IsNullOrWhiteSpace(responseCode) ||
            string.IsNullOrWhiteSpace(transactionStatus) ||
            string.IsNullOrWhiteSpace(transactionId))
        {
            return new VnPayCallbackResult("99", "Missing required parameters", false, null, null);
        }

        if (!string.Equals(merchantCode, _settings.TmnCode, StringComparison.Ordinal))
        {
            return new VnPayCallbackResult("97", "Invalid merchant", false, null, null);
        }

        if (!long.TryParse(amountText, NumberStyles.None, CultureInfo.InvariantCulture, out var receivedAmount))
        {
            return new VnPayCallbackResult("04", "Invalid amount", false, null, null);
        }

        var payment = await _dbContext.Payments
            .Include(x => x.Order)
            .FirstOrDefaultAsync(x => x.PaymentCode == transactionReference, cancellationToken);

        if (payment is null || payment.PaymentMethod != PaymentMethod.VnPay)
        {
            return new VnPayCallbackResult("01", "Order not found", false, null, null);
        }

        var order = payment.Order;
        var expectedAmount = ToVnPayAmount(payment.Amount);
        if (receivedAmount != expectedAmount)
        {
            return new VnPayCallbackResult("04", "Invalid amount", false, order.Id, order.OrderCode);
        }

        if (order.PaymentStatus == PaymentStatus.Paid)
        {
            return new VnPayCallbackResult("02", "Order already confirmed", true, order.Id, order.OrderCode);
        }

        if (payment.PaymentStatus != PaymentStatus.Unpaid)
        {
            if (order.Status == OrderStatus.Cancelled &&
                payment.PaymentStatus == PaymentStatus.RefundPending)
            {
                return new VnPayCallbackResult(
                    "00",
                    "Payment was received after cancellation and is awaiting refund",
                    false,
                    order.Id,
                    order.OrderCode,
                    IsRefundPending: true);
            }

            return new VnPayCallbackResult("02", "Payment already processed", false, order.Id, order.OrderCode);
        }

        var now = DateTime.UtcNow;
        payment.TransactionId = transactionId;
        payment.UpdatedAt = now;

        var isSuccessful = responseCode == "00" && transactionStatus == "00";
        if (isSuccessful)
        {
            payment.PaidAt = now;
            payment.VnPayTransactionDate = IsValidVnPayDate(transactionDate) ? transactionDate : null;
            if (order.Status == OrderStatus.Cancelled)
            {
                payment.PaymentStatus = PaymentStatus.RefundPending;
                order.PaymentStatus = PaymentStatus.RefundPending;
            }
            else
            {
                payment.PaymentStatus = PaymentStatus.Paid;
                order.PaymentStatus = PaymentStatus.Paid;
            }

            order.UpdatedAt = now;
        }
        else
        {
            payment.PaymentStatus = PaymentStatus.Failed;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (isSuccessful && order.Status == OrderStatus.Cancelled)
        {
            return new VnPayCallbackResult(
                "00",
                "Payment was received after cancellation and is awaiting refund",
                false,
                order.Id,
                order.OrderCode,
                IsRefundPending: true);
        }

        return new VnPayCallbackResult(
            "00",
            isSuccessful ? "Confirm Success" : "Payment failed",
            isSuccessful,
            order.Id,
            order.OrderCode);
    }

    public async Task<VnPayRefundResult> RefundOrderAsync(
        int orderId,
        int requestingUserId,
        string clientIpAddress,
        CancellationToken cancellationToken = default)
    {
        ValidateConfiguration();

        var order = await _dbContext.Orders
            .AsNoTracking()
            .Include(x => x.Payments)
            .FirstOrDefaultAsync(x => x.Id == orderId, cancellationToken);

        if (order is null)
        {
            throw new NotFoundException("ORDER_NOT_FOUND", "Đơn hàng không tồn tại");
        }

        if (order.Status != OrderStatus.Cancelled)
        {
            throw new ValidationException(
                "ORDER_NOT_CANCELLED",
                "Chỉ có thể hoàn tiền cho đơn hàng đã hủy");
        }

        var payment = order.Payments
            .Where(x =>
                x.PaymentMethod == PaymentMethod.VnPay &&
                x.PaymentStatus is PaymentStatus.RefundPending or PaymentStatus.RefundFailed)
            .OrderByDescending(x => x.PaidAt ?? x.CreatedAt)
            .FirstOrDefault();

        if (payment is null || order.PaymentStatus is not (PaymentStatus.RefundPending or PaymentStatus.RefundFailed))
        {
            throw new ValidationException(
                "VNPAY_REFUND_NOT_AVAILABLE",
                "Không có khoản thanh toán VNPay đang chờ hoàn tiền cho đơn hàng này");
        }

        if (string.IsNullOrWhiteSpace(payment.TransactionId) ||
            !IsValidVnPayDate(payment.VnPayTransactionDate))
        {
            throw new ValidationException(
                "VNPAY_REFUND_DATA_MISSING",
                "Thiếu mã giao dịch hoặc ngày thanh toán gốc của VNPay; cần đối soát thủ công");
        }

        if (payment.PaymentStatus == PaymentStatus.RefundPending &&
            !string.IsNullOrWhiteSpace(payment.RefundRequestId))
        {
            return BuildRefundResult(
                order,
                PaymentStatus.RefundPending,
                "pending",
                "Yêu cầu hoàn tiền đã được gửi hoặc đang được đối soát. Không gửi lại; hãy kiểm tra trạng thái với VNPay.");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;

        await using (var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            var claimed = await _dbContext.Payments
                .Where(x =>
                    x.Id == payment.Id &&
                    ((x.PaymentStatus == PaymentStatus.RefundPending && x.RefundRequestId == null) ||
                     x.PaymentStatus == PaymentStatus.RefundFailed))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.PaymentStatus, PaymentStatus.RefundPending)
                    .SetProperty(x => x.RefundRequestId, requestId)
                    .SetProperty(x => x.UpdatedAt, now), cancellationToken);

            if (claimed == 0)
            {
                throw new ValidationException(
                    "VNPAY_REFUND_ALREADY_PROCESSING",
                    "Yêu cầu hoàn tiền đã được gửi hoặc đang được xử lý");
            }

            var orderUpdated = await _dbContext.Orders
                .Where(x =>
                    x.Id == order.Id &&
                    x.Status == OrderStatus.Cancelled &&
                    (x.PaymentStatus == PaymentStatus.RefundPending ||
                     x.PaymentStatus == PaymentStatus.RefundFailed))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.PaymentStatus, PaymentStatus.RefundPending)
                    .SetProperty(x => x.UpdatedAt, now), cancellationToken);

            if (orderUpdated == 0)
            {
                throw new ValidationException(
                    "VNPAY_REFUND_ALREADY_PROCESSING",
                    "Trạng thái đơn hàng đã thay đổi; tải lại đơn hàng trước khi thử lại");
            }

            await transaction.CommitAsync(cancellationToken);
        }

        var requestData = BuildRefundRequest(
            order,
            payment,
            requestId,
            requestingUserId,
            clientIpAddress,
            now);

        string responseJson;
        try
        {
            var requestBody = requestData.ToDictionary(
                item => item.Key,
                item => (object)item.Value,
                StringComparer.Ordinal);
            requestBody["vnp_Amount"] = ToVnPayAmount(payment.Amount);
            using var content = new StringContent(
                JsonSerializer.Serialize(requestBody),
                Encoding.UTF8,
                "application/json");
            using var response = await _httpClientFactory
                .CreateClient("VnPay")
                .PostAsync(_settings.RefundUrl, content, cancellationToken);

            responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "VNPay refund request {RequestId} returned HTTP {StatusCode}; leaving it pending for reconciliation",
                    requestId,
                    (int)response.StatusCode);

                return BuildRefundResult(
                    order,
                    PaymentStatus.RefundPending,
                    "pending",
                    "VNPay chưa xác nhận kết quả hoàn tiền. Không gửi lại; cần đối soát giao dịch.");
            }
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(
                exception,
                "VNPay refund request {RequestId} did not receive a definitive response",
                requestId);

            return BuildRefundResult(
                order,
                PaymentStatus.RefundPending,
                "pending",
                "Không nhận được xác nhận từ VNPay. Không gửi lại; cần đối soát giao dịch.");
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                exception,
                "VNPay refund request {RequestId} timed out",
                requestId);

            return BuildRefundResult(
                order,
                PaymentStatus.RefundPending,
                "pending",
                "VNPay chưa phản hồi kịp thời. Không gửi lại; cần đối soát giao dịch.");
        }

        Dictionary<string, string> responseData;
        try
        {
            using var document = JsonDocument.Parse(responseJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("VNPay refund response must be a JSON object.");
            }

            responseData = document.RootElement
                .EnumerateObject()
                .ToDictionary(
                    property => property.Name,
                    property => property.Value.ValueKind == JsonValueKind.String
                        ? property.Value.GetString() ?? string.Empty
                        : property.Value.GetRawText(),
                    StringComparer.Ordinal);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(
                exception,
                "VNPay refund request {RequestId} returned invalid JSON; leaving it pending for reconciliation",
                requestId);

            return BuildRefundResult(
                order,
                PaymentStatus.RefundPending,
                "pending",
                "Phản hồi VNPay không hợp lệ. Không gửi lại; cần đối soát giao dịch.");
        }

        if (!IsValidRefundResponseSignature(responseData) ||
            GetValue(responseData, "vnp_TmnCode") != _settings.TmnCode ||
            GetValue(responseData, "vnp_TxnRef") != payment.PaymentCode ||
            GetValue(responseData, "vnp_Amount") != ToVnPayAmount(payment.Amount).ToString(CultureInfo.InvariantCulture) ||
            GetValue(responseData, "vnp_TransactionType") != "02" ||
            string.IsNullOrWhiteSpace(GetValue(responseData, "vnp_TransactionNo")))
        {
            _logger.LogWarning(
                "VNPay refund request {RequestId} returned an unverifiable or mismatched response",
                requestId);

            return BuildRefundResult(
                order,
                PaymentStatus.RefundPending,
                "pending",
                "Không thể xác minh phản hồi VNPay. Không gửi lại; cần đối soát giao dịch.");
        }

        if (GetValue(responseData, "vnp_ResponseCode") != "00")
        {
            await UpdateRefundStatusAsync(
                order.Id,
                payment.Id,
                requestId,
                PaymentStatus.RefundFailed,
                refundTransactionId: null,
                clearRequestId: true,
                cancellationToken);

            _logger.LogWarning(
                "VNPay rejected refund request {RequestId} with response code {ResponseCode}",
                requestId,
                GetValue(responseData, "vnp_ResponseCode"));

            return BuildRefundResult(
                order,
                PaymentStatus.RefundFailed,
                "rejected",
                "VNPay từ chối yêu cầu hoàn tiền. Có thể kiểm tra thông tin rồi gửi yêu cầu mới.");
        }

        await UpdateRefundStatusAsync(
            order.Id,
            payment.Id,
            requestId,
            PaymentStatus.Refunded,
            GetValue(responseData, "vnp_TransactionNo"),
            clearRequestId: false,
            cancellationToken);

        return BuildRefundResult(
            order,
            PaymentStatus.Refunded,
            "refunded",
            "VNPay đã xác nhận hoàn tiền thành công.");
    }

    private Dictionary<string, string> BuildRefundRequest(
        Order order,
        Payment payment,
        string requestId,
        int requestingUserId,
        string clientIpAddress,
        DateTime utcNow)
    {
        var localNow = new DateTimeOffset(utcNow, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(7));
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_RequestId"] = requestId,
            ["vnp_Version"] = "2.1.0",
            ["vnp_Command"] = "refund",
            ["vnp_TmnCode"] = _settings.TmnCode,
            ["vnp_TransactionType"] = "02",
            ["vnp_TxnRef"] = payment.PaymentCode,
            ["vnp_Amount"] = ToVnPayAmount(payment.Amount).ToString(CultureInfo.InvariantCulture),
            ["vnp_TransactionNo"] = payment.TransactionId!,
            ["vnp_TransactionDate"] = payment.VnPayTransactionDate!,
            ["vnp_CreateBy"] = requestingUserId.ToString(CultureInfo.InvariantCulture),
            ["vnp_CreateDate"] = localNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["vnp_IpAddr"] = NormalizeIpAddress(clientIpAddress),
            ["vnp_OrderInfo"] = $"Hoan tien don hang {order.OrderCode}"
        };

        var signatureData = string.Join(
            "|",
            parameters["vnp_RequestId"],
            parameters["vnp_Version"],
            parameters["vnp_Command"],
            parameters["vnp_TmnCode"],
            parameters["vnp_TransactionType"],
            parameters["vnp_TxnRef"],
            parameters["vnp_Amount"],
            parameters["vnp_TransactionNo"],
            parameters["vnp_TransactionDate"],
            parameters["vnp_CreateBy"],
            parameters["vnp_CreateDate"],
            parameters["vnp_IpAddr"],
            parameters["vnp_OrderInfo"]);

        parameters["vnp_SecureHash"] = CreateSignature(signatureData);
        return parameters;
    }

    private async Task UpdateRefundStatusAsync(
        int orderId,
        int paymentId,
        string requestId,
        PaymentStatus status,
        string? refundTransactionId,
        bool clearRequestId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var paymentUpdated = await _dbContext.Payments
            .Where(x =>
                x.Id == paymentId &&
                x.PaymentStatus == PaymentStatus.RefundPending &&
                x.RefundRequestId == requestId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.PaymentStatus, status)
                .SetProperty(x => x.RefundRequestId, clearRequestId ? null : requestId)
                .SetProperty(x => x.RefundTransactionId, refundTransactionId)
                .SetProperty(x => x.UpdatedAt, DateTime.UtcNow), cancellationToken);

        var orderUpdated = paymentUpdated == 0
            ? 0
            : await _dbContext.Orders
                .Where(x => x.Id == orderId && x.PaymentStatus == PaymentStatus.RefundPending)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.PaymentStatus, status)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow), cancellationToken);

        if (paymentUpdated == 0 || orderUpdated == 0)
        {
            throw new InvalidOperationException("VNPAY refund result could not be synchronized with the order.");
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private bool IsValidRefundResponseSignature(IReadOnlyDictionary<string, string> response)
    {
        var suppliedHash = GetValue(response, "vnp_SecureHash");
        if (string.IsNullOrWhiteSpace(suppliedHash))
        {
            return false;
        }

        var signatureData = string.Join(
            "|",
            GetValue(response, "vnp_ResponseId") ?? string.Empty,
            GetValue(response, "vnp_Command") ?? string.Empty,
            GetValue(response, "vnp_ResponseCode") ?? string.Empty,
            GetValue(response, "vnp_Message") ?? string.Empty,
            GetValue(response, "vnp_TmnCode") ?? string.Empty,
            GetValue(response, "vnp_TxnRef") ?? string.Empty,
            GetValue(response, "vnp_Amount") ?? string.Empty,
            GetValue(response, "vnp_BankCode") ?? string.Empty,
            GetValue(response, "vnp_PayDate") ?? string.Empty,
            GetValue(response, "vnp_TransactionNo") ?? string.Empty,
            GetValue(response, "vnp_TransactionType") ?? string.Empty,
            GetValue(response, "vnp_TransactionStatus") ?? string.Empty,
            GetValue(response, "vnp_OrderInfo") ?? string.Empty);
        var expectedHash = CreateSignature(signatureData);

        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(expectedHash),
                Convert.FromHexString(suppliedHash));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static VnPayRefundResult BuildRefundResult(
        Order order,
        PaymentStatus status,
        string outcome,
        string message)
    {
        return new VnPayRefundResult(
            order.Id,
            order.OrderCode,
            status.ToString().ToLowerInvariant(),
            outcome,
            message);
    }

    private string BuildPaymentUrl(Order order, Payment payment, string clientIpAddress, DateTime utcNow)
    {
        var localNow = new DateTimeOffset(utcNow, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(7));
        var expiresAt = new DateTimeOffset(
            DateTime.SpecifyKind(payment.CreatedAt, DateTimeKind.Utc),
            TimeSpan.Zero)
            .ToOffset(TimeSpan.FromHours(7))
            .Add(PaymentLifetime);
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["vnp_Amount"] = ToVnPayAmount(payment.Amount).ToString(CultureInfo.InvariantCulture),
            ["vnp_Command"] = "pay",
            ["vnp_CreateDate"] = localNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["vnp_CurrCode"] = "VND",
            ["vnp_ExpireDate"] = expiresAt.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
            ["vnp_IpAddr"] = NormalizeIpAddress(clientIpAddress),
            ["vnp_Locale"] = "vn",
            ["vnp_OrderInfo"] = $"Thanh toan don hang {order.OrderCode}",
            ["vnp_OrderType"] = "other",
            ["vnp_ReturnUrl"] = _settings.ReturnUrl,
            ["vnp_TmnCode"] = _settings.TmnCode,
            ["vnp_TxnRef"] = payment.PaymentCode,
            ["vnp_Version"] = "2.1.0"
        };

        var query = BuildCanonicalQuery(parameters);
        var signature = CreateSignature(query);
        var separator = _settings.PaymentUrl.Contains('?') ? "&" : "?";
        return $"{_settings.PaymentUrl}{separator}{query}&vnp_SecureHash={signature}";
    }

    private bool IsValidSignature(IReadOnlyDictionary<string, string> parameters)
    {
        var suppliedHash = GetValue(parameters, "vnp_SecureHash");
        if (string.IsNullOrWhiteSpace(suppliedHash))
        {
            return false;
        }

        var signedParameters = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in parameters)
        {
            if (key.StartsWith("vnp_", StringComparison.Ordinal) &&
                key is not ("vnp_SecureHash" or "vnp_SecureHashType"))
            {
                signedParameters[key] = value;
            }
        }

        var expectedHash = CreateSignature(BuildCanonicalQuery(signedParameters));
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(expectedHash),
                Convert.FromHexString(suppliedHash));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private string CreateSignature(string data)
    {
        var key = Encoding.UTF8.GetBytes(_settings.HashSecret);
        var payload = Encoding.UTF8.GetBytes(data);
        return Convert.ToHexString(HMACSHA512.HashData(key, payload)).ToLowerInvariant();
    }

    private static string BuildCanonicalQuery(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        return string.Join(
            "&",
            parameters
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => $"{WebUtility.UrlEncode(x.Key)}={WebUtility.UrlEncode(x.Value)}"));
    }

    private static long ToVnPayAmount(decimal amount)
    {
        if (amount <= 0 || amount != decimal.Truncate(amount))
        {
            throw new ValidationException("INVALID_VNPAY_AMOUNT", "Số tiền thanh toán VNPAY phải là số VND nguyên dương");
        }

        return checked(decimal.ToInt64(amount * 100m));
    }

    private static string NormalizeIpAddress(string clientIpAddress)
    {
        if (!IPAddress.TryParse(clientIpAddress, out var address))
        {
            return "127.0.0.1";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return IPAddress.IsLoopback(address) ? "127.0.0.1" : address.ToString();
    }

    private static bool IsValidVnPayDate(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) &&
               DateTime.TryParseExact(
                   value,
                   "yyyyMMddHHmmss",
                   CultureInfo.InvariantCulture,
                   DateTimeStyles.None,
                   out _);
    }

    private static string? GetValue(IReadOnlyDictionary<string, string> parameters, string key)
    {
        return parameters.TryGetValue(key, out var value) ? value : null;
    }
}
