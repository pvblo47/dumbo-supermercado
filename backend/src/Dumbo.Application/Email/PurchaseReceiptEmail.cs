using System.Globalization;
using System.Net;
using Dumbo.Domain.Entities;

namespace Dumbo.Application.Email;

internal static class PurchaseReceiptEmail
{
    public static EmailMessage Build(PurchaseOrder order, string to)
    {
        const string subject = "Comprobante de compra de Dumbo Supermercados";
        var culture = CultureInfo.GetCultureInfo("es-CL");
        var lines = order.Lines.OrderBy(line => line.ProductId)
            .Select(line => $"{line.Quantity} × {line.Name} · ${(line.UnitPrice * line.Quantity).ToString("#,##0.##", culture)}");
        var total = order.Total.ToString("N0", culture);
        var date = order.PaidAt is { } paidAt ? $"\nFecha de pago {paidAt:yyyy-MM-dd HH:mm} UTC" : "";
        var authorization = order.AuthorizationCode is { } code ? $"\nAutorización Webpay {code}" : "";
        var text = $"{subject}\n\nPedido {order.Id:D}{date}{authorization}\n\n{string.Join("\n", lines)}\n\nTotal pagado: ${total} CLP";
        return new EmailMessage(to, subject, $"<pre>{WebUtility.HtmlEncode(text)}</pre>", text);
    }
}
