using BadmintonStores.Api.Responses;
using BadmintonStores.Api.Responses.Payments;
using BadmintonStores.Application.Common.Security;
using BadmintonStores.Application.Common.Settings;
using BadmintonStores.Application.DTOs.Payments;
using BadmintonStores.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace BadmintonStores.Api.Controllers;

/// <summary>Handles VNPAY checkout and payment result callbacks.</summary>
[ApiController]
[Authorize]
[Route("api/payments/vnpay")]
public sealed class VnPayController : ControllerBase
{
    private readonly IVnPayService _vnPayService;
    private readonly VnPaySettings _settings;

    public VnPayController(IVnPayService vnPayService, IOptions<VnPaySettings> settings)
    {
        _vnPayService = vnPayService;
        _settings = settings.Value;
    }

    /// <summary>Creates or reuses the active VNPAY checkout URL for an unpaid order.</summary>
    [HttpPost("{orderId:int}/checkout")]
    [ProducesResponseType(typeof(ApiResponse<VnPayCheckoutResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateCheckoutUrl(int orderId, CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }

        var canManageAll = User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Staff);
        var paymentUrl = await _vnPayService.CreatePaymentUrlAsync(
            orderId,
            userId,
            canManageAll,
            GetClientIpAddress(),
            cancellationToken);

        var response = new VnPayCheckoutResponse(paymentUrl);
        return Ok(ApiResponse<VnPayCheckoutResponse>.Ok(response, "Đã tạo liên kết thanh toán VNPAY"));
    }

    /// <summary>Submits a full refund request for a cancelled VNPay-paid order.</summary>
    [HttpPost("{orderId:int}/refund")]
    [Authorize(Roles = RoleNames.AdminOrStaff)]
    [ProducesResponseType(typeof(ApiResponse<VnPayRefundResult>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<VnPayRefundResult>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RefundOrder(int orderId, CancellationToken cancellationToken)
    {
        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
        {
            return Unauthorized(ApiResponse<object>.Error("Không xác định được danh tính người dùng"));
        }

        var result = await _vnPayService.RefundOrderAsync(
            orderId,
            userId,
            GetClientIpAddress(),
            cancellationToken);

        return result.Outcome switch
        {
            "refunded" => Ok(ApiResponse<VnPayRefundResult>.Ok(result, result.Message)),
            "pending" => Accepted(ApiResponse<VnPayRefundResult>.Ok(result, result.Message)),
            "rejected" => Conflict(new ApiResponse<VnPayRefundResult>
            {
                Success = false,
                Message = result.Message,
                Data = result
            }),
            _ => throw new InvalidOperationException("Unknown VNPay refund outcome.")
        };
    }

    /// <summary>Verifies the browser return from VNPAY and redirects to the frontend result page.</summary>
    [HttpGet("return")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> Return(CancellationToken cancellationToken)
    {
        var result = await _vnPayService.ProcessCallbackAsync(ReadVnPayParameters(), cancellationToken);
        var query = new Dictionary<string, string?>
        {
            ["status"] = result.IsRefundPending
                ? "refund_pending"
                : result.IsPaid ? "success" : "failed"
        };

        if (result.OrderId.HasValue)
        {
            query["orderId"] = result.OrderId.Value.ToString();
        }

        if (!string.IsNullOrWhiteSpace(result.OrderCode))
        {
            query["orderCode"] = result.OrderCode;
        }

        return Redirect(QueryHelpers.AddQueryString(_settings.FrontendReturnUrl, query));
    }

    /// <summary>Receives and acknowledges server-to-server payment notifications from VNPAY.</summary>
    [HttpGet("ipn")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(VnPayIpnResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<VnPayIpnResponse>> Ipn(CancellationToken cancellationToken)
    {
        var result = await _vnPayService.ProcessCallbackAsync(ReadVnPayParameters(), cancellationToken);
        return Ok(new VnPayIpnResponse(result.RspCode, result.Message));
    }

    private Dictionary<string, string> ReadVnPayParameters()
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, values) in Request.Query)
        {
            if (key.StartsWith("vnp_", StringComparison.Ordinal) && values.Count == 1)
            {
                parameters[key] = values.ToString();
            }
        }

        return parameters;
    }

    private string GetClientIpAddress()
    {
        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
    }
}
