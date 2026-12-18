using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Products;

/// <summary>
/// Retrieves products whose stock is at or below their configured minimum (RF-004).
/// </summary>
public sealed class GetStockAlertsUseCase(IProductAdminStore store)
{
    public Task<IReadOnlyList<ProductDetail>> ExecuteAsync(
        CancellationToken cancellationToken)
    {
        return store.GetStockAlertsAsync(cancellationToken);
    }
}