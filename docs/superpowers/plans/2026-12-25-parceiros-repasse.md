# Parceiros e repasse — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cadastrar parceiros donos de cópias, congelar o repasse no item do pedido e mostrar o faturamento por parceiro (admin vê todos; parceiro vê só o seu).

**Architecture:** API .NET: entidade `Parceiro`, colunas de dono/percentual em `JogoCopia`, `ItemPedido` (congeladas na entrega) e vínculo em `Cliente`. Cálculo de rateio/repasse numa classe de domínio pura, usada por um use case de relatório com `Montar` testável. Portal Next.js: página de parceiros, campos na cópia e no cliente, seção no dashboard e página restrita do parceiro, compartilhando um componente.

**Tech Stack:** .NET 10, EF Core (MySQL), Flunt, xUnit; Next.js + react-hook-form/zod + shadcn/ui.

**Spec:** `docs/superpowers/specs/2026-12-25-parceiros-repasse-design.md` (repo proximoturnoapi)

**Repos:** API em `/home/user/proximoturnoapi`, portal em `/home/user/proximo-turno`, ambos no branch `claude/superpowers-plugin-ttonh4`.

## Global Constraints

- Percentual entre 0 e 100, até 2 casas decimais (`decimal(5,2)`).
- Taxa de entrega fica inteira com a loja; cupom + desconto manual rateados pelo valor dos itens não cancelados.
- Repasse = (valor − desconto do item) × percentual / 100, arredondado a 2 casas (`MidpointRounding.AwayFromZero`).
- Percentual e parceiro congelados no item na entrega; o relatório só lê o item.
- Período/status do relatório iguais ao faturamento atual: pedido Entregue ou Devolvido, filtrado por `DataHoraEntrega`, padrão últimos 30 dias.
- Parceiro nunca recebe nome/dados de cliente nem dados de outro parceiro.
- Só admin grava `Cliente.IdParceiro` (cadastro anônimo e edição do próprio perfil ignoram o campo).
- Textos de UI em português, seguindo as telas existentes. Use cases herdam `UseCaseBasico`, registrados `Scoped` em `Program.cs`; repositórios em `Infrastructure/Repositories`.

## Review Focus

1. Cliente editando o próprio perfil (PUT `/api/clientes/{id}`) ou se cadastrando anonimamente com `idParceiro` no corpo → campo ignorado (Task 5).
2. Renovação de pedido com cópia de parceiro → o item novo também congela parceiro/percentual (Task 3).
3. Desconto que não divide exato (R$ 10 em 3 itens iguais) → soma dos descontos dos itens = desconto total, sem centavo perdido (Task 2).
4. Desconto maior que a soma dos itens (absorve a taxa de entrega) → desconto do item limitado ao valor do item, líquido nunca negativo (Task 2).
5. Pedido com item cancelado → item cancelado fora do rateio e do relatório (Task 2 e Task 4).

---

## API (`/home/user/proximoturnoapi`)

### Task 1: Entidade Parceiro, colunas e CRUD

**Files:**
- Create: `Src/Infrastructure/Models/Parceiro.cs`, `Src/Infrastructure/Repositories/ParceiroRepository.cs`, `Src/Application/DTOs/ParceiroDTO.cs`, `Src/Application/UseCases/Parceiro/SalvarParceiro.cs`, `Src/Application/Controllers/ParceirosController.cs`, migração `Src/Migrations/<ts>_Parceiros.cs`
- Modify: `Src/Infrastructure/Models/JogoCopia.cs`, `Src/Infrastructure/Models/ItemPedido.cs`, `Src/Infrastructure/Models/Cliente.cs`, `Src/Infrastructure/Repositories/DatabaseContext.cs`, `Src/Program.cs`
- Test: `Tests/Domain/SalvarParceiroTests.cs`

