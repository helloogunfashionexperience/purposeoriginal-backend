using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PurposeOriginal.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Refunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "refunded_at",
                table: "ticket_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "refunded_by_user_id",
                table: "ticket_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ticket_orders_refunded_by_user_id",
                table: "ticket_orders",
                column: "refunded_by_user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_ticket_orders_asp_net_users_refunded_by_user_id",
                table: "ticket_orders",
                column: "refunded_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ticket_orders_asp_net_users_refunded_by_user_id",
                table: "ticket_orders");

            migrationBuilder.DropIndex(
                name: "ix_ticket_orders_refunded_by_user_id",
                table: "ticket_orders");

            migrationBuilder.DropColumn(
                name: "refunded_at",
                table: "ticket_orders");

            migrationBuilder.DropColumn(
                name: "refunded_by_user_id",
                table: "ticket_orders");
        }
    }
}
