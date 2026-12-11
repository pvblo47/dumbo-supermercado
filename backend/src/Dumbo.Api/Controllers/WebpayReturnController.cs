using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace Dumbo.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webpay/return")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebpayReturnController(WebpayOrderResults orders) : ControllerBase
{
    [AcceptVerbs("GET", "POST")]
    [RequestSizeLimit(8192)]
    [RequestFormLimits(ValueCountLimit = 10, ValueLengthLimit = 512)]
    public async Task<IActionResult> Return(CancellationToken cancellationToken)
    {
        var form = HttpMethods.IsPost(Request.Method) && Request.HasFormContentType
            ? await Request.ReadFormAsync(cancellationToken) : null;
        bool HasField(string name) => Request.Query.ContainsKey(name) || form?.ContainsKey(name) == true;
        string? Read(string name)
        {
            var query = Request.Query[name];
            var fields = form?[name] ?? StringValues.Empty;
            if (query.Count + fields.Count != 1)
                return null;
            var value = (query.Count == 1 ? query : fields)[0];
            return value is { Length: > 0 and <= 128 } ? value : null;
        }

        var orderId = Guid.TryParseExact(Read("orderId"), "D", out var parsed) ? parsed : (Guid?)null;
        var token = Read("token_ws");
        var abortToken = Read("TBK_TOKEN");
        var kind = token is not null && !HasField("TBK_TOKEN") ? WebpayReturnKind.Payment :
            abortToken is not null && !HasField("token_ws") ? WebpayReturnKind.Abort : WebpayReturnKind.StatusOnly;
        var order = await orders.HandleReturnAsync(orderId, token ?? abortToken,
            Read("TBK_ORDEN_COMPRA"), Read("TBK_ID_SESION"), kind, cancellationToken);

        Response.Headers["Referrer-Policy"] = "no-referrer";
        // This marker gives Angular context about the return. The payment result still comes from the order API.
        var exit = kind == WebpayReturnKind.Payment ? "" : "?salida=webpay";
        Response.Headers.Location = order is { } id ? $"/compra/confirmacion/{id:D}{exit}" : "/compra/revision";
        return StatusCode(StatusCodes.Status303SeeOther);
    }
}
