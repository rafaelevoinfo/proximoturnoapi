using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.UseCases;

/// <summary>Cria (Id == 0) ou atualiza um parceiro. Devolve o id, ou 0 com as notificações do erro.</summary>
public class SalvarParceiro(IParceiroRepository _repository, ILogger<SalvarParceiro> logger) : UseCaseBasico {
    public const decimal PercentualMinimo = 0m;
    public const decimal PercentualMaximo = 100m;

    public async Task<int> ExecuteAsync(ParceiroDTO dto) {
        if (string.IsNullOrWhiteSpace(dto.Nome)) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "O nome do parceiro é obrigatório."));
        }
        if (dto.PercentualPadrao < PercentualMinimo || dto.PercentualPadrao > PercentualMaximo) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.BadRequest, "O percentual padrão deve estar entre 0 e 100."));
        }
        if (!IsValid) {
            return 0;
        }

        var parceiro = dto.Id == 0 ? new Infrastructure.Models.Parceiro() : await _repository.GetByIdAsync(dto.Id);
        if (parceiro is null) {
            AddNotification(UseCaseNotification.Create(UseCaseNotificationType.NotFound, "Parceiro não encontrado."));
            return 0;
        }

        dto.CopiarPara(parceiro);
        await _repository.SaveAsync(parceiro);
        logger.LogInformation("Parceiro {ParceiroId} ({Nome}) salvo.", parceiro.Id, parceiro.Nome);
        return parceiro.Id;
    }
}
