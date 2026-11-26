using BadmintonStores.Api.Responses;
using BadmintonStores.Api.Responses.Payments;
using BadmintonStores.Application.Common.Settings;
using BadmintonStores.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace BadmintonStores.Api.Controllers;

/// <summary>Handles VNPAY checkout and payment result callbacks.</summary>
[ApiController]
[AllowAnonymous]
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
        var paymentUrl = await _vnPayService.CreatePaymentUrlAsync(
            orderId,
            GetClientIpAddress(),
            cancellationToken);

        var response = new VnPayCheckoutResponse(paymentUrl);
        return Ok(ApiResponse<VnPayCheckoutResponse>.Ok(response, "Đã tạo liên kết thanh toán VNPAY"));
    }

    /// <summary>Verifies the browser return from VNPAY and redirects to the frontend result page.</summary>
    [HttpGet("return")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> Return(CancellationToken cancellationToken)
    {
        var result = await _vnPayService.ProcessCallbackAsync(ReadVnPayParameters(), cancellationToken);
        var query = new Dictionary<string, string?>
        {
            ["status"] = result.IsPaid ? "success" : "failed"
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
