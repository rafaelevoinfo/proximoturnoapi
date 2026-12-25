using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProximoTurnoApi.Migrations
{
    /// <inheritdoc />
    public partial class RepassePago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DATA_REPASSE",
                table: "PEDIDO_ITEM",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VALOR_REPASSADO",
                table: "PEDIDO_ITEM",
                type: "decimal(10,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DATA_REPASSE",
                table: "PEDIDO_ITEM");

            migrationBuilder.DropColumn(
                name: "VALOR_REPASSADO",
                table: "PEDIDO_ITEM");
        }
    }
}
