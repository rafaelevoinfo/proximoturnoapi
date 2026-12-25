using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.UseCases;

/// <summary>Pedido já carregado para o cálculo do repasse. DescontoTotal = cupom + desconto manual.</summary>
public record PedidoRepasse(int IdPedido, DateTime DataEntrega, decimal DescontoTotal, List<ItemPedidoRepasse> Itens);
public record ItemPedidoRepasse(int IdItem, string NomeJogo, decimal Valor, bool Cancelado, int? IdParceiro, string? NomeParceiro, decimal? Percentual,
    DateTime? DataRepasse = null, decimal? ValorRepassado = null);

/// <summary>
/// Repasse aos parceiros dos pedidos entregues no período (mesmo critério do faturamento:
/// Entregue ou Devolvido, pela data de entrega). Usa o parceiro e o percentual congelados no item.
/// </summary>
public class ObterRelatorioParceiros(DatabaseContext dbContext) : UseCaseBasico {
    /// <param name="idParceiro">Só este parceiro; null = todos.</param>
    public async Task<RelatorioParceirosDTO> ExecuteAsync(DateOnly? dataInicial, DateOnly? dataFinal, int? idParceiro) {
        var inicio = (dataInicial ?? DateOnly.FromDateTime(DateTime.Today.AddDays(-30))).ToDateTime(TimeOnly.MinValue);
        var fimExclusivo = (dataFinal ?? DateOnly.FromDateTime(DateTime.Today)).AddDays(1).ToDateTime(TimeOnly.MinValue);

        var pedidos = await dbContext.Pedidos
            .AsNoTracking()
            .Where(p => (p.Status == StatusPedido.Entregue || p.Status == StatusPedido.Devolvido)
                     && p.DataHoraEntrega >= inicio
                     && p.DataHoraEntrega < fimExclusivo
                     && p.Items.Any(i => i.IdParceiro != null && (idParceiro == null || i.IdParceiro == idParceiro)))
            .Select(p => new PedidoRepasse(
                p.Id,
                p.DataHoraEntrega!.Value,
                p.ValorDesconto + p.DescontoManual,
                p.Items.Select(i => new ItemPedidoRepasse(
                    i.Id,
                    i.JogoCopia.Jogo!.Nome,
                    i.Valor,
                    i.Status == StatusPedido.Cancelado,
                    i.IdParceiro,
                    i.Parceiro != null ? i.Parceiro.Nome : null,
                    i.PercentualParceiro,
                    i.DataRepasse,
                    i.ValorRepassado)).ToList()))
            .ToListAsync();

        return Montar(pedidos, idParceiro);
    }

    public static RelatorioParceirosDTO Montar(IEnumerable<PedidoRepasse> pedidos, int? idParceiro) {
        var itens = new List<ItemRepasseDTO>();
        foreach (var pedido in pedidos) {
            // O rateio usa todos os itens do pedido, inclusive os da loja e os de outros parceiros.
            var calculo = CalculadoraRepasse.Calcular(
                pedido.Itens.Select(i => new ItemParaRepasse(i.IdItem, i.Valor, i.Cancelado, i.IdParceiro, i.Percentual)).ToList(),
                pedido.DescontoTotal);
            foreach (var r in calculo) {
                if (r.IdParceiro is not int id || (idParceiro is not null && id != idParceiro)) {
                    continue;
                }
                var origem = pedido.Itens.First(i => i.IdItem == r.IdItem);
                itens.Add(new ItemRepasseDTO(pedido.IdPedido, pedido.DataEntrega, id, origem.NomeParceiro ?? $"Parceiro #{id}",
                    origem.NomeJogo, r.Valor, r.Desconto, r.Liquido, r.Percentual ?? 0m, r.Repasse,
                    r.IdItem, origem.DataRepasse, origem.DataRepasse is null ? null : origem.ValorRepassado ?? 0m));
            }
        }

        var resumo = itens
            .GroupBy(i => i.IdParceiro)
            .Select(g => new ResumoParceiroDTO(g.Key, g.First().NomeParceiro, g.Count(),
                g.Sum(i => i.Valor), g.Sum(i => i.Desconto), g.Sum(i => i.ValorLiquido), g.Sum(i => i.Repasse),
                Repassado(g), Pendente(g)))
            .OrderByDescending(p => p.Repasse)
            .ThenBy(p => p.NomeParceiro)
            .ToList();

        return new RelatorioParceirosDTO(
            itens.Sum(i => i.Valor),
            itens.Sum(i => i.Desconto),
            itens.Sum(i => i.Repasse),
            Repassado(itens),
            Pendente(itens),
            resumo,
            itens.OrderByDescending(i => i.DataEntrega).ThenByDescending(i => i.IdPedido).ToList());
    }

    /// <summary>Já pago: soma o valor gravado na marcação, não o calculado hoje.</summary>
    private static decimal Repassado(IEnumerable<ItemRepasseDTO> itens) =>
        itens.Where(i => i.DataRepasse is not null).Sum(i => i.ValorRepassado ?? 0m);

    private static decimal Pendente(IEnumerable<ItemRepasseDTO> itens) =>
        itens.Where(i => i.DataRepasse is null).Sum(i => i.Repasse);
}
