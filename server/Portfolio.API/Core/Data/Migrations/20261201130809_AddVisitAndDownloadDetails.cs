using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Portfolio.API.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVisitAndDownloadDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BrowserVersion",
                table: "VisitorAnalytics",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DeviceModel",
                table: "VisitorAnalytics",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "IpAddress",
                table: "VisitorAnalytics",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Label",
                table: "VisitorAnalytics",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                // Visits saved before labels existed came from the page itself, so they count as people.
                defaultValue: "likely-human");

            migrationBuilder.AddColumn<string>(
                name: "Os",
                table: "VisitorAnalytics",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "VisitorAnalytics",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                table: "VisitorAnalytics",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "AlertSent",
                table: "CvDownloads",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Browser",
                table: "CvDownloads",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BrowserVersion",
                table: "CvDownloads",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "CvDownloads",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DeviceModel",
                table: "CvDownloads",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DeviceType",
                table: "CvDownloads",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Os",
                table: "CvDownloads",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "CvDownloads",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BrowserVersion",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "DeviceModel",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "IpAddress",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "Label",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "Os",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "Region",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                table: "VisitorAnalytics");

            migrationBuilder.DropColumn(
                name: "AlertSent",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "Browser",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "BrowserVersion",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "City",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "DeviceModel",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "DeviceType",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "Os",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "Region",
                table: "CvDownloads");
        }
    }
}
