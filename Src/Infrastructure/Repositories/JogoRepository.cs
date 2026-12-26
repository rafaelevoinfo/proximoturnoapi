using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Domain;
using ProximoTurnoApi.Infrastructure.Models;

namespace ProximoTurnoApi.Infrastructure.Repositories;

public interface IJogoRepository : IBaseRepository {
    Task<List<Jogo>> GetAllAsync(FiltroJogoDTO filtro);
    Task<List<Jogo>> GetMaisAlugadosAsync();
    Task<List<Jogo>> GetNovidadesAsync(int quantidade = 3);
    Task<List<Jogo>> GetAllByIdsAsync(List<int> ids);
    Task<List<JogoCopia>> GetAllCopiasByIdsAsync(List<int> ids);
    Task<List<JogoCopia>> GetAllCopiasByIdJogoAsync(int idJogo);
    Task<Jogo?> GetByIdAsync(int id);
    Task<Jogo?> GetResumoByIdAsync(int id);
    Task<List<JogoCopia>> GetCopiasAsync(int id);
    Task<JogoCopia?> GetCopiaByIdAsync(int id);
    Task SaveAsync(Jogo jogo, bool commit = true);
    Task SaveAsync(JogoCopia jogo, bool commit = true);
    Task<bool> DeleteAsync(int id);
    Task<bool> ExisteAsync(int id);
    Task<bool> CopiaExisteAndDisponivel(int id);
}

public class JogoRepository : BaseRepository, IJogoRepository {

    public JogoRepository(DatabaseContext context) : base(context) {

    }

    public async Task<List<Jogo>> GetAllAsync(FiltroJogoDTO filtro) {
        var admin = filtro as FiltroJogoAdminDTO;

        // Listamos as colunas explicitamente para evitar conflitos de nomes (ex: ID e id)
        var sql = @"SELECT j.*
                    FROM JOGO j";
        var where = new List<string>();
        var parameters = new List<MySqlParameter>();

        if (!string.IsNullOrEmpty(filtro.Nome)) {
            where.Add("j.NOME LIKE @NOME");
            parameters.Add(new MySqlParameter("@NOME", $"%{filtro.Nome.ToLowerInvariant()}%"));
        }

        if (admin?.IdCategoria is int idCategoria) {
            where.Add("j.ID_CATEGORIA = @ID_CATEGORIA");
            parameters.Add(new MySqlParameter("@ID_CATEGORIA", idCategoria));
        }

        if (filtro.Categorias is { Count: > 0 } categorias) {
            // Ints vindos do model binding: seguros para entrar como literais, como nas tags.
            where.Add($"j.ID_CATEGORIA IN ({string.Join(",", categorias)})");
        }

        if (filtro.Tags != null && filtro.Tags.Count > 0) {
            // Para tags, usamos uma subquery ou join. Subquery é mais segura com FromSqlRaw.
            where.Add($"EXISTS (SELECT 1 FROM JOGO_TAG jt WHERE jt.ID_JOGO = j.ID AND jt.ID_TAG IN ({string.Join(",", filtro.Tags)}))");
        }

        if (filtro.IdadeMinima.HasValue) {
            where.Add("j.IDADE_MINIMA <= @IDADE_MINIMA");
            parameters.Add(new MySqlParameter("@IDADE_MINIMA", filtro.IdadeMinima.Value));
        }

        if (filtro.QtdeJogadores.HasValue) {
            where.Add("j.MINIMO_JOGADORES <= @QTDE_JOGADORES AND j.MAXIMO_JOGADORES >= @QTDE_JOGADORES");
            parameters.Add(new MySqlParameter("@QTDE_JOGADORES", filtro.QtdeJogadores.Value));
        }

        where.AddRange(CondicoesSituacao(admin?.Situacao));

        if (where.Count > 0) {
            sql += " WHERE " + string.Join(" AND ", where);
        }

        // O uso de .AsSplitQuery() melhora muito a performance ao carregar múltiplas coleções.
        IQueryable<Jogo> query = _dbContext.Jogos
            .FromSqlRaw(sql, [.. parameters])
            .Include(j => j.Categoria)
            .Include(j => j.Tags)
            .Include(j => j.Links)
            .Include(j => j.Fotos!.OrderBy(f => f.Ordem).Take(1))
            .Include(j => j.Copias)
            .AsSplitQuery()
            .AsNoTracking();
        query = Ordenar(query, _dbContext, filtro.Ordem);

        if (filtro.Page.HasValue && filtro.PageSize.HasValue) {
            var skip = (filtro.Page.Value - 1) * filtro.PageSize.Value;
            query = query.Skip(skip).Take(filtro.PageSize.Value);
        }

        return await query.ToListAsync();
    }

