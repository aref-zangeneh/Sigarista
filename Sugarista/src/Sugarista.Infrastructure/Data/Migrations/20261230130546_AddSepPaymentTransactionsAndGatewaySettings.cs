using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSepPaymentTransactionsAndGatewaySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SettingsJson",
                table: "PaymentGatewayConfigs",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GatewayConfigId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProviderType = table.Column<int>(type: "integer", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderPaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    TrackingCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ResNum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Token = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TargetPaymentUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RedirectMethod = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    GetMethodCallback = table.Column<bool>(type: "boolean", nullable: false),
                    AmountToman = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    AmountRials = table.Column<long>(type: "bigint", nullable: false),
                    WageRials = table.Column<long>(type: "bigint", nullable: false),
                    TxnRandomSessionKey = table.Column<long>(type: "bigint", nullable: true),
                    CellNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TerminalNumber = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RefNum = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Rrn = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TraceNo = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    State = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    StateCode = table.Column<int>(type: "integer", nullable: true),
                    MaskedPan = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    HashedPan = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    VerifiedAmountRials = table.Column<long>(type: "bigint", nullable: true),
                    AffectiveAmountRials = table.Column<long>(type: "bigint", nullable: true),
                    VerifyResultCode = table.Column<int>(type: "integer", nullable: true),
                    VerifyResultDescription = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    ErrorMessage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TokenExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReversedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReverseResultCode = table.Column<int>(type: "integer", nullable: true),
                    ReverseResultDescription = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    MetaJson = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_OrderId_CreatedAt",
                table: "PaymentTransactions",
                columns: new[] { "OrderId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_RefNum",
                table: "PaymentTransactions",
                column: "RefNum",
                unique: true,
                filter: "\"RefNum\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_ResNum",
                table: "PaymentTransactions",
                column: "ResNum",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_Status_CreatedAt",
                table: "PaymentTransactions",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "SettingsJson",
                table: "PaymentGatewayConfigs");
        }
    }
}
