using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Services;

namespace ProximoTurnoApi.Application.Controllers;

/// <param name="ExpiraEm">Fim da reserva. Null para o admin, que não reserva nem é barrado.</param>
public record ReservaCarrinhoDTO(int IdJogo, DateTimeOffset? ExpiraEm);

/// <summary>
/// Reservas do carrinho: o jogo fica segurado por 15 minutos para o usuário logado que o colocou
/// no carrinho. Visitante não reserva (o front só chama depois do login).
/// </summary>
[Route("api/carrinho/reservas")]
[ApiController]
[Authorize]
public class CarrinhoController(ILogger<CarrinhoController> logger,
                                ReservarJogoCarrinho _reservarUseCase,
                                IReservasCarrinho _reservas) : ControllerBasico(logger) {

    [HttpGet]
    public IActionResult Listar() {
        var reservas = _reservas.DoUsuario(UsuarioLogado.Id(User)!)
            .Select(r => new ReservaCarrinhoDTO(r.Key, r.Value)).ToList();
        return Ok(ApiResultDTO<List<ReservaCarrinhoDTO>>.CreateSuccessResult(reservas));
    }

    [HttpPost("{idJogo:int}")]
    public async Task<IActionResult> Reservar([FromRoute] int idJogo) {
        return await EncapsulateRequestAsync(async () => {
            // O admin passa por cima das reservas: não segura cópia nem é barrado por elas.
            if (UsuarioLogado.Admin(User)) {
                return Ok(ApiResultDTO<ReservaCarrinhoDTO>.CreateSuccessResult(new ReservaCarrinhoDTO(idJogo, null)));
            }
            var fim = await _reservarUseCase.ExecuteAsync(UsuarioLogado.Id(User)!, idJogo);
            if (fim is null) {
                return Conflict(ApiResultDTO<ReservaCarrinhoDTO>.CreateFailureResult(_reservarUseCase.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ReservaCarrinhoDTO>.CreateSuccessResult(new ReservaCarrinhoDTO(idJogo, fim.Value), "Jogo reservado no carrinho."));
        });
    }

    [HttpDelete("{idJogo:int}")]
    public IActionResult Liberar([FromRoute] int idJogo) {
        _reservas.Liberar(UsuarioLogado.Id(User)!, idJogo);
        return NoContent();
    }

    [HttpDelete]
    public IActionResult LiberarTudo() {
        _reservas.LiberarTudo(UsuarioLogado.Id(User)!);
        return NoContent();
    }
}
