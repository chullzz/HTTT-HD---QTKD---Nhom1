using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Qtkd.Api.Signing;

public sealed record EsignWebhookResponse(
    string EventId,
    Guid SessionId,
    string SessionStatus,
    bool Duplicate,
    bool Verified,
    DateTimeOffset ReceivedAtUtc);

[ApiController]
[AllowAnonymous]
[Route("api/v1/esign/webhook")]
public sealed class EsignWebhookController(IEsignProvider provider, EsignService signing) : ControllerBase
{
    [HttpPost("callback")]
    public async Task<IActionResult> ReceiveCallback(CancellationToken cancellationToken)
    {
        if (!provider.Enabled)
        {
            return NotFound();
        }

        try
        {
            var callback = await EsignWebhookRequest.ReadAsync(Request, provider, cancellationToken);
            var result = await signing.ApplyCallbackAsync(callback, cancellationToken);
            return Ok(new EsignWebhookResponse(callback.EventId, callback.SessionId, result.Status,
                result.Duplicate, Verified: true, result.ReceivedAtUtc));
        }
        catch (EsignException error)
        {
            return EsignWebhookRequest.ToResponse(error);
        }
    }
}

internal static class EsignWebhookRequest
{
    private const int MaxCallbackBytes = 16 * 1024;

    public static async Task<EsignCallback> ReadAsync(
        HttpRequest request, IEsignProvider provider, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxCallbackBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken);
        if (length > MaxCallbackBytes)
        {
            throw new EsignException(EsignError.PayloadTooLarge, "esign.webhook.payload_too_large",
                "Dữ liệu webhook ký điện tử vượt quá kích thước cho phép.");
        }

        return provider.ReadCallback(buffer[..length], request.Headers);
    }

    public static IActionResult ToResponse(EsignException error)
    {
        if (error.Error == EsignError.PayloadTooLarge)
        {
            return new StatusCodeResult(StatusCodes.Status413PayloadTooLarge);
        }

        var status = error.Error switch
        {
            EsignError.NotFound => StatusCodes.Status404NotFound,
            EsignError.Unauthorized => StatusCodes.Status401Unauthorized,
            EsignError.Forbidden => StatusCodes.Status403Forbidden,
            EsignError.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        };

        return new ObjectResult(new { code = error.Code, message = error.Message }) { StatusCode = status };
    }
}
