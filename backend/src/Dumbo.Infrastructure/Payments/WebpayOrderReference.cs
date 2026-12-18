using Microsoft.AspNetCore.WebUtilities;

namespace Dumbo.Infrastructure.Payments;

internal static class WebpayOrderReference
{
    public static string BuyOrder(Guid orderId) => WebEncoders.Base64UrlEncode(orderId.ToByteArray());
    public static string Session(Guid orderId) => orderId.ToString("N");
}