**Interfaces:**
- Produces:
  - `Parceiro : BaseModel` (tabela `PARCEIRO`): `Nome` (`NOME`, max 100, obrigatório), `Telefone?` (`TELEFONE`, 15), `Email?` (`EMAIL`, 100), `ChavePix?` (`CHAVE_PIX`, 100), `PercentualPadrao` (`PERCENTUAL_PADRAO`, decimal(5,2)), `Ativo` (`ATIVO`, padrão true).
  - `JogoCopia`: `int? IdParceiro` (`ID_PARCEIRO`), `decimal? PercentualParceiro` (`PERCENTUAL_PARCEIRO`), navegação `Parceiro? Parceiro`.
  - `ItemPedido`: `int? IdParceiro` (`ID_PARCEIRO`), `decimal? PercentualParceiro` (`PERCENTUAL_PARCEIRO`), navegação `Parceiro? Parceiro`.
  - `Cliente`: `int? IdParceiro` (`ID_PARCEIRO`), navegação `Parceiro? Parceiro`.
  - FKs com `OnDelete(Restrict)`. `DbSet<Parceiro> Parceiros`.
  - `IParceiroRepository` (no padrão de `TagRepository`/`BaseRepository`): `Task<List<Parceiro>> GetAllAsync()`, `Task<Parceiro?> GetByIdAsync(int id)`, `Task<bool> ExistsAsync(int id)`, mais add/update/save do repositório base.
  - `ParceiroDTO` record: `Id`, `Nome`, `Telefone`, `Email`, `ChavePix`, `PercentualPadrao`, `Ativo`, com `FromModel`/`ToModel`.
  - `SalvarParceiro.ExecuteAsync(ParceiroDTO dto) -> Task<int>` (cria com `Id == 0`, atualiza caso contrário; devolve o id; 0 com notificação no erro; id inexistente = notificação "Parceiro não encontrado.").
  - `ParceirosController` `api/parceiros`, `[Authorize(Roles = Roles.Admin)]`: `GET` (lista por nome), `GET {id}`, `POST`, `PUT {id}`. Sem DELETE (desativa via `Ativo`).

- [ ] **Step 1: Testes de validação** em `SalvarParceiroTests` (repositório fake em memória, no estilo de `Tests/Fakes`):
  - `NomeVazio_Recusa` → retorna 0, `IsValid == false`.
  - `PercentualNegativo_Recusa` (−1) e `PercentualAcimaDe100_Recusa` (100.01) → 0.
  - `Percentual0e100_Aceita` → id > 0.
  - `AtualizarInexistente_Recusa` → mensagem "Parceiro não encontrado.".
- [ ] **Step 2:** `dotnet test Tests/Tests.csproj --filter SalvarParceiroTests` → falha de compilação/teste.
- [ ] **Step 3:** Implementar modelo, colunas, `DatabaseContext`, repositório, DTO, use case, controller; registrar no `Program.cs`.
- [ ] **Step 4:** Instalar a ferramenta se faltar (`dotnet tool install --global dotnet-ef`) e gerar `dotnet ef migrations add Parceiros --project Src/ProximoTurnoApi.csproj`. Conferir que a migração só cria `PARCEIRO` e as colunas/índices/FKs acima.
- [ ] **Step 5:** `dotnet build` e `dotnet test Tests/Tests.csproj` → tudo verde.
- [ ] **Step 6:** Commit "Cadastro de parceiros e colunas de dono/repasse".

### Task 2: Cálculo de rateio e repasse (domínio puro)

**Files:**
- Create: `Src/Domain/CalculadoraRepasse.cs`
- Test: `Tests/Domain/CalculadoraRepasseTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public readonly record struct ItemParaRepasse(int IdItem, decimal Valor, bool Cancelado, int? IdParceiro, decimal? Percentual);
  public readonly record struct RepasseItem(int IdItem, decimal Valor, decimal Desconto, decimal Liquido, int? IdParceiro, decimal? Percentual, decimal Repasse);
  public static class CalculadoraRepasse {
      // descontoTotal = ValorDesconto (cupom) + DescontoManual do pedido. Itens cancelados não aparecem no resultado.
      public static IReadOnlyList<RepasseItem> Calcular(IReadOnlyList<ItemParaRepasse> itens, decimal descontoTotal);
  }
  ```
- Regra de arredondamento: desconto efetivo = `min(descontoTotal, soma dos itens ativos)`. Cada item recebe `round(efetivo × valor / soma, 2)`, menos o último item ativo, que recebe o que sobra (assim a soma fecha). Item sem parceiro ou sem percentual tem `Repasse = 0`.

