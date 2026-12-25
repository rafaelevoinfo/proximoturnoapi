# Marcar repasse como pago — design (curto)

## Intenção
O admin fecha o pagamento de cada parceiro sem pagar nada em dobro; o parceiro vê o que já recebeu e o que está pendente.

## Metas
- Admin marca em lote os itens pendentes de um parceiro (no período filtrado) como repassados, após confirmar o valor total.
- Admin desfaz a marcação item a item (corrigir engano).
- Relatório mostra, por parceiro e no total: a repassar (pendente) e já repassado; cada item mostra "Pendente" ou "Repassado em dd/mm".
- Parceiro vê a situação e os totais, sem poder marcar nem desfazer.

## Não-metas
Comprovante, observação, registro de quem marcou, pagamento parcial de um item.

## Anti-meta
O valor pago mudar sozinho depois de marcado (ex.: alguém altera o desconto do pedido entregue — hoje não há trava para isso).

## Abordagens
1. **No item do pedido: data e valor pago (escolhida).** `PEDIDO_ITEM` ganha `DATA_REPASSE` (datetime, nulo) e `VALOR_REPASSADO` (decimal 10,2, nulo). Simples, é onde o usuário pensou, e o valor gravado protege contra mudanças posteriores no pedido.
2. Só uma flag/data no item: não guarda o que foi pago; se o desconto mudar, o relatório passa a mostrar um valor pago que nunca foi pago.
3. Tabela de "pagamentos" agrupando itens: permite comprovante e histórico, mas é mais do que foi pedido (não-metas).

## Regras
- **Pendente** = item não cancelado, com parceiro congelado, de pedido entregue no período, sem `DATA_REPASSE`.
- **Marcar** (admin): `POST api/relatorios/parceiros/repasses` com `id_parceiro`, `data_inicial`, `data_final` e o `valor_esperado` mostrado na confirmação. O servidor recalcula os pendentes; se a soma for diferente do esperado, recusa ("Os valores mudaram, atualize a tela") — evita marcar algo diferente do que o admin confirmou. Grava data atual e o repasse calculado de cada item. Itens com repasse calculado 0 também são marcados (não ficam pendentes para sempre). Nada pendente → recusa com mensagem.
- **Desfazer** (admin): `DELETE api/relatorios/parceiros/repasses/{idItem}` limpa data e valor. Item não repassado → recusa.
- **Relatório**: item repassado usa `VALOR_REPASSADO` nos totais de "já repassado"; o repasse calculado continua no item. Se diferir do pago, o item traz os dois e a tela avisa a diferença; nada é refeito automaticamente.
- Totais "Repasse" existentes passam a se dividir em `TotalPendente` e `TotalRepassado` (no resumo por parceiro e no geral).
- Parceiro usa o mesmo GET (acesso já resolvido por `AcessoRepasse`); POST/DELETE são só `Admin`.

## Tela (portal, componente do relatório de parceiros)
- Cartões: "A repassar" (pendente) e "Já repassado".
- Resumo por parceiro: colunas "Já repassado" e "Pendente".
- Com um parceiro selecionado (modo admin) e pendente > 0: botão "Marcar pendentes como repassados" → diálogo "Marcar R$ X como repassado para <Nome>?" → chama o POST com o valor esperado.
- Tabela de itens: coluna "Situação" (badge "Pendente" / "Repassado em dd/mm"); no admin, ação "Desfazer" em itens repassados, com confirmação; aviso quando pago ≠ calculado.

## Deixado ao implementador
Nomes de classes/métodos, onde fica a lógica de marcação (use case novo seguindo `UseCaseBasico`), estrutura dos testes.
