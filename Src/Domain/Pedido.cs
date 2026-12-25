using System;
using System.Globalization;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Services;

namespace ProximoTurnoApi.Domain;

public enum StatusPedido : short {
    Pendente,
    Entregue,
    Devolvido,
    Cancelado
}

public class Pedido : BaseModel {
    public Cliente Cliente { get; }
    public int? IdPedidoOriginal { get; init; }
    //Em caso de renovações, estara preenchido com o pedido que gerou a renovacao
    public Pedido? PedidoOriginal { get; init; }
    public DateTime DataHora { get; init; }
    public DateTime? DataHoraEntrega { get; private set; }
    private decimal _valorTotal;
    public decimal ValorTotal {
        get => _valorTotal;
        private set => _valorTotal = value;
    }

    public int? IdCupom { get; private set; }
    public Cupom? Cupom { get; private set; }

    /// <summary>Desconto do cupom. Zera junto com o cupom (RemoverCupom).</summary>
    public decimal ValorDesconto { get; private set; } = 0;
    /// <summary>
    /// Desconto avulso, em reais, que só o admin informa, sem precisar de cupom. Soma com o do
    /// cupom e não é zerado por RemoverCupom.
    /// </summary>
    public decimal DescontoManual { get; private set; } = 0;
    public StatusPedido Status { get; private set; }
    public string? MetodoPagamento { get; private set; }
    public string? MetodoEntrega { get; private set; }
    public DateTime? DataHoraAlteracao { get; private set; }
    private List<ItemPedido> _items = [];
    public IReadOnlyList<ItemPedido> Items {
        get => _items.AsReadOnly();
        private set => _items = [.. value];
    }

#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.
    private Pedido() {

    }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.

    public Pedido(Cliente cliente, string? metodoPagamento = null, string? metodoEntrega = null) {
        if (cliente is null) {
            throw new Exception("Não é possível criar um pedido sem um cliente");
        }
        Cliente = cliente;
        DataHora = DateTime.Now;
        DataHoraAlteracao = DataHora;
        MetodoPagamento = metodoPagamento;
        MetodoEntrega = metodoEntrega;
    }

    public DateTime CalcularDataDevolucao(int qtdeDias) {
        var dataBase = DataHoraEntrega ?? DataHora;
        return dataBase.Date
            .AddDays(qtdeDias)
            .AddHours(23)
            .AddMinutes(59)
            .AddSeconds(59);
    }

    public bool AdicionarItem(ItemPedido item) {
        Clear();
        if (Status != StatusPedido.Pendente) {
            AddNotification("ERRO", $"Não é possivel adicionar novos items a um pedido no status {Status}");
        }
        if (item.JogoCopia is null) {
            AddNotification("ERRO", $"O jogo não foi selecionado");
        } else {
            if (item.JogoCopia.Status != StatusJogo.Disponivel) {
                AddNotification("ERRO", $"O jogo {item.JogoCopia.Jogo?.Nome} não esta disponível para aluguel");
            }
            if (_items.Any(i => i.JogoCopia.IdJogo == item.JogoCopia.IdJogo)) {
                AddNotification("ERRO", $"O jogo {item.JogoCopia.Jogo?.Nome} já foi adicionado a este pedido");
            }
        }

        if (!IsValid) {
            return false;
        }
        // Só depois de validar: reservar uma cópia recusada (em manutenção, por exemplo) e
        // depois salvar o contexto a devolveria ao aluguel no cancelamento do pedido.
        item.JogoCopia!.Status = StatusJogo.Reservado;
        item.Status = StatusPedido.Pendente;
        _items.Add(item);
        CalcularTotal();
        RegistrarAlteracao();

        return true;
    }


    public bool RemoverItem(int idItemPedido) {
        Clear();
        if (Status != StatusPedido.Pendente) {
            AddNotification("ERRO", $"Não é possivel remover items de um pedido no status {Status}");
        }
        for (var i = _items.Count - 1; i >= 0; i--) {
            if (_items[i].Id == idItemPedido) {
                _items[i].JogoCopia.Status = StatusJogo.Disponivel;
                _items.RemoveAt(i);
                CalcularTotal();
                RegistrarAlteracao();
                return true;
            }
        }
        CalcularTotal();
        return false;
    }

