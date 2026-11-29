using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SupplierProposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TrackingCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CompanyOrBrandName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContactName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    PhoneNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SecondaryPhone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Email = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: true),
                    City = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    WebsiteOrInstagram = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ProductCategory = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ProductTitle = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    ProductPresentation = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    PriceRangeOrUnitPrice = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    MinimumOrderQuantity = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DeliveryTerms = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SampleAvailable = table.Column<bool>(type: "boolean", nullable: false),
                    CatalogOrSampleLink = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Rating = table.Column<int>(type: "integer", nullable: true),
                    AdminNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ConvertedSupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConvertedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierProposals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierProposals_PhoneNumber",
                table: "SupplierProposals",
                column: "PhoneNumber");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierProposals_Status_CreatedAt",
                table: "SupplierProposals",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierProposals_TrackingCode",
                table: "SupplierProposals",
                column: "TrackingCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupplierProposals");
        }
    }
}