- [ ] **Step 1: Testes:**
  - `ExemploDoSpec`: itens (30, parceiro 1, 50%) e (20, loja), desconto 10 → item 1: Desconto 6, Liquido 24, Repasse 12; item 2: Desconto 4, Repasse 0.
  - `SemDesconto_RepasseSobreValorCheio`: (40, 30%), desconto 0 → Repasse 12.
  - `DivisaoNaoExata_SomaFecha`: três itens de 10, desconto 10 → descontos somam 10.00 e cada um ∈ {3.33, 3.34}.
  - `DescontoMaiorQueItens_LimitaAoValor`: item 20 (50%), desconto 28 (a taxa de entrega absorveu 8) → Desconto 20, Liquido 0, Repasse 0.
  - `ItemCancelado_ForaDoRateio`: (30, 50%), (20, cancelado), desconto 10 → resultado com só o item 1, Desconto 10, Repasse 10.
  - `ArredondaRepasse`: (33.33, 33.33%), desconto 0 → Repasse 11.11.
  - `SemItensAtivos_ListaVazia`.
- [ ] **Step 2:** rodar `--filter CalculadoraRepasseTests` → falha.
- [ ] **Step 3:** implementar.
- [ ] **Step 4:** rodar → passa.
- [ ] **Step 5:** Commit "Cálculo de rateio de desconto e repasse ao parceiro".

### Task 3: Dono e percentual nas cópias; congelar na entrega

**Files:**
- Modify: `Src/Application/DTOs/CopiaJogoDTO.cs`, `Src/Domain/StatusDoJogo.cs`, `Src/Application/UseCases/Jogo/JogoUseCaseBasico.cs` (e construtores de `CadastroJogo`/`AtualizarJogo` se precisarem do repositório), `Src/Domain/Pedido.cs`, `Src/Infrastructure/Repositories/PedidoRepository.cs`
- Test: `Tests/Domain/StatusCopiaParceiroTests.cs`, `Tests/Domain/PedidoRepasseCongeladoTests.cs`

**Interfaces:**
- Consumes: colunas da Task 1, `IParceiroRepository.ExistsAsync`.
- Produces:
  - `CopiaJogoDTO`: `int? IdParceiro`, `decimal? PercentualParceiro`, `string? NomeParceiro` (só leitura, preenchido no `FromModel` se `Parceiro` carregado).
  - `StatusDoJogo.CopiaDesejada(int Id, StatusJogo Status, int? IdParceiro = null, decimal? PercentualParceiro = null)`; `SincronizarCopias` grava `IdParceiro`/`PercentualParceiro` nas cópias existentes (qualquer status, inclusive Reservado/Alugado) e nas novas. Valida: percentual sem parceiro → "Informe o parceiro da cópia #X para definir o percentual."; percentual fora de 0–100 → "O percentual da cópia #X deve estar entre 0 e 100." (cópia nova: "da cópia nova").
  - `JogoUseCaseBasico`: antes de sincronizar, cada `IdParceiro` informado precisa existir → "Parceiro #N não encontrado.".
  - `Pedido.Entregar`: para cada item entregue, `item.IdParceiro = copia.IdParceiro; item.PercentualParceiro = copia.IdParceiro is null ? null : copia.PercentualParceiro ?? copia.Parceiro?.PercentualPadrao`. Renovar já passa por `Entregar`.
  - `PedidoRepository.GetByIdAsync`: `.ThenInclude(jc => jc.Parceiro)` nas cópias dos itens (e onde a renovação carrega o pedido, se for outro método).
  - Consulta do jogo para o admin inclui `Copias.Parceiro` para preencher `NomeParceiro`.

- [ ] **Step 1: Testes** `StatusCopiaParceiroTests`:
  - `CopiaExistente_RecebeParceiroEPercentual`.
  - `CopiaAlugada_PodeTrocarDono` (status Alugado mantido, dono trocado, sem erro).
  - `CopiaNova_ComParceiro`.
  - `PercentualSemParceiro_Recusa` e `Percentual101_Recusa` → erro e nenhuma cópia alterada.
  - `RemoverParceiro_LimpaPercentual` (IdParceiro null → percentual null).
