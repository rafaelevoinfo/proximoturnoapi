using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProximoTurnoApi.Migrations
{
    /// <inheritdoc />
    public partial class RepasseParceirosPedidosAnteriores : Migration
    {
        /// <summary>
        /// Pedidos entregues a partir de 01/12/2026, antes da função de parceiros, ficaram sem
        /// parceiro no item (o parceiro é gravado na entrega). Aplica o dono atual da cópia e o
        /// percentual da cópia (ou o padrão do parceiro) aos itens não cancelados desses pedidos
        /// que ainda não têm parceiro. Itens que já têm parceiro não são tocados.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE PEDIDO_ITEM i
JOIN PEDIDO p     ON p.ID = i.ID_PEDIDO
JOIN JOGO_COPIA c ON c.ID = i.ID_JOGO_COPIA
JOIN PARCEIRO pa  ON pa.ID = c.ID_PARCEIRO
SET i.ID_PARCEIRO = c.ID_PARCEIRO,
    i.PERCENTUAL_PARCEIRO = COALESCE(c.PERCENTUAL_PARCEIRO, pa.PERCENTUAL_PADRAO)
WHERE i.ID_PARCEIRO IS NULL
  AND i.STATUS <> 3
  AND p.STATUS IN (1, 2)
  AND p.DATA_HORA_ENTREGA >= '2026-12-01';");
        }

        /// <summary>
        /// Sem volta: depois de aplicado, não dá para distinguir esses itens dos que receberam o
        /// parceiro na entrega. Os dados ficam como estão.
        /// </summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
