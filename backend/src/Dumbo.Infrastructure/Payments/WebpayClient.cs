using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dumbo.Infrastructure.Payments;

/// <summary>Transport for the Transbank Webpay Plus integration environment.</summary>
public sealed class WebpayClient(HttpClient http)
{
    public const string IntegrationHost = "webpay3gint.transbank.cl";
    internal static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan EstimatedPaymentWindow = TimeSpan.FromMinutes(10);
    private const string Transactions = "rswebpaytransaction/api/webpay/v1.2/transactions";

    public Task<WebpayStart> StartAsync(string buyOrder, string sessionId, decimal amount, Uri returnUrl,
        CancellationToken cancellationToken) =>
        SendAsync<WebpayStart>(HttpMethod.Post, Transactions, new
        {
            buy_order = buyOrder,
            session_id = sessionId,
            amount,
            return_url = returnUrl.AbsoluteUri
        }, cancellationToken);

    public Task<WebpayResult> ConfirmAsync(string token, CancellationToken cancellationToken) =>
        SendAsync<WebpayResult>(HttpMethod.Put, TransactionPath(token), null, cancellationToken);

    public Task<WebpayResult> GetStatusAsync(string token, CancellationToken cancellationToken) =>
        SendAsync<WebpayResult>(HttpMethod.Get, TransactionPath(token), null, cancellationToken);

    private static string TransactionPath(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return $"{Transactions}/{Uri.EscapeDataString(token)}";
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? new ByteArrayContent([]) : JsonContent.Create(body)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Webpay no pudo responder a la operación.", null, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new InvalidDataException("Webpay devolvió una respuesta vacía.");
    }
}

public sealed record WebpayStart(string Token, string Url);

public sealed record WebpayResult(
    [property: JsonPropertyName("buy_order")] string? BuyOrder,
    [property: JsonPropertyName("session_id")] string? SessionId,
    decimal? Amount,
    string? Status,
    [property: JsonPropertyName("response_code")] int? ResponseCode,
    [property: JsonPropertyName("authorization_code")] string? AuthorizationCode = null,
    [property: JsonPropertyName("card_detail")] JsonElement? CardDetail = null,
    [property: JsonPropertyName("payment_type_code")] string? PaymentTypeCode = null)
{
    private const int TransactionRejected = -2;

    [JsonIgnore]
    public bool IsInitializedWithoutAuthorization =>
        Status == "INITIALIZED" && string.IsNullOrEmpty(AuthorizationCode) && string.IsNullOrEmpty(PaymentTypeCode) &&
        // A rejected card attempt can still include card_detail. Without a code that detail is ambiguous.
        (ResponseCode == TransactionRejected || (ResponseCode is null && CardDetail is null));

    public bool Matches(string buyOrder, string sessionId, decimal amount) =>
        BuyOrder == buyOrder && SessionId == sessionId && Amount == amount;

    public bool IsApprovedFor(string buyOrder, string sessionId, decimal amount) =>
        ResponseCode == 0 && Status == "AUTHORIZED" && Matches(buyOrder, sessionId, amount);
}
