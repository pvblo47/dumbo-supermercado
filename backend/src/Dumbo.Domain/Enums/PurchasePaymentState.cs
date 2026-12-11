namespace Dumbo.Domain.Enums;

public enum PurchasePaymentState
{
    AwaitingPayment = 0,
    PendingVerification = 1,
    Paid = 2,
    NotCompleted = 3,
    ReviewRequired = 4,
    StockIncident = 5,
    Refunded = 6,
    CancellationRequested = 7,
    Cancelled = 8,
    CancellationReviewRequired = 9,
    WebpayAbortReported = 10,
    WebpayAbortReviewRequired = 11
}
