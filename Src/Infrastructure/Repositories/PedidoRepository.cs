using Microsoft.EntityFrameworkCore;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Infrastructure.Repositories;

public interface IPedidoRepository : IBaseRepository {
    Task SaveAsync(Pedido pedido, bool commit = true);
    Task<List<Pedido>> GetAllAsync(FiltroPedidoDTO filtro);
    Task<Pedido?> GetByIdAsync(int id);
    Task<bool> DeleteAsync(int id);

    /// <summary>Pedidos que impedem a exclusão da conta: ainda não devolvidos nem cancelados.</summary>
    Task<List<Pedido>> ObterPedidosEmAbertoAsync(int idCliente);

    /// <summary>
    /// Pedidos com algum item ainda com o cliente, a devolver no dia, e cujo lembrete ainda não
    /// saiu nesse dia. Os itens vêm todos: quem chama filtra os que vencem no dia.
    /// </summary>
    Task<List<Pedido>> ObterComLembreteDevolucaoPendenteAsync(DateTime dia);

    Task MarcarLembreteDevolucaoAsync(IReadOnlyCollection<int> idsItens, DateTime quando);

    /// <summary>
    /// Pedidos com algum item ainda com o cliente, vencido antes do dia, e que ainda não entrou
    /// no resumo de atrasados desse dia. Os itens vêm todos: quem chama filtra os atrasados.
    /// </summary>
    Task<List<Pedido>> ObterComAlertaAtrasoPendenteAsync(DateTime dia);

    Task MarcarAlertaAtrasoAsync(IReadOnlyCollection<int> idsItens, DateTime quando);
}

public class PedidoRepository(DatabaseContext dbContext) : BaseRepository(dbContext), IPedidoRepository {

    public async Task<List<Pedido>> GetAllAsync(FiltroPedidoDTO filtro) {
        var query = _dbContext.Pedidos
            .Include(p => p.Cliente)
            .Include(p => p.Cupom)
            .Include(p => p.Items)!
                .ThenInclude(j => j.JogoCopia)
                    .ThenInclude(jc => jc.Jogo)
            .AsQueryable();

        if (filtro.IdCliente.HasValue) {
            query = query.Where(p => p.Cliente.Id == filtro.IdCliente.Value);
        }

        if (filtro.DataInicial.HasValue) {
            var dataInicial = filtro.DataInicial.Value.ToDateTime(TimeOnly.MinValue);
            query = query.Where(p => p.DataHora >= dataInicial);
        }

        if (filtro.DataFinal.HasValue) {
            var dataFinal = filtro.DataFinal.Value.ToDateTime(new TimeOnly(23, 59, 59));
            query = query.Where(p => p.DataHora <= dataFinal);
        }

        // Cada situacao marcada vira um ramo do OU: o pedido entra no resultado se
        // atender a pelo menos uma delas. "Entregue" exclui os vencidos, que sao
        // trazidos pelo ramo de atrasados.
        // Os booleanos sao calculados aqui fora para virarem parametros do SQL,
        // em vez de depender do EF traduzir List.Contains sobre enum.
        var querPendente = filtro.Status?.Contains(StatusPedido.Pendente) == true;
        var querEntregue = filtro.Status?.Contains(StatusPedido.Entregue) == true;
        var querDevolvido = filtro.Status?.Contains(StatusPedido.Devolvido) == true;
        var querCancelado = filtro.Status?.Contains(StatusPedido.Cancelado) == true;
        var querAtrasado = filtro.Atrasados;

        if (querPendente || querEntregue || querDevolvido || querCancelado || querAtrasado) {
            // nao vou considerar horas, apenas dias
            var hoje = DateTime.Today;
            query = query.Where(p =>
                (querPendente && p.Status == StatusPedido.Pendente) ||
                (querDevolvido && p.Status == StatusPedido.Devolvido) ||
                (querCancelado && p.Status == StatusPedido.Cancelado) ||
                (querEntregue && p.Status == StatusPedido.Entregue &&
                    !p.Items!.Any(i => i.Status == StatusPedido.Entregue && i.DataDevolucao.Date < hoje)) ||
                (querAtrasado &&
                    p.Items!.Any(i => i.Status == StatusPedido.Entregue && i.DataDevolucao.Date < hoje)));
        }

        return await query
            .AsNoTracking()
            .OrderByDescending(p => p.Id)
            .ToListAsync();
    }

    public async Task<Pedido?> GetByIdAsync(int id) {
        return await _dbContext.Pedidos
            .Include(p => p.Cliente)
            .Include(p => p.Cupom)
            .Include(p => p.Items)!
                .ThenInclude(j => j.JogoCopia)
                    .ThenInclude(jc => jc.Jogo)
            // Entregar/Renovar congelam no item o percentual padrão do parceiro da cópia.
            .Include(p => p.Items)!
                .ThenInclude(j => j.JogoCopia)
                    .ThenInclude(jc => jc.Parceiro)
            .AsTracking()
            .FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<bool> DeleteAsync(int id) {
        return await _dbContext.Pedidos
            .Where(p => p.Id == id)
            .ExecuteDeleteAsync() > 0;
    }

    public async Task SaveAsync(Pedido pedido, bool commit) {
        await SaveChangesAsync(_dbContext.Pedidos, pedido, commit);
    }

    public async Task<List<Pedido>> ObterPedidosEmAbertoAsync(int idCliente) {
        return await _dbContext.Pedidos
            .AsNoTracking()
            .Include(p => p.Items)!
                .ThenInclude(i => i.JogoCopia)
                    .ThenInclude(jc => jc.Jogo)
            .Where(p => p.Cliente.Id == idCliente
                     && (p.Status == StatusPedido.Pendente || p.Status == StatusPedido.Entregue))
            .ToListAsync();
    }

    public async Task<List<Pedido>> ObterComLembreteDevolucaoPendenteAsync(DateTime dia) {
        var inicio = dia.Date;
        var fim = inicio.AddDays(1);
        return await _dbContext.Pedidos
            .AsNoTracking()
            .Include(p => p.Cliente)
            .Include(p => p.Items)!
                .ThenInclude(i => i.JogoCopia)
                    .ThenInclude(jc => jc.Jogo)
            .Where(p => p.Items.Any(i => i.Status == StatusPedido.Entregue
                                      && i.DataDevolucao >= inicio && i.DataDevolucao < fim
                                      && (i.DataLembreteDevolucao == null || i.DataLembreteDevolucao < inicio)))
            .ToListAsync();
    }

    public async Task MarcarLembreteDevolucaoAsync(IReadOnlyCollection<int> idsItens, DateTime quando) {
        await _dbContext.ItemPedidos
            .Where(i => idsItens.Contains(i.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.DataLembreteDevolucao, quando));
    }

    public async Task<List<Pedido>> ObterComAlertaAtrasoPendenteAsync(DateTime dia) {
        var inicio = dia.Date;
        return await _dbContext.Pedidos
            .AsNoTracking()
            .Include(p => p.Cliente)
            .Include(p => p.Items)!
                .ThenInclude(i => i.JogoCopia)
                    .ThenInclude(jc => jc.Jogo)
            .Where(p => p.Items.Any(i => i.Status == StatusPedido.Entregue
                                      && i.DataDevolucao < inicio
                                      && (i.DataAlertaAtraso == null || i.DataAlertaAtraso < inicio)))
            .ToListAsync();
    }

    public async Task MarcarAlertaAtrasoAsync(IReadOnlyCollection<int> idsItens, DateTime quando) {
        await _dbContext.ItemPedidos
            .Where(i => idsItens.Contains(i.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.DataAlertaAtraso, quando));
    }
}
