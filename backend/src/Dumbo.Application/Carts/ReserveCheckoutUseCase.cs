namespace Dumbo.Application.Carts;

public enum ReserveCheckoutOutcome
{
    Reserved, SessionChanged, EmptyCart, TotalChanged, InsufficientStock, InvalidAmount, ReservationActive
}

public sealed record CheckoutReservation(Guid OrderId, decimal Total, DateTime ReservedUntil)
{
    public string Currency => "CLP";
}

public sealed record ReserveCheckoutResult(ReserveCheckoutOutcome Outcome, CheckoutReservation? Reservation = null);

public interface ICheckoutReservationStore
{
    Task<ReserveCheckoutResult> ReserveAsync(Guid clientId, Guid sessionVersion, decimal confirmedTotal,
        CancellationToken cancellationToken);
}

public sealed class ReserveCheckoutUseCase(ICheckoutReservationStore store)
{
    public Task<ReserveCheckoutResult> ExecuteAsync(Guid clientId, Guid sessionVersion, decimal confirmedTotal,
        CancellationToken cancellationToken)
    {
        // Webpay accepts whole amounts in CLP, with up to 17 digits.
        if (confirmedTotal <= 0 || confirmedTotal > 99_999_999_999_999_999m ||
            confirmedTotal != decimal.Truncate(confirmedTotal))
            return Task.FromResult(new ReserveCheckoutResult(ReserveCheckoutOutcome.InvalidAmount));

        return store.ReserveAsync(clientId, sessionVersion, confirmedTotal, cancellationToken);
    }
}
