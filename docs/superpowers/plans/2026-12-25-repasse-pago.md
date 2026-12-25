# Marcar repasse como pago — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** O admin marca em lote os repasses pendentes de um parceiro como pagos (gravando data e valor no item do pedido) e pode desfazer item a item; o relatório separa pendente de já repassado.

**Architecture:** Dois campos novos em `PEDIDO_ITEM`. O relatório (`ObterRelatorioParceiros.Montar`) passa a ler esses campos e dividir os totais. A marcação recebe o relatório já calculado (pelo controller) e grava via um repositório novo, para ser testável sem banco. O portal ganha colunas, botão de marcar e ação de desfazer no componente de relatório já existente.

**Tech Stack:** .NET 10, EF Core MySQL, Flunt, xUnit; Next.js 16, shadcn/ui.

**Spec:** `docs/superpowers/specs/2026-12-25-repasse-pago-design.md`

## Global Constraints

- Colunas: `DATA_REPASSE` (datetime, nulo) e `VALOR_REPASSADO` (decimal(10,2), nulo) em `PEDIDO_ITEM`.
- Pendente = item listado no relatório (não cancelado, com parceiro, pedido entregue no período) com `DataRepasse == null`.
- Data gravada: `DateTime.Now` (mesma convenção de `Pedido.Entregar`).
- Itens com repasse calculado 0 também são marcados.
- Marcar e desfazer: só `Roles.Admin`. O GET continua com a regra de `AcessoRepasse`.
- Mensagens (exatas):
  - "Nenhum repasse pendente para este parceiro no período."
  - "Os valores mudaram desde a confirmação. Atualize a tela e confira de novo."
  - "Item não encontrado."
  - "Este item não está marcado como repassado."
- Nada é recalculado automaticamente quando pago ≠ calculado; a tela só avisa.
- Commits terminam com as linhas de atribuição da sessão.

## Review Focus

1. Duplo clique / duas abas marcando o mesmo parceiro → a segunda chamada não grava nada nem duplica (recusa com "Os valores mudaram…" ou "Nenhum repasse pendente…").
2. Desconto do pedido alterado depois de marcado → o item continua mostrando o valor pago em "Já repassado"; o calculado aparece à parte e a tela avisa a diferença.
3. Admin marca com um período/parceiro e o servidor encontra soma diferente da confirmada (pedido entregue entre o carregar da tela e o clique) → recusa, nada gravado.
4. Parceiro tenta POST/DELETE → 403.
5. Desfazer item que pertence a pedido de outro período ou já desfeito → recusa com mensagem, sem erro 500.

---

### Task 1: Campos no item e relatório dividido em pendente / já repassado

**Files:**
- Modify: `Src/Infrastructure/Models/ItemPedido.cs`
- Create: migração `RepassePago` em `Src/Migrations/` (via `dotnet ef migrations add RepassePago --project Src/ProximoTurnoApi.csproj`)
- Modify: `Src/Application/UseCases/Relatorio/ObterRelatorioParceiros.cs`
- Modify: `Src/Application/DTOs/Dashboard/RelatorioParceirosDTO.cs`
- Test: `Tests/Domain/ObterRelatorioParceirosTests.cs`

**Interfaces:**
- Produces:
  - `ItemPedido.DataRepasse : DateTime?` (`[Column("DATA_REPASSE")]`), `ItemPedido.ValorRepassado : decimal?` (`[Column("VALOR_REPASSADO", TypeName = "decimal(10,2)")]`).
  - `ItemPedidoRepasse(..., decimal? Percentual, DateTime? DataRepasse = null, decimal? ValorRepassado = null)` (novos parâmetros no fim, com default, para os testes existentes compilarem).
  - `ItemRepasseDTO(..., decimal Repasse, int IdItem, DateTime? DataRepasse, decimal? ValorRepassado)` (novos no fim).
  - `ResumoParceiroDTO(..., decimal Repasse, decimal Repassado, decimal Pendente)`.
  - `RelatorioParceirosDTO(decimal TotalBruto, decimal TotalDesconto, decimal TotalRepasse, decimal TotalRepassado, decimal TotalPendente, List<ResumoParceiroDTO> Parceiros, List<ItemRepasseDTO> Itens)`.
  - Regras: `Repasse` continua sendo o calculado. `Repassado` = soma de `ValorRepassado` dos itens com `DataRepasse`. `Pendente` = soma de `Repasse` dos itens sem `DataRepasse`.

- [ ] **Step 1: Write the failing tests** em `ObterRelatorioParceirosTests`:

