using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Portfolio.API.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCvDownloadLabels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Downloads counted before labels existed cannot be told apart, so they become "unsure", not blank.
            migrationBuilder.AddColumn<string>(
                name: "Label",
                table: "CvDownloads",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "unsure");

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "CvDownloads",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserAgent",
                table: "CvDownloads",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Label",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "CvDownloads");

            migrationBuilder.DropColumn(
                name: "UserAgent",
                table: "CvDownloads");
        }
    }
}