- [ ] **Step 2: Testes** `PedidoRepasseCongeladoTests` (com `PedidoTestFactory`):
  - `Entregar_CongelaPercentualDaCopia` (copia 40% sobre padrão 50% → item 40).
  - `Entregar_SemPercentualNaCopia_UsaPadraoDoParceiro` (→ 50).
  - `Entregar_CopiaDaLoja_ItemSemParceiro`.
  - `MudarPercentualDepois_NaoAlteraItemEntregue`.
  - `Renovar_CongelaNoItemNovo` (item do pedido renovado tem IdParceiro/percentual).
- [ ] **Step 3:** rodar → falha.
- [ ] **Step 4:** implementar.
- [ ] **Step 5:** `dotnet test Tests/Tests.csproj` → tudo verde (inclui testes antigos de cópia/pedido).
- [ ] **Step 6:** Commit "Dono e percentual por cópia, congelados na entrega do pedido".

### Task 4: Relatório de repasse por parceiro

**Files:**
- Create: `Src/Application/UseCases/Relatorio/ObterRelatorioParceiros.cs`, `Src/Application/DTOs/Dashboard/RelatorioParceirosDTO.cs`
- Modify: `Src/Application/Controllers/RelatoriosController.cs`, `Src/Program.cs`
- Test: `Tests/Domain/ObterRelatorioParceirosTests.cs`

**Interfaces:**
- Consumes: `CalculadoraRepasse.Calcular`.
- Produces:
  ```csharp
  public record ResumoParceiroDTO(int IdParceiro, string NomeParceiro, int QuantidadeItens, decimal ValorBruto, decimal Desconto, decimal ValorLiquido, decimal Repasse);
  public record ItemRepasseDTO(int IdPedido, DateTime DataEntrega, int IdParceiro, string NomeParceiro, string NomeJogo, decimal Valor, decimal Desconto, decimal ValorLiquido, decimal Percentual, decimal Repasse);
  public record RelatorioParceirosDTO(decimal TotalBruto, decimal TotalDesconto, decimal TotalRepasse, List<ResumoParceiroDTO> Parceiros, List<ItemRepasseDTO> Itens);

  // Entrada já carregada, para testar sem banco.
  public record PedidoRepasse(int IdPedido, DateTime DataEntrega, decimal DescontoTotal, List<ItemPedidoRepasse> Itens);
  public record ItemPedidoRepasse(int IdItem, string NomeJogo, decimal Valor, bool Cancelado, int? IdParceiro, string? NomeParceiro, decimal? Percentual);

  public class ObterRelatorioParceiros(DatabaseContext db) : UseCaseBasico {
      public Task<RelatorioParceirosDTO> ExecuteAsync(DateOnly? dataInicial, DateOnly? dataFinal, int? idParceiro);
      public static RelatorioParceirosDTO Montar(IEnumerable<PedidoRepasse> pedidos, int? idParceiro);
  }
  ```
  - `ExecuteAsync` busca pedidos Entregue/Devolvido no período, com pelo menos um item com `IdParceiro` (igual a `idParceiro` quando informado), projetando todos os itens do pedido (o rateio precisa deles). `DescontoTotal = ValorDesconto + DescontoManual`. Item cancelado = `StatusPedido.Cancelado`.
  - `Montar`: calcula por pedido, descarta itens sem parceiro (e de outro parceiro quando filtrado), agrupa resumo ordenado por `Repasse` desc; itens ordenados por data desc. O DTO não tem campo de cliente.
  - Endpoint `GET api/relatorios/parceiros?data_inicial&data_final&id_parceiro`. Como o controller é `[Authorize(Roles = Admin)]` no nível da classe, criar `RepassesController` (`[Route("api/relatorios/parceiros")]`, `[Authorize]`) com `UserManager<Usuario>` e `IClienteRepository`: admin → usa `id_parceiro` opcional; não admin → `IdParceiro` do cliente com o e-mail do usuário (adicionar `Task<int?> GetIdParceiroByEmailAsync(string email)` em `IClienteRepository`); null → `Forbid()`; o `id_parceiro` da query é ignorado.