    public bool RemoverItem(ItemPedido item) {
        Clear();
        if (Status != StatusPedido.Pendente) {
            AddNotification("ERRO", $"Não é possivel remover items de um pedido no status {Status}");
        }
        item.JogoCopia.Status = StatusJogo.Disponivel;
        var result = _items.Remove(item);
        CalcularTotal();
        if (result) {
            RegistrarAlteracao();
        }
        return result;
    }

    public bool Entregar(ICategoriaPeriodoCache cache, DateTime? dataDevolucao = null) {
        Clear();
        if (Status != StatusPedido.Pendente) {
            AddNotification("ERRO", $"Somente um pedido no status {StatusPedido.Pendente} pode ser entregue.");
            return false;
        }
        if (dataDevolucao.HasValue && dataDevolucao.Value.Date <= DateTime.Now.Date) {
            AddNotification("ERRO", "A data de devolução informada deve ser superior à data atual.");
            return false;
        }

        Status = StatusPedido.Entregue;
        DataHoraEntrega = DateTime.Now;

        // A data do cupom de extensão de prazo só vale enquanto não passou; depois disso, conta o período.
        var dataCupom = Cupom is { TipoDesconto: TipoDesconto.ExtensaoPrazo, DataDevolucao: DateTime data } && data.Date > DateTime.Now.Date
            ? data
            : (DateTime?)null;
        var dataFixa = dataDevolucao ?? dataCupom;

        foreach (var item in _items) {
            item.Status = StatusPedido.Entregue;
            item.DataDevolucao = dataFixa.HasValue
                ? FimDoDia(dataFixa.Value)
                : CalcularDataDevolucao(cache.GetQuantidadeDias(item.IdPeriodo));
            item.JogoCopia.Status = StatusJogo.Alugado;
            CongelarRepasse(item);
        }
        RegistrarAlteracao();
        return true;
    }

    /// <summary>
    /// Grava no item o dono da cópia e o percentual vigente (o da cópia, senão o padrão do
    /// parceiro). Depois disso, mudar o cadastro não altera o repasse deste item.
    /// Exige a cópia carregada com <see cref="JogoCopia.Parceiro"/> quando ela tem dono.
    /// </summary>
    private static void CongelarRepasse(ItemPedido item) {
        var copia = item.JogoCopia;
        item.IdParceiro = copia.IdParceiro;
        if (copia.IdParceiro is null) {
            item.PercentualParceiro = null;
            return;
        }
        var percentual = copia.PercentualParceiro ?? copia.Parceiro?.PercentualPadrao;
        if (percentual is null) {
            throw new InvalidOperationException($"A cópia #{copia.Id} tem parceiro, mas o parceiro não foi carregado para calcular o repasse.");
        }
        item.PercentualParceiro = percentual;
    }

    public bool Cancelar() {
        Clear();
        if (Status != StatusPedido.Pendente) {
            AddNotification("ERRO", $"Somente um pedido no status {StatusPedido.Pendente} pode ser cancelado.");
            return false;
        }
        Status = StatusPedido.Cancelado;
        foreach (var item in _items) {
            item.Status = StatusPedido.Cancelado;
            item.JogoCopia.Status = StatusJogo.Disponivel;
        }
        RegistrarAlteracao();
        return true;
    }

    /// <summary>
    /// Algum item ainda com o cliente passou da data de devolução. A data é gravada às 23:59:59
    /// do último dia, então o atraso começa à meia-noite seguinte.
    /// </summary>
    public bool EstaAtrasado(DateTime agora) =>
        _items.Any(item => item.Status == StatusPedido.Entregue && item.DataDevolucao < agora);