```csharp
[Fact]
public void ItemRepassado_SomaEmRepassadoComValorPago_PendenteSoOsOutros() {
    var pago = new DateTime(2026, 12, 20);
    var r = ObterRelatorioParceiros.Montar([
        Pedido(1, Dia1, 0m, Item(1, 30m, 1, 50m) with { DataRepasse = pago, ValorRepassado = 15m }),
        Pedido(2, Dia2, 0m, Item(2, 20m, 1, 50m)),
    ], null);

    var ana = r.Parceiros.Single();
    Assert.Equal(25m, ana.Repasse);
    Assert.Equal(15m, ana.Repassado);
    Assert.Equal(10m, ana.Pendente);
    Assert.Equal(15m, r.TotalRepassado);
    Assert.Equal(10m, r.TotalPendente);
    var item1 = r.Itens.Single(i => i.IdItem == 1);
    Assert.Equal(pago, item1.DataRepasse);
    Assert.Equal(15m, item1.ValorRepassado);
    Assert.Null(r.Itens.Single(i => i.IdItem == 2).DataRepasse);
}

[Fact]
public void DescontoMudouDepoisDePago_RepassadoMantemValorPago() {
    // Pago 15 quando não havia desconto; hoje o pedido tem R$ 10 de desconto (calculado 10).
    var r = ObterRelatorioParceiros.Montar([
        Pedido(1, Dia1, 10m, Item(1, 30m, 1, 50m) with { DataRepasse = Dia2, ValorRepassado = 15m }),
    ], null);

    var item = Assert.Single(r.Itens);
    Assert.Equal(10m, item.Repasse);
    Assert.Equal(15m, item.ValorRepassado);
    Assert.Equal(15m, r.TotalRepassado);
    Assert.Equal(0m, r.TotalPendente);
}
```

- [ ] **Step 2: Run** `dotnet test Tests/Tests.csproj --filter ObterRelatorioParceirosTests` — Expected: build error (`DataRepasse` não existe).

- [ ] **Step 3: Implement**: adicionar os campos no modelo; gerar a migração `RepassePago` (conferir que só adiciona as duas colunas); projetar `i.DataRepasse` e `i.ValorRepassado` na query de `ExecuteAsync`; preencher os novos campos em `Montar`.

- [ ] **Step 4: Run** o filtro acima — Expected: PASS. Depois `dotnet test Tests/Tests.csproj` — Expected: tudo verde.

- [ ] **Step 5: Commit** — "Repasse: data e valor pago no item; relatório separa pendente".

---

### Task 2: Marcar pendentes e desfazer (use cases, repositório, endpoints)

**Files:**
- Create: `Src/Infrastructure/Repositories/RepasseRepository.cs`
- Create: `Src/Application/UseCases/Relatorio/MarcarRepasse.cs`
- Create: `Src/Application/UseCases/Relatorio/DesfazerRepasse.cs`
- Create: `Src/Application/DTOs/Dashboard/MarcarRepasseDTO.cs`
- Modify: `Src/Application/Controllers/RepassesController.cs`, `Src/Program.cs`
- Create: `Tests/Fakes/RepasseFakes.cs` (`FakeRepasseRepository`)
- Test: `Tests/Domain/MarcarRepasseTests.cs`

**Interfaces:**
- Consumes: `RelatorioParceirosDTO`/`ItemRepasseDTO` da Task 1.
- Produces:
  - `IRepasseRepository`:
    - `Task<int> MarcarRepassadosAsync(IReadOnlyDictionary<int, decimal> valorPorItem, DateTime data)`: carrega com tracking os itens com `Id` na chave **e `DataRepasse == null`**; se a quantidade não bater com `valorPorItem.Count`, não grava nada e retorna 0; senão grava data e valor e retorna a quantidade.
    - `Task<ItemPedido?> GetItemAsync(int idItem)` (com tracking), `Task SaveAsync()`.
  - `MarcarRepasse(IRepasseRepository, ILogger<MarcarRepasse>) : UseCaseBasico` com `Task<int> ExecuteAsync(RelatorioParceirosDTO relatorio, int idParceiro, decimal valorEsperado)`: pendentes = `relatorio.Itens` do parceiro com `DataRepasse == null`. Nenhum → mensagem "Nenhum repasse pendente…". Soma de `Repasse` ≠ `valorEsperado` ou repositório retorna 0 → "Os valores mudaram…". Sucesso → quantidade marcada. Notificações `BadRequest`.
  - `DesfazerRepasse(IRepasseRepository, ILogger<DesfazerRepasse>) : UseCaseBasico` com `Task<bool> ExecuteAsync(int idItem)`: item nulo → "Item não encontrado."; `DataRepasse == null` → "Este item não está marcado como repassado."; senão limpa os dois campos e salva.
  - `MarcarRepasseDTO(int IdParceiro, DateOnly? DataInicial, DateOnly? DataFinal, decimal ValorEsperado)`.
  - Endpoints em `RepassesController`, ambos `[Authorize(Roles = Roles.Admin)]`:
    - `POST api/relatorios/parceiros/repasses` (corpo `MarcarRepasseDTO`): chama `ObterRelatorioParceiros.ExecuteAsync(dto.DataInicial, dto.DataFinal, dto.IdParceiro)` e passa o resultado para `MarcarRepasse`. Retorna `{ quantidade }` com a mensagem "Repasse marcado como pago."
    - `DELETE api/relatorios/parceiros/repasses/{idItem:int}`: mensagem "Repasse desfeito."
  - Registrar `IRepasseRepository`, `MarcarRepasse` e `DesfazerRepasse` como `Scoped` em `Program.cs`.

