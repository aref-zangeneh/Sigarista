using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHrSelfServiceKpi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HrKpiDefinitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Unit = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TargetValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    IsVisibleToEmployee = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrKpiDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HrSelfServiceSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShowPosition = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowPhoneNumber = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ShowNationalId = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ShowHireDate = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowNotes = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ShowPayPlan = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowWorkLogs = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowAttendance = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowShiftPlans = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowPayroll = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowTasks = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowKpi = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowFines = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    ShowRewards = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrSelfServiceSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HrKpiEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodYear = table.Column<int>(type: "integer", nullable: false),
                    PeriodMonth = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    LastModifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastModifiedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HrKpiEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HrKpiEntries_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HrKpiEntries_HrKpiDefinitions_DefinitionId",
                        column: x => x.DefinitionId,
                        principalTable: "HrKpiDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HrKpiDefinitions_IsActive",
                table: "HrKpiDefinitions",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_HrKpiDefinitions_Kind",
                table: "HrKpiDefinitions",
                column: "Kind");

            migrationBuilder.CreateIndex(
                name: "IX_HrKpiEntries_DefinitionId",
                table: "HrKpiEntries",
                column: "DefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_HrKpiEntries_EmployeeId_PeriodYear_PeriodMonth",
                table: "HrKpiEntries",
                columns: new[] { "EmployeeId", "PeriodYear", "PeriodMonth" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HrKpiEntries");

            migrationBuilder.DropTable(
                name: "HrSelfServiceSettings");

            migrationBuilder.DropTable(
                name: "HrKpiDefinitions");
        }
    }
}
