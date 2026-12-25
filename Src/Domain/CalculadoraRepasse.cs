namespace ProximoTurnoApi.Domain;

/// <param name="Percentual">Percentual congelado no item; null quando o item é da loja.</param>
public readonly record struct ItemParaRepasse(int IdItem, decimal Valor, bool Cancelado, int? IdParceiro, decimal? Percentual);

public readonly record struct RepasseItem(int IdItem, decimal Valor, decimal Desconto, decimal Liquido, int? IdParceiro, decimal? Percentual, decimal Repasse);

/// <summary>
/// Quanto de cada item vai para o parceiro dono da cópia. A taxa de entrega é da loja e não entra
/// aqui; o desconto do pedido (cupom + manual) é rateado entre os itens não cancelados na
/// proporção do valor de cada um. Repasse = (valor − desconto do item) × percentual.
/// </summary>
public static class CalculadoraRepasse {
    /// <param name="descontoTotal">Cupom + desconto manual do pedido.</param>
    /// <returns>Um resultado por item não cancelado, na ordem recebida.</returns>
    public static IReadOnlyList<RepasseItem> Calcular(IReadOnlyList<ItemParaRepasse> itens, decimal descontoTotal) {
        var ativos = itens.Where(i => !i.Cancelado).ToList();
        var soma = ativos.Sum(i => i.Valor);
        // O que passa da soma dos itens saiu da taxa de entrega, que é da loja.
        var efetivo = Math.Clamp(descontoTotal, 0m, Math.Max(soma, 0m));

        var resultado = new List<RepasseItem>(ativos.Count);
        var distribuido = 0m;
        for (var i = 0; i < ativos.Count; i++) {
            var item = ativos[i];
            decimal desconto;
            if (soma <= 0) {
                desconto = 0;
            } else if (i == ativos.Count - 1) {
                // O último fica com a sobra do arredondamento, para a soma fechar no desconto do pedido.
                desconto = Math.Clamp(efetivo - distribuido, 0m, item.Valor);
            } else {
                desconto = Arredondar(efetivo * item.Valor / soma);
            }
            distribuido += desconto;

            var liquido = item.Valor - desconto;
            var repasse = item.IdParceiro is not null && item.Percentual is decimal p
                ? Arredondar(liquido * p / 100m)
                : 0m;
            resultado.Add(new RepasseItem(item.IdItem, item.Valor, desconto, liquido, item.IdParceiro, item.Percentual, repasse));
        }
        return resultado;
    }

    private static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
