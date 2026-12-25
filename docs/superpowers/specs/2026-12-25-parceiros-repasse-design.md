# Parceiros e repasse no faturamento — design

## Intenção

Parceiros deixam jogos na loja para aluguel (modelo marketplace). A loja precisa saber, com segurança,
quanto repassar a cada parceiro, e o parceiro precisa conferir isso sozinho, vendo só o que é dele.

## Objetivos

- Cadastro de parceiros (admin): nome, contato (telefone/e-mail), chave PIX, percentual padrão de repasse.
- Dono por **cópia** do jogo: na tela de cadastro do jogo, cada cópia tem "Parceiro (dono)" opcional e
  "Percentual" opcional (vazio = usa o padrão do parceiro). Cópia sem parceiro = da loja.
  Decisão do usuário: a loja e um parceiro podem ter cópias do mesmo jogo.
- Cadastro de cliente (admin): campo opcional "Vincular ao parceiro". O login desse cliente passa a ser de parceiro.
- Faturamento (admin): quadro por parceiro com bruto, desconto absorvido e valor a repassar; detalhe por item.
- Faturamento (parceiro): a mesma tela, só com itens de cópias dele: data, pedido, jogo, valor, desconto, repasse.
  Sem nome nem dados do cliente (LGPD).

## Não-objetivos

- Controlar pagamento dos repasses (marcar como pago, extrato de pagamentos).
- Parceiro editar jogos, cópias ou o próprio cadastro.

## Anti-objetivos

- Repasses passados mudarem porque o percentual do parceiro/cópia foi alterado depois.
- Parceiro ver qualquer dado de outro parceiro, da loja ou de clientes.

## Regras de cálculo

- **Percentual congelado no item:** ao entregar o pedido (inclusive renovação, que entrega na criação), cada item
  grava o parceiro dono e o percentual vigente (da cópia, senão o padrão do parceiro). Itens já entregues antes
  da funcionalidade ficam sem parceiro (são da loja). O relatório usa só o que está gravado no item.
- **Taxa de entrega** fica inteira com a loja.
- **Cupom + desconto manual** são rateados entre os itens do pedido na proporção do valor de cada item.
  Base do rateio: itens não cancelados. Desconto do item = (cupom + manual) × valor do item / soma dos itens,
  limitado ao valor do item. Se os descontos passarem da soma dos itens (absorvendo a taxa), o excedente fica com a loja.
- **Repasse** = (valor do item − desconto do item) × percentual / 100, arredondado em 2 casas.
- **Cupom de extensão de prazo** não tem desconto: muda o valor do item, que entra direto no cálculo.
- Exemplo: itens R$ 30 (parceiro, 50%) e R$ 20 (loja), desconto R$ 10 → item do parceiro absorve R$ 6,
  líquido R$ 24, repasse R$ 12.
- Período e status considerados: os mesmos do faturamento atual (pedido Entregue/Devolvido, por data de entrega).

## Abordagens consideradas

1. **Dono na cópia, percentual congelado no item do pedido (escolhida).** Histórico estável e suporta loja e
   parceiro com o mesmo jogo.
2. Dono no jogo: mais simples, mas não suporta cópias de donos diferentes (descartada pelo usuário).
3. Calcular sempre pelo cadastro atual, sem congelar: menos colunas, mas repasses antigos mudariam ao editar o
   percentual (viola anti-objetivo).

## Partes decididas do como

- API (.NET): entidade `Parceiro` (tabela PARCEIRO); `JogoCopia` ganha `ID_PARCEIRO` e `PERCENTUAL_PARCEIRO`
  (opcionais); `ItemPedido` ganha `ID_PARCEIRO` e `PERCENTUAL_PARCEIRO` (congelados); `Cliente` ganha
  `ID_PARCEIRO` (vínculo do login). Migração EF.
- Sem role nova (decisão do plano: evita manter role e vínculo sincronizados). O usuário é parceiro quando o
  cliente do seu e-mail tem `ID_PARCEIRO`; `/api/usuario/logado` passa a devolver `IdParceiro`. O endpoint do
  relatório de parceiros exige login: Admin vê todos (ou filtra), parceiro vê só o seu (filtro imposto no
  servidor), qualquer outro recebe 403. Só o admin pode gravar o vínculo cliente↔parceiro.
- Portal (Next.js): página admin de parceiros, campos na cópia do formulário de jogo, campo no cadastro de
  cliente, nova seção no dashboard de faturamento; o parceiro acessa uma versão restrita.

## Deixado para o construtor

- Layout exato das telas, seguindo o padrão das existentes.
- Validações de percentual (0–100) e mensagens.