- [ ] **Step 1: Testes** de `Montar`:
  - `ResumoPorParceiro_SomaItens` (dois pedidos do parceiro 1, um do parceiro 2 → resumos e totais corretos).
  - `PedidoMisto_RateiaComItensDaLojaMasSoMostraParceiro` (exemplo do spec → item do parceiro com Desconto 6, Repasse 12; item da loja fora de `Itens`).
  - `FiltroParceiro_ExcluiOutros` (idParceiro 1 → nada do 2 em resumo e itens).
  - `ItemCancelado_ForaDoRelatorio`.
  - `SemPedidos_Zerado`.
- [ ] **Step 2:** rodar → falha. **Step 3:** implementar use case, DTOs, controller, registro. **Step 4:** rodar tudo → verde; `dotnet build` sem warnings novos.
- [ ] **Step 5:** Commit "Relatório de repasse por parceiro, restrito ao próprio parceiro".

### Task 5: Vínculo cliente ↔ parceiro e usuário logado

**Files:**
- Modify: `Src/Application/DTOs/ClienteDTO.cs`, `Src/Application/DTOs/UsuarioDTO.cs`, `Src/Application/UseCases/Cliente/CadastroCliente.cs`, `Src/Application/UseCases/Cliente/AtualizarCliente.cs`, `Src/Application/Controllers/ClientesController.cs`, `Src/Application/Controllers/UsuarioController.cs`, `Src/Infrastructure/Repositories/ClienteRepository.cs`
- Test: `Tests/Domain/ClienteParceiroTests.cs`

**Interfaces:**
- Produces:
  - `ClienteDTO.IdParceiro` (`int?`), lido/escrito por `FromModel`/`ToModel`; a listagem de clientes do admin devolve também.
  - `CadastroCliente.ExecuteAsync(ClienteDTO dto, bool enviarEmailAtivacao = true, bool podeDefinirParceiro = false)`: sem permissão grava `IdParceiro = null`; com permissão valida que o parceiro existe.
  - `AtualizarCliente.ExecuteAsync(ClienteDTO dto, bool podeAlterarParceiro = false)`: sem permissão mantém o valor gravado.
  - Controller passa `User.IsInRole(Roles.Admin)` nos dois.
  - `UsuarioDTO.IdParceiro` (`int?`), preenchido em `GET api/usuario/logado` via `GetIdParceiroByEmailAsync`.

- [ ] **Step 1: Testes:** `Cadastro_SemPermissao_IgnoraParceiro`, `Cadastro_Admin_GravaParceiro`, `Cadastro_ParceiroInexistente_Recusa`, `Atualizar_SemPermissao_MantemParceiro` (gravado 1, dto 2 → continua 1), `Atualizar_Admin_TrocaEDesvincula` (2, depois null).
- [ ] **Step 2:** rodar → falha. **Step 3:** implementar. **Step 4:** `dotnet test` tudo verde.
- [ ] **Step 5:** Commit "Vincular cliente a parceiro (só admin) e expor no usuário logado".
- [ ] **Step 6:** Push do branch da API.

## Portal (`/home/user/proximo-turno`)

Sem suíte de testes no portal: cada task verifica com `npx tsc --noEmit`, `npm run lint` e, na Task 9, `npm run build` + checagem com Playwright contra a API rodando localmente (MySQL via docker-compose se disponível; senão, mock da rota).

### Task 6: Camada de API e página de parceiros

**Files:**
- Create: `app/api/parceiros/route.ts` (GET, POST), `app/api/parceiros/[id]/route.ts` (GET, PUT), `app/admin/parceiros/page.tsx`
- Modify: `lib/api-service.ts`, `components/sidebar-nav.tsx`

**Interfaces:**
- Produces em `lib/api-service.ts`: `interface Parceiro { id; nome; telefone?; email?; chavePix?; percentualPadrao: number; ativo: boolean }`; métodos `getParceiros(): Promise<Parceiro[]>`, `salvarParceiro(p: Parceiro): Promise<number>` (POST se `id === 0`, senão PUT).
- Rotas copiam o padrão de `app/api/tags` (proxy com `getBaseHeaders`/`handleApiError`).
- Página: segue `app/admin/tags/page.tsx` (tabela + dialog de edição), colunas Nome, Telefone, PIX, % padrão, Ativo; envolta em `AdminGuard`. Validação zod: nome obrigatório, percentual 0–100.
- Sidebar admin: item "Parceiros" → `/admin/parceiros`.

