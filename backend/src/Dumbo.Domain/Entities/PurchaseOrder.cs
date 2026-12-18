using Dumbo.Domain.Enums;

namespace Dumbo.Domain.Entities;

public sealed class PurchaseOrder
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ClientId { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime ReservedUntil { get; init; }
    public decimal Total { get; init; }
    public DateTime? WebpayStartedAt { get; set; }
    public string? WebpayToken { get; set; }
    public string? WebpayUrl { get; set; }
    public PurchasePaymentState PaymentState { get; set; }
    public DateTime? ReservationReleasedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public string? AuthorizationCode { get; set; }
    public bool ConfirmationRequested { get; set; }
    public bool ConfirmationAttempted { get; set; }
    public DateTime? PaymentUncertainSince { get; set; }
    public DateTime? NextPaymentCheckAt { get; set; }
    public DateTime? PaymentCheckLeaseUntil { get; set; }
    public List<PurchaseOrderLine> Lines { get; init; } = [];
}

public sealed class PurchaseOrderLine
{
    public Guid OrderId { get; init; }
    public PurchaseOrder Order { get; init; } = null!;
    public int ProductId { get; init; }
    public required string Sku { get; init; }
    public required string Name { get; init; }
    public decimal UnitPrice { get; init; }
    public int Quantity { get; init; }
}