    public const string OrdemMaisAlugados = "mais-alugados";

    /// <summary>
    /// Ordem do catálogo. "mais-alugados" usa a regra de <see cref="GetMaisAlugadosAsync"/> (itens Entregue/Devolvido,
    /// cada renovação conta); empate por nome e id para a paginação não repetir nem pular jogos.
    /// </summary>
    public static IQueryable<Jogo> Ordenar(IQueryable<Jogo> query, DatabaseContext db, string? ordem) {
        if (ordem == OrdemMaisAlugados) {
            return query
                .OrderByDescending(j => db.ItemPedidos.Count(i => i.JogoCopia.IdJogo == j.Id
                    && (i.Status == StatusPedido.Entregue || i.Status == StatusPedido.Devolvido)))
                .ThenBy(j => j.Nome)
                .ThenBy(j => j.Id);
        }
        return query.OrderBy(j => j.Nome).ThenBy(j => j.Id);
    }

    /// <summary>
    /// Condições SQL da situação do jogo pelas cópias. Sem situação, só esconde os desativados.
    /// Os status entram como literais: são constantes do enum, não vêm do usuário.
    /// </summary>
    public static IEnumerable<string> CondicoesSituacao(SituacaoJogoFiltro? situacao) {
        static string Copia(string condicao) => $"EXISTS (SELECT 1 FROM JOGO_COPIA jc WHERE jc.ID_JOGO = j.ID AND {condicao})";
        static string Em(params StatusJogo[] status) => $"jc.STATUS IN ({string.Join(", ", status.Select(s => (short)s))})";

        var disponivel = Em(StatusJogo.Disponivel);
        var ativa = $"jc.STATUS != {(short)StatusJogo.Desativado}";

        return situacao switch {
            SituacaoJogoFiltro.Disponiveis => [Copia(disponivel)],
            SituacaoJogoFiltro.Indisponiveis => [
                "NOT " + Copia(disponivel),
                Copia(Em(StatusJogo.Reservado, StatusJogo.Alugado, StatusJogo.Manutencao)),
            ],
            SituacaoJogoFiltro.ApenasEmEventos => [
                Copia(Em(StatusJogo.ApenasEmEventos)),
                "NOT " + Copia($"{ativa} AND jc.STATUS != {(short)StatusJogo.ApenasEmEventos}"),
            ],
            // Jogo inativo = todas as cópias desativadas.
            SituacaoJogoFiltro.Desativados => [Copia(Em(StatusJogo.Desativado)), "NOT " + Copia(ativa)],
            // Filtro fixo para não trazer jogos desativados.
            _ => [Copia(ativa)],
        };
    }

    public async Task<Jogo?> GetByIdAsync(int id) {
        return await _dbContext.Jogos
            .Include(j => j.Tags)
            .Include(j => j.Links)
            .Include(j => j.Fotos)
            .Include(j => j.Copias)!
                .ThenInclude(c => c.Parceiro)
            .AsTracking()
            .FirstOrDefaultAsync(j => j.Id == id);
    }


    // Projeção leve: apenas as colunas necessárias para validações/mensagens,
    // evitando carregar Tags/Links/Fotos/Copias como o GetByIdAsync faz.
    public Task<Jogo?> GetResumoByIdAsync(int id) {
        return _dbContext.Jogos
            .Where(j => j.Id == id)
            .Select(j => new Jogo {
                Id = j.Id,
                Nome = j.Nome,
                IdCategoria = j.IdCategoria
            })
            .AsNoTracking()
            .FirstOrDefaultAsync();
    }

    public async Task<JogoCopia?> GetCopiaByIdAsync(int id) {
        return await _dbContext.JogoCopias
           .Include(jc => jc.Jogo)
           .AsTracking()
           .FirstOrDefaultAsync(j => j.Id == id);
    }

    public async Task SaveAsync(Jogo jogo, bool commit = true) {
        await SaveChangesAsync(_dbContext.Jogos, jogo, commit);
    }

    public async Task SaveAsync(JogoCopia jogoCopia, bool commit = true) {
        await SaveChangesAsync(_dbContext.JogoCopias, jogoCopia, commit);
    }

    public async Task<bool> DeleteAsync(int id) {
        return await _dbContext.Jogos
            .Where(j => j.Id == id)
            .ExecuteDeleteAsync() > 0;
    }

