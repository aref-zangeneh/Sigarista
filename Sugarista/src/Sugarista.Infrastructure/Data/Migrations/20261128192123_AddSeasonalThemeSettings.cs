using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sugarista.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSeasonalThemeSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SeasonalThemeBannerText",
                table: "SiteSettings",
                type: "character varying(240)",
                maxLength: 240,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "SeasonalThemeEnabled",
                table: "SiteSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SeasonalThemeEndsAt",
                table: "SiteSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeasonalThemeKey",
                table: "SiteSettings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "default");

            migrationBuilder.AddColumn<bool>(
                name: "SeasonalThemeParticlesEnabled",
                table: "SiteSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SeasonalThemeStartsAt",
                table: "SiteSettings",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SeasonalThemeBannerText",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "SeasonalThemeEnabled",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "SeasonalThemeEndsAt",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "SeasonalThemeKey",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "SeasonalThemeParticlesEnabled",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "SeasonalThemeStartsAt",
                table: "SiteSettings");
        }
    }
}
