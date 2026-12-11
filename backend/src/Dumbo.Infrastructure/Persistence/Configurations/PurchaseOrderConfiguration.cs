using Dumbo.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dumbo.Infrastructure.Persistence.Configurations;

public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", table =>
        {
            table.HasCheckConstraint("ck_purchase_orders_total", "total > 0 AND total = trunc(total)");
            table.HasCheckConstraint("ck_purchase_orders_reservation", "reserved_until > created_at");
        });
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Total).HasPrecision(17, 0);
        builder.Property(order => order.WebpayToken).HasMaxLength(128);
        builder.Property(order => order.WebpayUrl).HasMaxLength(2048);
        builder.Property(order => order.AuthorizationCode).HasMaxLength(6);
        builder.Property(order => order.PaymentState).HasConversion<int>();
        builder.HasIndex(order => order.WebpayToken).IsUnique();
        builder.HasIndex(order => order.NextPaymentCheckAt).HasFilter("next_payment_check_at IS NOT NULL");
        builder.HasIndex(order => new { order.ClientId, order.ReservedUntil });
        builder.HasOne<User>().WithMany().HasForeignKey(order => order.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(order => order.Lines).WithOne(line => line.Order).HasForeignKey(line => line.OrderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", table =>
        {
            table.HasCheckConstraint("ck_purchase_order_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_purchase_order_lines_unit_price", "unit_price >= 0");
        });
        builder.HasKey(line => new { line.OrderId, line.ProductId });
        builder.Property(line => line.Sku).HasMaxLength(80);
        builder.Property(line => line.Name).HasMaxLength(200);
        builder.Property(line => line.UnitPrice).HasPrecision(12, 2);
        builder.HasOne<Product>().WithMany().HasForeignKey(line => line.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
