using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wizz.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleCashTenderAndSettlementTolerance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SmallCashSettlementTolerance",
                table: "Stores",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 10m);

            migrationBuilder.AddColumn<decimal>(
                name: "CashChangeAmount",
                table: "Sales",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CashSettlementDifference",
                table: "Sales",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CashTenderedAmount",
                table: "Sales",
                type: "decimal(18,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SmallCashSettlementTolerance",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "CashChangeAmount",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "CashSettlementDifference",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "CashTenderedAmount",
                table: "Sales");
        }
    }
}
