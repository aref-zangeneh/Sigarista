using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNeshanLocationAddressesAndDeliveryZones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "CafeLatitude",
                table: "SiteSettings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "CafeLongitude",
                table: "SiteSettings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DefaultDeliveryRadiusKm",
                table: "SiteSettings",
                type: "numeric(8,2)",
                nullable: false,
                defaultValue: 4.0m);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryDistanceCalculationMode",
                table: "SiteSettings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "NeshanWithFallback");

            migrationBuilder.AddColumn<string>(
                name: "DeliveryRestrictionModel",
                table: "SiteSettings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Hybrid");

            migrationBuilder.AddColumn<string>(
                name: "DeliveryVehicleType",
                table: "SiteSettings",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "motorcycle");

            migrationBuilder.AddColumn<string>(
                name: "NeshanServiceApiKey",
                table: "SiteSettings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "NeshanWebMapKey",
                table: "SiteSettings",
                type: "character varying(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "ShowMapRoutingInFooter",
                table: "SiteSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BillingAddressId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingAddressSnapshotJson",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BillingSameAsShipping",
                table: "Orders",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DeliveryDistanceKm",
                table: "Orders",
                type: "numeric(8,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeliveryDurationMinutes",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryZoneLabel",
                table: "Orders",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ShippingAddressId",
                table: "Orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShippingAddressSnapshotJson",
                table: "Orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FulfillmentType",
                table: "DeliveryMethods",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "Courier");

            migrationBuilder.AddColumn<bool>(
                name: "IsAvailableOnline",
                table: "DeliveryMethods",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresAddress",
                table: "DeliveryMethods",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresCustomerLogin",
                table: "DeliveryMethods",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "RulesJson",
                table: "DeliveryMethods",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerAddresses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    AddressKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RecipientName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecipientPhone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Province = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false, defaultValue: "تهران"),
                    City = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false, defaultValue: "تهران"),
                    TehranZone = table.Column<int>(type: "integer", nullable: true),
                    Neighborhood = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    FormattedAddress = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    Plaque = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Unit = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PostalCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Notes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    InTrafficZone = table.Column<bool>(type: "boolean", nullable: true),
                    InOddEvenZone = table.Column<bool>(type: "boolean", nullable: true),
                    IsDefaultShipping = table.Column<bool>(type: "boolean", nullable: false),
                    IsDefaultBilling = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerAddresses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerAddresses_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAddresses_CustomerId_IsActive",
                table: "CustomerAddresses",
                columns: new[] { "CustomerId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAddresses_CustomerId_IsDefaultBilling",
                table: "CustomerAddresses",
                columns: new[] { "CustomerId", "IsDefaultBilling" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerAddresses_CustomerId_IsDefaultShipping",
                table: "CustomerAddresses",
                columns: new[] { "CustomerId", "IsDefaultShipping" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerAddresses");

            migrationBuilder.DropColumn(
                name: "CafeLatitude",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "CafeLongitude",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "DefaultDeliveryRadiusKm",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "DeliveryDistanceCalculationMode",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "DeliveryRestrictionModel",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "DeliveryVehicleType",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "NeshanServiceApiKey",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "NeshanWebMapKey",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "ShowMapRoutingInFooter",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "BillingAddressId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "BillingAddressSnapshotJson",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "BillingSameAsShipping",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryDistanceKm",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryDurationMinutes",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DeliveryZoneLabel",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ShippingAddressId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ShippingAddressSnapshotJson",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "FulfillmentType",
                table: "DeliveryMethods");

            migrationBuilder.DropColumn(
                name: "IsAvailableOnline",
                table: "DeliveryMethods");

            migrationBuilder.DropColumn(
                name: "RequiresAddress",
                table: "DeliveryMethods");

            migrationBuilder.DropColumn(
                name: "RequiresCustomerLogin",
                table: "DeliveryMethods");

            migrationBuilder.DropColumn(
                name: "RulesJson",
                table: "DeliveryMethods");
        }
    }
}
