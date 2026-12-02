using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wizz.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPrinterSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CutLengthMm",
                table: "Stores",
                type: "INTEGER",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<int>(
                name: "PaperWidthMm",
                table: "Stores",
                type: "INTEGER",
                nullable: false,
                defaultValue: 80);

            migrationBuilder.AddColumn<string>(
                name: "PrintProtocol",
                table: "Stores",
                type: "TEXT",
                maxLength: 10,
                nullable: false,
                defaultValue: "Utf8");

            migrationBuilder.AddColumn<string>(
                name: "PrinterName",
                table: "Stores",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CutLengthMm",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "PaperWidthMm",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "PrintProtocol",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "PrinterName",
                table: "Stores");
        }
    }
}
