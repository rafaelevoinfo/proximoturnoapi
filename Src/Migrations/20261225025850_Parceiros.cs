using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace ProximoTurnoApi.Migrations
{
    /// <inheritdoc />
    public partial class Parceiros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ID_PARCEIRO",
                table: "PEDIDO_ITEM",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PERCENTUAL_PARCEIRO",
                table: "PEDIDO_ITEM",
                type: "decimal(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ID_PARCEIRO",
                table: "JOGO_COPIA",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PERCENTUAL_PARCEIRO",
                table: "JOGO_COPIA",
                type: "decimal(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ID_PARCEIRO",
                table: "CLIENTE",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PARCEIRO",
                columns: table => new
                {
                    ID = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    NOME = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    TELEFONE = table.Column<string>(type: "varchar(15)", maxLength: 15, nullable: true),
                    EMAIL = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    CHAVE_PIX = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    PERCENTUAL_PADRAO = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                    ATIVO = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PARCEIRO", x => x.ID);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_PEDIDO_ITEM_ID_PARCEIRO",
                table: "PEDIDO_ITEM",
                column: "ID_PARCEIRO");

            migrationBuilder.CreateIndex(
                name: "IX_JOGO_COPIA_ID_PARCEIRO",
                table: "JOGO_COPIA",
                column: "ID_PARCEIRO");

            migrationBuilder.CreateIndex(
                name: "IX_CLIENTE_ID_PARCEIRO",
                table: "CLIENTE",
                column: "ID_PARCEIRO");

            migrationBuilder.AddForeignKey(
                name: "FK_CLIENTE_PARCEIRO_ID_PARCEIRO",
                table: "CLIENTE",
                column: "ID_PARCEIRO",
                principalTable: "PARCEIRO",
                principalColumn: "ID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_JOGO_COPIA_PARCEIRO_ID_PARCEIRO",
                table: "JOGO_COPIA",
                column: "ID_PARCEIRO",
                principalTable: "PARCEIRO",
                principalColumn: "ID",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PEDIDO_ITEM_PARCEIRO_ID_PARCEIRO",
                table: "PEDIDO_ITEM",
                column: "ID_PARCEIRO",
                principalTable: "PARCEIRO",
                principalColumn: "ID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CLIENTE_PARCEIRO_ID_PARCEIRO",
                table: "CLIENTE");

            migrationBuilder.DropForeignKey(
                name: "FK_JOGO_COPIA_PARCEIRO_ID_PARCEIRO",
                table: "JOGO_COPIA");

            migrationBuilder.DropForeignKey(
                name: "FK_PEDIDO_ITEM_PARCEIRO_ID_PARCEIRO",
                table: "PEDIDO_ITEM");

            migrationBuilder.DropTable(
                name: "PARCEIRO");

            migrationBuilder.DropIndex(
                name: "IX_PEDIDO_ITEM_ID_PARCEIRO",
                table: "PEDIDO_ITEM");

            migrationBuilder.DropIndex(
                name: "IX_JOGO_COPIA_ID_PARCEIRO",
                table: "JOGO_COPIA");

            migrationBuilder.DropIndex(
                name: "IX_CLIENTE_ID_PARCEIRO",
                table: "CLIENTE");

            migrationBuilder.DropColumn(
                name: "ID_PARCEIRO",
                table: "PEDIDO_ITEM");

            migrationBuilder.DropColumn(
                name: "PERCENTUAL_PARCEIRO",
                table: "PEDIDO_ITEM");

            migrationBuilder.DropColumn(
                name: "ID_PARCEIRO",
                table: "JOGO_COPIA");

            migrationBuilder.DropColumn(
                name: "PERCENTUAL_PARCEIRO",
                table: "JOGO_COPIA");

            migrationBuilder.DropColumn(
                name: "ID_PARCEIRO",
                table: "CLIENTE");
        }
    }
}
