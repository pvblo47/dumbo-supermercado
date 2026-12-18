using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dumbo.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PrepararInicioWebpay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "webpay_started_at",
                table: "purchase_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "webpay_token",
                table: "purchase_orders",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "webpay_url",
                table: "purchase_orders",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_webpay_token",
                table: "purchase_orders",
                column: "webpay_token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_purchase_orders_webpay_token",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "webpay_started_at",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "webpay_token",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "webpay_url",
                table: "purchase_orders");
        }
    }
}
