namespace ProximoTurnoApi.Application.DTOs;

public record ResumoParceiroDTO(int IdParceiro, string NomeParceiro, int QuantidadeItens, decimal ValorBruto, decimal Desconto, decimal ValorLiquido, decimal Repasse,
    decimal Repassado, decimal Pendente);

/// <summary>Um item alugado de cópia de parceiro. Sem dados do cliente: o parceiro também vê este relatório.</summary>
public record ItemRepasseDTO(int IdPedido, DateTime DataEntrega, int IdParceiro, string NomeParceiro, string NomeJogo, decimal Valor, decimal Desconto, decimal ValorLiquido, decimal Percentual, decimal Repasse,
    int IdItem, DateTime? DataRepasse, decimal? ValorRepassado);

/// <param name="TotalRepasse">Calculado de todos os itens. TotalRepassado = valores pagos; TotalPendente = calculado dos não pagos.</param>
public record RelatorioParceirosDTO(decimal TotalBruto, decimal TotalDesconto, decimal TotalRepasse, decimal TotalRepassado, decimal TotalPendente, List<ResumoParceiroDTO> Parceiros, List<ItemRepasseDTO> Itens);
