namespace ProximoTurnoApi.Infrastructure.Services;

/// <summary>
/// Segura uma cópia de jogo para o carrinho de um cliente logado por alguns minutos, sem gravar
/// nada no banco. A reserva é do usuário (id do Identity), não do navegador: vale em qualquer
/// aparelho em que ele estiver logado. A cópia continua Disponível em JOGO_COPIA; quem lê o
/// catálogo desconta as cópias seguradas por outros usuários.
/// </summary>
public interface IReservasCarrinho {
    TimeSpan Duracao { get; }

    /// <summary>
    /// Segura uma cópia do jogo para o carrinho. <paramref name="copiasDisponiveis"/> é quantas
    /// cópias estão Disponíveis no banco: só reserva se sobrar alguma não segurada por outro
    /// usuário. Reservar de novo um jogo que o usuário já segura não renova o prazo: os 15
    /// minutos contam de quando o jogo entrou no carrinho.
    /// Devolve o fim da reserva, ou null quando não sobrou cópia.
    /// </summary>
    DateTimeOffset? Reservar(string idUsuario, int idJogo, int copiasDisponiveis);

    void Liberar(string idUsuario, int idJogo);
    void LiberarTudo(string idUsuario);

    /// <summary>Cópias do jogo seguradas por outros usuários. Null (visitante) conta todas.</summary>
    int SeguradasPorOutros(int idJogo, string? idUsuario);

    /// <summary>Reservas ainda válidas do usuário: jogo → fim da reserva.</summary>
    IReadOnlyDictionary<int, DateTimeOffset> DoUsuario(string idUsuario);
}

/// <summary>
/// Reservas num dicionário em memória. A expiração é preguiçosa: cada reserva guarda quando
/// vence e quem consulta ignora as vencidas, então não há timer nem job. As vencidas são
/// apagadas a cada escrita, o que mantém a memória do tamanho das reservas ativas.
/// <para>
/// Vale para uma instância só da API. Reiniciar a API apaga as reservas, o que só devolve os
/// jogos para Disponível antes da hora: o pedido continua validando a cópia no banco.
/// </para>
/// </summary>
public class ReservasCarrinhoMemoria(TimeProvider relogio) : IReservasCarrinho {
    public static readonly TimeSpan DuracaoPadrao = TimeSpan.FromMinutes(15);

    private readonly object _trava = new();
    // jogo → (usuário → fim da reserva)
    private readonly Dictionary<int, Dictionary<string, DateTimeOffset>> _porJogo = [];

    public TimeSpan Duracao { get; init; } = DuracaoPadrao;

    public DateTimeOffset? Reservar(string idUsuario, int idJogo, int copiasDisponiveis) {
        var agora = relogio.GetUtcNow();
        lock (_trava) {
            RemoverVencidas(agora);
            if (!_porJogo.TryGetValue(idJogo, out var donos)) {
                donos = [];
            }
            if (donos.TryGetValue(idUsuario, out var atual)) {
                return atual;
            }

            var outros = donos.Keys.Count(c => c != idUsuario);
            if (outros >= copiasDisponiveis) {
                return null;
            }

            var fim = agora + Duracao;
            donos[idUsuario] = fim;
            _porJogo[idJogo] = donos;
            return fim;
        }
    }

    public void Liberar(string idUsuario, int idJogo) {
        lock (_trava) {
            if (_porJogo.TryGetValue(idJogo, out var donos) && donos.Remove(idUsuario) && donos.Count == 0) {
                _porJogo.Remove(idJogo);
            }
            RemoverVencidas(relogio.GetUtcNow());
        }
    }

    public void LiberarTudo(string idUsuario) {
        lock (_trava) {
            foreach (var idJogo in _porJogo.Keys.ToList()) {
                var donos = _porJogo[idJogo];
                if (donos.Remove(idUsuario) && donos.Count == 0) {
                    _porJogo.Remove(idJogo);
                }
            }
            RemoverVencidas(relogio.GetUtcNow());
        }
    }

    public int SeguradasPorOutros(int idJogo, string? idUsuario) {
        var agora = relogio.GetUtcNow();
        lock (_trava) {
            return _porJogo.TryGetValue(idJogo, out var donos)
                ? donos.Count(c => c.Key != idUsuario && c.Value > agora)
                : 0;
        }
    }

    public IReadOnlyDictionary<int, DateTimeOffset> DoUsuario(string idUsuario) {
        var agora = relogio.GetUtcNow();
        lock (_trava) {
            var resultado = new Dictionary<int, DateTimeOffset>();
            foreach (var (idJogo, donos) in _porJogo) {
                if (donos.TryGetValue(idUsuario, out var fim) && fim > agora) {
                    resultado[idJogo] = fim;
                }
            }
            return resultado;
        }
    }

    private void RemoverVencidas(DateTimeOffset agora) {
        foreach (var idJogo in _porJogo.Keys.ToList()) {
            var donos = _porJogo[idJogo];
            foreach (var idUsuario in donos.Where(c => c.Value <= agora).Select(c => c.Key).ToList()) {
                donos.Remove(idUsuario);
            }
            if (donos.Count == 0) {
                _porJogo.Remove(idJogo);
            }
        }
    }
}
