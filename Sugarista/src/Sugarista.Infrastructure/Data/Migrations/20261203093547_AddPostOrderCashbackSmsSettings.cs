using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPostOrderCashbackSmsSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WalletCashbackSmsDelayHours",
                table: "SiteSettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "WalletCashbackSmsEnabled",
                table: "SiteSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "WalletCashbackSmsMinOrderAmount",
                table: "SiteSettings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "WalletCashbackSmsTemplate",
                table: "SiteSettings",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CashbackSmsSentAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WalletCashbackSmsDelayHours",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "WalletCashbackSmsEnabled",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "WalletCashbackSmsMinOrderAmount",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "WalletCashbackSmsTemplate",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "CashbackSmsSentAt",
                table: "Orders");
        }
    }
}
