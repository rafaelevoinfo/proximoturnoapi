using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;

namespace ProximoTurnoApi.Application.Controllers;

[Route("api/parceiros")]
[ApiController]
[Authorize(Roles = Roles.Admin)]
public class ParceirosController(ILogger<ParceirosController> logger, IParceiroRepository _repository, SalvarParceiro _salvarParceiro) : ControllerBasico(logger) {

    [HttpGet]
    public async Task<IActionResult> GetParceiros() {
        return await EncapsulateRequestAsync(async () => {
            var parceiros = await _repository.GetAllAsync();
            return Ok(ApiResultDTO<List<ParceiroDTO>>.CreateSuccessResult(parceiros.Select(ParceiroDTO.FromModel).ToList(), "Parceiros recuperados com sucesso."));
        });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetParceiro([FromRoute] int id) {
        return await EncapsulateRequestAsync(async () => {
            var parceiro = await _repository.GetByIdAsync(id);
            if (parceiro is null) {
                return NotFound(ApiResultDTO<ParceiroDTO>.CreateFailureResult($"Parceiro de id {id} não encontrado."));
            }
            return Ok(ApiResultDTO<ParceiroDTO>.CreateSuccessResult(ParceiroDTO.FromModel(parceiro), "Parceiro recuperado com sucesso."));
        });
    }

    [HttpPost]
    public async Task<IActionResult> PostParceiro([FromBody] ParceiroDTO dto) {
        return await EncapsulateRequestAsync(async () => {
            dto.Id = 0;
            var id = await _salvarParceiro.ExecuteAsync(dto);
            if (id == 0) {
                return BadRequest(ApiResultDTO<ParceiroDTO>.CreateFailureResult(_salvarParceiro.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ParceiroDTO>.CreateSuccessResult(new ParceiroDTO { Id = id }, "Parceiro criado com sucesso."));
        });
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> PutParceiro([FromRoute] int id, [FromBody] ParceiroDTO dto) {
        return await EncapsulateRequestAsync(async () => {
            if (id != dto.Id || id == 0) {
                return BadRequest(ApiResultDTO<ParceiroDTO>.CreateFailureResult("ID do parceiro na URL não corresponde ao ID no corpo da requisição."));
            }
            var resultado = await _salvarParceiro.ExecuteAsync(dto);
            if (resultado == 0) {
                return BadRequest(ApiResultDTO<ParceiroDTO>.CreateFailureResult(_salvarParceiro.AggregateErrors()));
            }
            return Ok(ApiResultDTO<ParceiroDTO>.CreateSuccessResult(null, "Parceiro atualizado com sucesso."));
        });
    }
}
