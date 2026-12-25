using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.UseCases;

/// <summary>
/// Marca como pagos os repasses pendentes de um parceiro no relatório informado (já filtrado pelo
/// período), gravando o valor calculado de cada item. Só grava se a soma bater com o valor que o
/// admin confirmou: evita marcar algo diferente do que ele viu (pedido novo, outra aba, desconto alterado).
/// </summary>
public class MarcarRepasse(IRepasseRepository _repository, ILogger<MarcarRepasse> logger) : UseCaseBasico {
    public const string ValoresMudaram = "Os valores mudaram desde a confirmação. Atualize a tela e confira de novo.";

    /// <returns>Quantidade de itens marcados, ou 0 com as notificações do erro.</returns>
    public async Task<int> ExecuteAsync(RelatorioParceirosDTO relatorio, int idParceiro, decimal valorEsperado) {
        var pendentes = relatorio.Itens.Where(i => i.IdParceiro == idParceiro && i.DataRepasse is null).ToList();
        if (pendentes.Count == 0) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "Nenhum repasse pendente para este parceiro no período."));
            return 0;
        }
        var total = pendentes.Sum(i => i.Repasse);
        if (total != valorEsperado) {
            logger.LogWarning("Repasse do parceiro {IdParceiro} não marcado: esperado {Esperado}, calculado {Total}.", idParceiro, valorEsperado, total);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, ValoresMudaram));
            return 0;
        }

        var marcados = await _repository.MarcarRepassadosAsync(pendentes.ToDictionary(i => i.IdItem, i => i.Repasse), DateTime.Now);
        if (marcados == 0) {
            logger.LogWarning("Repasse do parceiro {IdParceiro} não marcado: itens já marcados por outra operação.", idParceiro);
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, ValoresMudaram));
            return 0;
        }
        logger.LogInformation("Repasse do parceiro {IdParceiro} marcado como pago: {Quantidade} itens, {Total}.", idParceiro, marcados, total);
        return marcados;
    }
}
