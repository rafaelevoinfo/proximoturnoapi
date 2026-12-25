using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.UseCases;

/// <summary>Volta um item marcado como repassado para pendente (correção de engano do admin).</summary>
public class DesfazerRepasse(IRepasseRepository _repository, ILogger<DesfazerRepasse> logger) : UseCaseBasico {
    public async Task<bool> ExecuteAsync(int idItem) {
        var item = await _repository.GetItemAsync(idItem);
        if (item is null) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "Item não encontrado."));
            return false;
        }
        if (item.DataRepasse is null) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "Este item não está marcado como repassado."));
            return false;
        }
        item.DataRepasse = null;
        item.ValorRepassado = null;
        await _repository.SaveAsync();
        logger.LogInformation("Repasse do item {IdItem} desfeito.", idItem);
        return true;
    }
}