    public Pedido? Renovar(List<(int idItem, CategoriaPeriodoInfo periodo, DateTime? dataDevolucao)?> itensRenovar, ICategoriaPeriodoCache cache) {
        Clear();
        if (Status != StatusPedido.Entregue) {
            AddNotification("ERRO", "Para renovar, o pedido precisa estar entregue");
            return null;
        }

        var novoPedido = new Pedido(Cliente) {
            DataHora = DateTime.Now,
            Status = StatusPedido.Pendente,
            DataHoraEntrega = DateTime.Now,
            PedidoOriginal = this
        };

        var datasInformadas = new List<(ItemPedido novoItem, DateTime dataDevolucao)>();

        foreach (var item in _items) {
            var itemRenovar = itensRenovar.FirstOrDefault(i => i.HasValue && i.Value.idItem == item.Id);
            if (itemRenovar is not null && item.Status == StatusPedido.Entregue) {
                item.JogoCopia.Status = StatusJogo.Disponivel; // libera para AdicionarItem revalidar e reservar
                var novoItem = new ItemPedido() {
                    IdJogoCopia = item.IdJogoCopia,
                    JogoCopia = item.JogoCopia,
                    IdPeriodo = itemRenovar.Value.periodo.IdPeriodo,
                    Valor = itemRenovar.Value.periodo.Valor,
                    DataDevolucao = novoPedido.CalcularDataDevolucao(itemRenovar.Value.periodo.QuantidadeDias)
                };
                if (novoPedido.AdicionarItem(novoItem)) {
                    item.Status = StatusPedido.Devolvido; // fecha a perna antiga do item renovado
                    if (itemRenovar.Value.dataDevolucao.HasValue) {
                        datasInformadas.Add((novoItem, itemRenovar.Value.dataDevolucao.Value));
                    }
                }
            }
        }

        if (novoPedido.Items.Count == 0) {
            AddNotification("ERRO", "Nenhum item válido para renovação");
            return null;
        }

        novoPedido.CalcularTotal();
        novoPedido.Entregar(cache);

        // Sobrescreve, item a item, a data calculada por Entregar quando uma data explícita foi informada na renovação
        foreach (var (novoItem, dataDevolucao) in datasInformadas) {
            novoItem.DataDevolucao = dataDevolucao.Date.AddHours(23).AddMinutes(59).AddSeconds(59);
        }

        RecalcularStatus();
        RegistrarAlteracao();
        return novoPedido;
    }

    public bool Devolver(List<int>? idsItemsDevolvidos) {
        Clear();
        if (Status != StatusPedido.Entregue) {
            AddNotification("ERRO", "Não é possível devolver um pedido não entregue");
            return false;
        }
        var qtdeDevolvida = 0;
        foreach (var item in _items) {
            var deveDevolver = idsItemsDevolvidos is null || idsItemsDevolvidos.Count == 0 || idsItemsDevolvidos.Contains(item.Id);
            if (deveDevolver && item.Status == StatusPedido.Entregue) {
                item.Status = StatusPedido.Devolvido;
                item.JogoCopia.Status = StatusJogo.Disponivel;
                qtdeDevolvida++;
            }
        }
        if (qtdeDevolvida == 0) {
            AddNotification("ERRO", "Nenhum item foi devolvido");
            return false;
        }
        RecalcularStatus();
        RegistrarAlteracao();
        return true;
    }


    public void DefinirMetodos(string? metodoPagamento, string? metodoEntrega) {
        MetodoPagamento = metodoPagamento;
        MetodoEntrega = metodoEntrega;
        CalcularTotal();
        RegistrarAlteracao();
    }

    private void RegistrarAlteracao() {
        DataHoraAlteracao = DateTime.Now;
    }

    private void RecalcularStatus() {
        if (_items.Count == 0) {
            return;
        }
        if (_items.All(i => i.Status == StatusPedido.Cancelado)) {
            Status = StatusPedido.Cancelado;
            return;
        }
        var ativos = _items.Where(i => i.Status != StatusPedido.Cancelado);
        if (ativos.Any(i => i.Status == StatusPedido.Pendente)) {
            Status = StatusPedido.Pendente;
        } else if (ativos.Any(i => i.Status == StatusPedido.Entregue)) {
            Status = StatusPedido.Entregue;
        } else {
            Status = StatusPedido.Devolvido;
        }
    }

