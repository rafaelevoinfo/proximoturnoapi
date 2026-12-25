namespace ProximoTurnoApi.Application.DTOs;

public record ResumoParceiroDTO(int IdParceiro, string NomeParceiro, int QuantidadeItens, decimal ValorBruto, decimal Desconto, decimal ValorLiquido, decimal Repasse);

/// <summary>Um item alugado de cópia de parceiro. Sem dados do cliente: o parceiro também vê este relatório.</summary>
public record ItemRepasseDTO(int IdPedido, DateTime DataEntrega, int IdParceiro, string NomeParceiro, string NomeJogo, decimal Valor, decimal Desconto, decimal ValorLiquido, decimal Percentual, decimal Repasse);

public record RelatorioParceirosDTO(decimal TotalBruto, decimal TotalDesconto, decimal TotalRepasse, List<ResumoParceiroDTO> Parceiros, List<ItemRepasseDTO> Itens);
