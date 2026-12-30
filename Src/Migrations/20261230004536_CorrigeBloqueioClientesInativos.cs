using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProximoTurnoApi.Migrations
{
    /// <inheritdoc />
    public partial class CorrigeBloqueioClientesInativos : Migration
    {
        /// <summary>
        /// O bloqueio dos clientes inativos era gravado para dali a 100 anos, mas o driver do MySQL
        /// lê só os dois últimos dígitos do ano (2126 volta como 2026) e o login continuava aberto.
        /// Regrava o bloqueio de todo cliente inativo com a data de AtualizarStatusCliente.FimBloqueio.
        /// Parte de CLIENTE.ATIVO, e não da data gravada, porque qualquer atualização do usuário
        /// pode já ter salvo de volta a data lida errada.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE AspNetUsers u
JOIN CLIENTE c ON c.EMAIL = u.Email
SET u.LockoutEnabled = 1,
    u.LockoutEnd = '2049-12-31 00:00:00'
WHERE c.ATIVO = 0;");
        }

        /// <summary>Sem volta: a data anterior não bloqueava ninguém.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