    public void AplicarCupom(int idCupom, decimal valorDesconto) {
        if (IdCupom != null) {
            AddNotification("PEDIDO", "Já existe um cupom aplicado a este pedido.");
            return;
        }
        IdCupom = idCupom;
        ValorDesconto = valorDesconto;
        CalcularTotal();
        RegistrarAlteracao();
    }

    /// <summary>
    /// Cupom de extensão de prazo: não dá desconto, troca o período de cada item ativo pelo menor da
    /// categoria (cobrando o valor dele) e fixa a devolução na data do cupom. Itens em que
    /// <paramref name="dataInformadaPeloAdmin"/> é verdadeiro mantêm a data atual: a do admin tem prioridade.
    /// </summary>
    public void AplicarCupomExtensaoPrazo(int idCupom, DateTime dataDevolucao, ICategoriaPeriodoCache cache, Func<ItemPedido, bool>? dataInformadaPeloAdmin = null) {
        if (IdCupom != null) {
            AddNotification("PEDIDO", "Já existe um cupom aplicado a este pedido.");
            return;
        }

        var ativos = _items.Where(i => i.Status is StatusPedido.Pendente or StatusPedido.Entregue).ToList();
        var menores = new List<(ItemPedido item, CategoriaPeriodoInfo periodo)>();
        foreach (var item in ativos) {
            int? idCategoria = item.JogoCopia?.Jogo?.IdCategoria;
            if (idCategoria is null && cache.TryGetPeriodo(item.IdPeriodo, out var atual) && atual is not null) {
                idCategoria = atual.IdCategoria;
            }
            var menor = idCategoria.HasValue ? cache.GetMenorPeriodo(idCategoria.Value) : null;
            if (menor is null) {
                AddNotification("PEDIDO", $"Não foi possível aplicar o cupom ao jogo {item.JogoCopia?.Jogo?.Nome ?? item.Id.ToString()}: categoria sem período cadastrado.");
                return;
            }
            menores.Add((item, menor));
        }

        foreach (var (item, periodo) in menores) {
            item.IdPeriodo = periodo.IdPeriodo;
            item.Valor = periodo.Valor;
            if (dataInformadaPeloAdmin?.Invoke(item) != true) {
                item.DataDevolucao = FimDoDia(dataDevolucao);
            }
        }
        AplicarCupom(idCupom, 0);
    }

    private static DateTime FimDoDia(DateTime data) => data.Date.AddHours(23).AddMinutes(59).AddSeconds(59);

    public void RemoverCupom() {
        IdCupom = null;
        ValorDesconto = 0;
        CalcularTotal();
        RegistrarAlteracao();
    }

    /// <summary>
    /// Define o desconto avulso do admin. Recusa valor negativo ou maior que o pedido já com o
    /// cupom descontado (itens + entrega - cupom). Zero tira o desconto.
    /// </summary>
    public bool DefinirDescontoManual(decimal valor) {
        Clear();
        var maximo = ValorAntesDoDescontoManual();
        if (valor < 0) {
            AddNotification("PEDIDO", "O desconto manual não pode ser negativo.");
        } else if (valor > maximo) {
            var ptBr = CultureInfo.GetCultureInfo("pt-BR");
            AddNotification("PEDIDO", $"O desconto manual ({valor.ToString("C2", ptBr)}) não pode ser maior que o valor do pedido ({maximo.ToString("C2", ptBr)}).");
        }
        if (!IsValid) {
            return false;
        }

        DescontoManual = Math.Round(valor, 2);
        CalcularTotal();
        RegistrarAlteracao();
        return true;
    }

    public const decimal TAXA_ENTREGA = 8.0m;

    private decimal ValorAntesDoDescontoManual() {
        decimal taxa = string.Equals(MetodoEntrega, "entrega", StringComparison.OrdinalIgnoreCase) ? TAXA_ENTREGA : 0;
        return Math.Max(0, _items.Sum(i => i.Valor) + taxa - ValorDesconto);
    }

    public void CalcularTotal() {
        _valorTotal = Math.Max(0, ValorAntesDoDescontoManual() - DescontoManual);
    }
}