using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPackagingVariantAndOptionScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MenuItemPackagings_MenuItemId_IngredientId",
                table: "MenuItemPackagings");

            migrationBuilder.AddColumn<Guid>(
                name: "MenuItemOptionId",
                table: "MenuItemPackagings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VariantSizeKey",
                table: "MenuItemPackagings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemPackagings_MenuItemId_IngredientId",
                table: "MenuItemPackagings",
                columns: new[] { "MenuItemId", "IngredientId" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemPackagings_MenuItemOptionId",
                table: "MenuItemPackagings",
                column: "MenuItemOptionId");

            migrationBuilder.AddForeignKey(
                name: "FK_MenuItemPackagings_MenuItemOptions_MenuItemOptionId",
                table: "MenuItemPackagings",
                column: "MenuItemOptionId",
                principalTable: "MenuItemOptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MenuItemPackagings_MenuItemOptions_MenuItemOptionId",
                table: "MenuItemPackagings");

            migrationBuilder.DropIndex(
                name: "IX_MenuItemPackagings_MenuItemId_IngredientId",
                table: "MenuItemPackagings");

            migrationBuilder.DropIndex(
                name: "IX_MenuItemPackagings_MenuItemOptionId",
                table: "MenuItemPackagings");

            migrationBuilder.DropColumn(
                name: "MenuItemOptionId",
                table: "MenuItemPackagings");

            migrationBuilder.DropColumn(
                name: "VariantSizeKey",
                table: "MenuItemPackagings");

            migrationBuilder.CreateIndex(
                name: "IX_MenuItemPackagings_MenuItemId_IngredientId",
                table: "MenuItemPackagings",
                columns: new[] { "MenuItemId", "IngredientId" },
                unique: true);
        }
    }
}