    public Task<bool> ExisteAsync(int id) {
        return _dbContext.Jogos.AnyAsync(j => j.Id == id);
    }

    public Task<List<Jogo>> GetAllByIdsAsync(List<int> ids) {
        return _dbContext.Jogos
            .Where(j => ids.Contains(j.Id))
            //Nao quero carregar todos os dados do jogo
            .Select(j => new Jogo {
                Id = j.Id,
                Nome = j.Nome,
                IdCategoria = j.IdCategoria
            })
            .AsTracking()
            .ToListAsync();
    }

    public async Task<List<JogoCopia>> GetAllCopiasByIdsAsync(List<int> ids) {
        return await _dbContext.JogoCopias
            .Where(c => ids.Contains(c.Id))
            .AsTracking()
            .ToListAsync();
    }

    public async Task<List<Jogo>> GetMaisAlugadosAsync() {
        // Conta pelo status do item (o pedido pode ter devolucao parcial): Entregue/Devolvido = o jogo saiu.
        // Cada renovacao gera um item novo e conta como um novo aluguel; jogos desativados ficam fora.
        var maisAlugadosIds = await _dbContext.Database
            .SqlQuery<int>(@$"
            select jc.ID_JOGO
              from PEDIDO_ITEM pi
            inner join JOGO_COPIA jc on (jc.ID = pi.ID_JOGO_COPIA)
            where pi.STATUS in ({(short)StatusPedido.Entregue}, {(short)StatusPedido.Devolvido})
              and exists (select 1 from JOGO_COPIA ativa where ativa.ID_JOGO = jc.ID_JOGO and ativa.STATUS != {(short)StatusJogo.Desativado})
            group by jc.ID_JOGO
            order by count(*) desc, jc.ID_JOGO desc
            limit 3")
            .ToListAsync();

        if (maisAlugadosIds.Count < 3) {
            var faltantes = 3 - maisAlugadosIds.Count;
            var recentesIds = await _dbContext.Jogos
                .Where(j => !maisAlugadosIds.Contains(j.Id))
                .Where(j => _dbContext.JogoCopias.Any(jc => jc.IdJogo == j.Id && jc.Status != StatusJogo.Desativado))
                .OrderByDescending(j => j.Id)
                .Take(faltantes)
                .Select(j => j.Id)
                .ToListAsync();

            maisAlugadosIds.AddRange(recentesIds);
        }

        var jogos = await _dbContext.Jogos
            .Include(j => j.Fotos!.OrderBy(f => f.Ordem).Take(1))
            .Include(j => j.Copias)
            .Where(j => maisAlugadosIds.Contains(j.Id))
            .AsNoTracking()
            .ToListAsync();

        // O banco devolve os jogos ordenados por ID; reaplica a ordem do ranking.
        return jogos.OrderBy(j => maisAlugadosIds.IndexOf(j.Id)).ToList();
    }

    // Os jogos nao possuem data de cadastro, entao o ID (auto incremento) define a ordem de cadastro.
    public async Task<List<Jogo>> GetNovidadesAsync(int quantidade = 3) {
        return await _dbContext.Jogos
            .Include(j => j.Categoria)
            .Include(j => j.Fotos!.OrderBy(f => f.Ordem).Take(1))
            .Include(j => j.Copias)
            .Where(j => _dbContext.JogoCopias.Any(jc => jc.IdJogo == j.Id && jc.Status != StatusJogo.Desativado && jc.Status != StatusJogo.ApenasEmEventos))
            .OrderByDescending(j => j.Id)
            .Take(quantidade)
            .AsSplitQuery()
            .AsNoTracking()
            .ToListAsync();
    }

    public Task<bool> CopiaExisteAndDisponivel(int idCopia) {
        return _dbContext.Jogos
            .Include(j => j.Copias)
            .AnyAsync(j => j.Copias != null && j.Copias.Any(c => c.Id == idCopia && c.Status == StatusJogo.Disponivel));
    }

    public async Task<List<JogoCopia>> GetAllCopiasByIdJogoAsync(int idJogo) {
        return await _dbContext.JogoCopias
            .Where(c => c.IdJogo == idJogo)
            .AsTracking()
            .ToListAsync();
    }

    public async Task<List<JogoCopia>> GetCopiasAsync(int idJogo) {
        return await _dbContext.JogoCopias
            .Where(jc => jc.IdJogo == idJogo)
            .ToListAsync();
    }

}