- [ ] **Step 1: Write the failing tests** (`MarcarRepasseTests`; monte o relatório com `ObterRelatorioParceiros.Montar` como nos testes da Task 1):
  - `Marcar_GravaSoPendentesDoParceiro_ComValorCalculado`: pendentes de Ana (repasses 15 e 10), um item de Ana já pago e um de Bia → `ExecuteAsync(r, 1, 25m)` retorna 2. O fake recebeu exatamente `{item1: 15, item2: 10}`, com a data de hoje.
  - `Marcar_IncluiItemComRepasseZero`: item de Ana com percentual 0 → é marcado com valor 0.
  - `Marcar_ValorEsperadoDiferente_NaoGrava`: `valorEsperado = 20m` → retorna 0, mensagem "Os valores mudaram…", o fake não foi chamado.
  - `Marcar_SemPendentes_Recusa`: todos os itens já pagos → retorna 0, mensagem "Nenhum repasse pendente…".
  - `Marcar_RepositorioNaoMarcouTodos_Recusa`: o fake retorna 0 (simula outra aba) → mensagem "Os valores mudaram…".
  - `Desfazer_LimpaDataEValor`, `Desfazer_ItemInexistente_Recusa`, `Desfazer_ItemNaoRepassado_Recusa` (mensagens exatas das Global Constraints).

- [ ] **Step 2: Run** `dotnet test Tests/Tests.csproj --filter MarcarRepasseTests` — Expected: build error (os tipos não existem).

- [ ] **Step 3: Implement** o repositório, os use cases, o DTO, os endpoints e os registros.

- [ ] **Step 4: Run** o filtro — Expected: PASS. Depois a suíte inteira — Expected: verde. `dotnet build` sem erros.

- [ ] **Step 5: Commit** — "Repasse: marcar pendentes como pagos e desfazer".

---

### Task 3: Portal — totais, situação, marcar e desfazer

**Files:**
- Modify: `lib/api-service.ts`
- Create: `app/api/relatorios/parceiros/repasses/route.ts` (POST), `app/api/relatorios/parceiros/repasses/[idItem]/route.ts` (DELETE). Mesmo padrão de `app/api/parceiros/[id]/route.ts`.
- Modify: `components/relatorio-parceiros.tsx`

**Interfaces:**
- Consumes: JSON da Task 1/2 (camelCase): `totalRepassado`, `totalPendente`, `repassado`, `pendente`, `idItem`, `dataRepasse`, `valorRepassado`.
- Produces em `api-service.ts`:
  - os campos acima nos tipos `RelatorioParceiros`, `ResumoParceiro` e `ItemRepasse`;
  - `marcarRepasse(dados: { idParceiro: number; dataInicial?: string; dataFinal?: string; valorEsperado: number }): Promise<number>`;
  - `desfazerRepasse(idItem: number): Promise<void>`.

- [ ] **Step 1: Implement** os tipos, as funções e as rotas proxy.
- [ ] **Step 2: Implement** no componente:
  - **Cartões:** "Repasse" vira "A repassar" (`totalPendente`) e entra o cartão "Já repassado" (`totalRepassado`).
  - **Resumo:** colunas "Já repassado" e "Pendente".
  - **Botão:** em modo admin, com parceiro selecionado e pendente > 0, botão "Marcar pendentes como repassados". Ele abre um `AlertDialog` com "Marcar R$ X como repassado para <Nome>?" e chama `marcarRepasse` com o `pendente` do resumo. Depois recarrega o relatório e mostra um toast com a mensagem da API (sucesso ou erro).
  - **Tabela:** coluna "Situação" com o badge "Pendente" ou "Repassado em dd/mm". Quando `valorRepassado !== repasse`, mostra o texto "Pago R$ Y (calculado hoje R$ X)". Em modo admin, itens repassados ganham a ação "Desfazer" (confirmação, `desfazerRepasse`, recarregar).
  - O modo parceiro vê cartões, colunas e situação, sem botão nem ação.
- [ ] **Step 3: Verify**: `npx tsc --noEmit` exit 0; `npm run lint` com 0 erros; `npm run build` exit 0.
- [ ] **Step 4: Commit** — "Repasse: marcar como pago e desfazer no relatório".

---

### Task 4: Verificação ponta a ponta

- [ ] Banco MySQL temporário com a migração aplicada, API e portal rodando. Entregar um pedido com item de parceiro e confirmar:
  - marcar pelo endpoint grava data e valor;
  - repetir a mesma chamada recusa ("Nenhum repasse pendente…");
  - um `valorEsperado` errado recusa;
  - desfazer volta para pendente;
  - um parceiro recebe 403 no POST e no DELETE.
- [ ] Capturas de tela (Playwright) do dashboard com um parceiro selecionado, do diálogo de confirmação e da tela do parceiro com a coluna Situação.
- [ ] Encerrar só os processos e contêineres que eu subi.