- [ ] **Step 1:** implementar. **Step 2:** `npx tsc --noEmit` e `npm run lint` sem erros novos. **Step 3:** Commit "Página de parceiros no admin".

### Task 7: Dono e percentual na cópia (formulário de jogo)

**Files:** Modify: `components/admin/game-form.tsx`, `lib/api-service.ts` (tipo da cópia)

**Interfaces:**
- Consumes: `getParceiros`.
- Tipo da cópia ganha `idParceiro?: number | null`, `percentualParceiro?: number | null`, `nomeParceiro?: string | null`. Schema zod de `copias` idem (percentual 0–100, só com parceiro). O submit envia os dois campos (linha que hoje monta `{ id, status }`).
- Em cada linha de cópia: Select "Dono" com "Loja" (null) + parceiros ativos (e o atual, mesmo se inativo); Input numérico "% repasse" habilitado só com parceiro, placeholder com o `% padrão` do parceiro. Trocar para "Loja" limpa o percentual.

- [ ] **Step 1:** implementar. **Step 2:** tsc + lint. **Step 3:** Commit "Dono e percentual de repasse por cópia no cadastro do jogo".

### Task 8: Vínculo de parceiro no cadastro de cliente

**Files:** Modify: `components/client-form.tsx`, `app/admin/clientes/page.tsx`, `lib/api-service.ts`, `lib/auth-context.tsx`

**Interfaces:**
- `Cliente` (tipo do portal) ganha `idParceiro?: number | null`; o `Usuario` do auth-context ganha `idParceiro?: number | null`.
- `client-form.tsx`: quando `isAdmin`, Select "Parceiro vinculado" (Nenhum + parceiros); fora do admin o campo não aparece nem é enviado.
- Lista de clientes do admin: badge "Parceiro" quando `idParceiro`.

- [ ] **Step 1:** implementar. **Step 2:** tsc + lint. **Step 3:** Commit "Vincular cliente a parceiro no cadastro".

### Task 9: Faturamento por parceiro (admin e parceiro)

**Files:**
- Create: `app/api/relatorios/parceiros/route.ts`, `components/relatorio-parceiros.tsx`, `app/parceiro/faturamento/page.tsx`
- Modify: `app/admin/dashboard/page.tsx`, `components/sidebar-nav.tsx`, `lib/api-service.ts`

**Interfaces:**
- `lib/api-service.ts`: tipos espelhando `RelatorioParceirosDTO` (camelCase) e `getRelatorioParceiros(filtros: { dataInicial?: string; dataFinal?: string; idParceiro?: number }): Promise<RelatorioParceiros | null>`.
- `components/relatorio-parceiros.tsx`: `RelatorioParceiros({ dataInicial, dataFinal, modo }: { dataInicial: string; dataFinal: string; modo: "admin" | "parceiro" })`. Busca o relatório; mostra cards (Bruto, Descontos, A repassar) e, no admin, a tabela de resumo por parceiro (linha clicável filtra a tabela de itens); a tabela de itens tem Data, Pedido, Jogo, Valor, Desconto, Líquido, %, Repasse. Valores em `pt-BR` BRL como no dashboard.
- Dashboard admin: nova seção "Repasse a parceiros" abaixo das existentes, usando o mesmo período do dashboard.
- `app/parceiro/faturamento/page.tsx`: filtros de data (padrão: últimos 30 dias, como o dashboard) + `RelatorioParceiros modo="parceiro"`; guarda: logado e `usuario.idParceiro` (senão redireciona para `/`).
- Sidebar: item "Meu faturamento" → `/parceiro/faturamento` quando `usuario.idParceiro` e não admin.

- [ ] **Step 1:** implementar. **Step 2:** tsc + lint + `npm run build`.
- [ ] **Step 3:** Verificação ponta a ponta (API local + portal): criar parceiro, marcar cópia, fazer e entregar um pedido com desconto, conferir valores no dashboard; logar como cliente vinculado e conferir que só vê os itens dele e nenhum nome de cliente. Screenshot de cada tela com Playwright.
- [ ] **Step 4:** Commit "Faturamento por parceiro no dashboard e tela do parceiro"; push do branch do portal.
