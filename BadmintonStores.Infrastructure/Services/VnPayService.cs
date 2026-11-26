using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using BadmintonStores.Application.Common.Exceptions;
using BadmintonStores.Application.Common.Settings;
using BadmintonStores.Application.DTOs.Payments;
using BadmintonStores.Application.Interfaces;
using BadmintonStores.Domain.Entities;
using BadmintonStores.Domain.Enums;
using BadmintonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BadmintonStores.Infrastructure.Services;

public sealed class VnPayService : IVnPayService
{
    private static readonly TimeSpan PaymentLifetime = TimeSpan.FromMinutes(15);

    private readonly AppDbContext _dbContext;
    private readonly VnPaySettings _settings;

    public VnPayService(AppDbContext dbContext, IOptions<VnPaySettings> settings)
    {
        _dbContext = dbContext;
        _settings = settings.Value;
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
            !Uri.TryCreate(_settings.ReturnUrl, UriKind.Absolute, out _) ||
            !Uri.TryCreate(_settings.FrontendReturnUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("VNPAY configuration contains an invalid merchant code or URL.");
        }
    }

    public async Task<string> CreatePaymentUrlAsync(int orderId, string clientIpAddress, CancellationToken cancellationToken = default)
    {
        ValidateConfiguration();

        var order = await _dbContext.Orders
            .Include(x => x.Payments)
            .FirstOrDefaultAsync(x => x.Id == orderId, cancellationToken);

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

        if (order.Status == OrderStatus.Cancelled)
        {
            return new VnPayCallbackResult("02", "Order is cancelled", false, order.Id, order.OrderCode);
        }

        if (payment.PaymentStatus != PaymentStatus.Unpaid)
        {
            return new VnPayCallbackResult("02", "Payment already processed", false, order.Id, order.OrderCode);
        }

        var now = DateTime.UtcNow;
        payment.TransactionId = transactionId;
        payment.UpdatedAt = now;

        var isSuccessful = responseCode == "00" && transactionStatus == "00";
        if (isSuccessful)
        {
            payment.PaymentStatus = PaymentStatus.Paid;
            payment.PaidAt = now;
            order.PaymentStatus = PaymentStatus.Paid;
            order.UpdatedAt = now;
        }
        else
        {
            payment.PaymentStatus = PaymentStatus.Failed;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new VnPayCallbackResult(
            "00",
            isSuccessful ? "Confirm Success" : "Payment failed",
            isSuccessful,
            order.Id,
            order.OrderCode);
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

    private static string? GetValue(IReadOnlyDictionary<string, string> parameters, string key)
    {
        return parameters.TryGetValue(key, out var value) ? value : null;
    }
}
