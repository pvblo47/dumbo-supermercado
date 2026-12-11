using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dumbo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompletarFlujoWebpay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_email_outbox_kind",
                table: "email_outbox");

            migrationBuilder.AddColumn<string>(
                name: "authorization_code",
                table: "purchase_orders",
                type: "character varying(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "confirmation_attempted",
                table: "purchase_orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "confirmation_requested",
                table: "purchase_orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "next_payment_check_at",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "paid_at",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "payment_check_lease_until",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "payment_state",
                table: "purchase_orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "payment_uncertain_since",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "reservation_released_at",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "purchase_order_id",
                table: "email_outbox",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE purchase_orders
                SET next_payment_check_at = CASE WHEN webpay_token IS NULL
                        THEN webpay_started_at + INTERVAL '1 minute' ELSE reserved_until END,
                    payment_uncertain_since = CASE WHEN webpay_token IS NULL THEN webpay_started_at END,
                    payment_state = CASE WHEN webpay_token IS NULL THEN 1 ELSE 0 END
                WHERE webpay_started_at IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_next_payment_check_at",
                table: "purchase_orders",
                column: "next_payment_check_at",
                filter: "next_payment_check_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_email_outbox_purchase_order_id",
                table: "email_outbox",
                column: "purchase_order_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_outbox_kind",
                table: "email_outbox",
                sql: "kind IN (1, 2, 3)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_outbox_receipt_order",
                table: "email_outbox",
                sql: "(kind = 3) = (purchase_order_id IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_email_outbox_purchase_orders_purchase_order_id",
                table: "email_outbox",
                column: "purchase_order_id",
                principalTable: "purchase_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_email_outbox_purchase_orders_purchase_order_id",
                table: "email_outbox");

            migrationBuilder.DropIndex(
                name: "IX_purchase_orders_next_payment_check_at",
                table: "purchase_orders");

            migrationBuilder.DropIndex(
                name: "IX_email_outbox_purchase_order_id",
                table: "email_outbox");

            migrationBuilder.DropCheckConstraint(
                name: "ck_email_outbox_kind",
                table: "email_outbox");

            migrationBuilder.DropCheckConstraint(
                name: "ck_email_outbox_receipt_order",
                table: "email_outbox");

            migrationBuilder.DropColumn(
                name: "authorization_code",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "confirmation_attempted",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "confirmation_requested",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "next_payment_check_at",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "paid_at",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "payment_check_lease_until",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "payment_state",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "payment_uncertain_since",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "reservation_released_at",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "purchase_order_id",
                table: "email_outbox");

            migrationBuilder.AddCheckConstraint(
                name: "ck_email_outbox_kind",
                table: "email_outbox",
                sql: "kind IN (1, 2)");
        }
    }
}
