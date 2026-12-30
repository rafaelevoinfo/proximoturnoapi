using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.AI;
using Microsoft.AspNetCore.DataProtection;
using ProximoTurnoApi.Application.UseCases.IA;
using ProximoTurnoApi.Infrastructure.IA;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Repositories;
using ProximoTurnoApi.Infrastructure.Identity;
using ProximoTurnoApi.Infrastructure.Services;
using ProximoTurnoApi.Application.Converters;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Application.UseCases.Backup;
using ProximoTurnoApi.Infrastructure.Backup;
using ProximoTurnoApi.Infrastructure.Logging;
using Serilog;
using Serilog.Events;
using ProximoTurnoApi.Infrastructure.RAG;
using ProximoTurnoApi.Application.UseCases.RAG;
using ProximoTurnoApi.Application.Workers;


using Microsoft.Agents.AI;
using ProximoTurnoApi.Domain;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ProximoTurnoApi.Application.Controllers;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases.Chat;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment()) {
    DotNetEnv.Env.Load();
    builder.Configuration.AddEnvironmentVariables();
}

// Add services to the container.
builder.Services.AddDbContext<DatabaseContext>(options => {
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrEmpty(connectionString)) {
        throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
    }
    options.UseMySQL(connectionString);
    options.EnableSensitiveDataLogging();
    options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
});
builder.Services.AddControllers()
    .AddJsonOptions(options => {
        options.JsonSerializerOptions.Converters.Add(new TimeOnlyJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new DateOnlyJsonConverter());
    });
builder.Services.AddScoped<IClienteRepository, ClienteRepository>();
builder.Services.AddScoped<IJogoRepository, JogoRepository>();
builder.Services.AddScoped<ICategoriaRepository, CategoriaRepository>();
builder.Services.AddSingleton<ICategoriaPeriodoCache, CategoriaPeriodoCache>();
builder.Services.AddHostedService<CategoriaPeriodoCacheWarmup>();
builder.Services.AddScoped<IPedidoRepository, PedidoRepository>();
builder.Services.AddScoped<ITagRepository, TagRepository>();
builder.Services.AddScoped<IParceiroRepository, ParceiroRepository>();
builder.Services.AddScoped<IRepasseRepository, RepasseRepository>();
builder.Services.AddScoped<IListaDesejosRepository, ListaDesejosRepository>();
builder.Services.AddScoped<ICupomRepository, CupomRepository>();
builder.Services.AddScoped<IConfiguracaoLojaRepository, ConfiguracaoLojaRepository>();
builder.Services.AddScoped<IContratoRepository, ContratoRepository>();
builder.Services.AddSingleton<IContratoQueue, ContratoQueue>();
builder.Services.AddHostedService<ContratoQueueBackgroundService>();
builder.Services.AddSingleton<CloudinaryService>();
builder.Services.AddSingleton<IEmailService, EmailService>();

// Backup automatizado
builder.Services.AddSingleton(sp =>
    BackupOptions.DaConfiguracao(
        sp.GetRequiredService<IConfiguration>(),
        builder.Environment.ContentRootPath));
builder.Services.AddSingleton<IEstadoBackupStore>(sp =>
    new EstadoBackupArquivo(sp.GetRequiredService<BackupOptions>().CaminhoEstado));
builder.Services.AddSingleton<IArmazenamentoBackup, ArmazenamentoB2>();
builder.Services.AddScoped<IDumpBanco, DumpBancoMySql>();
builder.Services.AddScoped<ISincronizadorUploads, SincronizadorUploads>();
builder.Services.AddScoped<ExecutarBackup>();
builder.Services.AddHostedService<BackupBackgroundService>();

// Indexacao de manuais (RAG)
builder.Services.AddSingleton<IManualQueue, ManualQueue>();
builder.Services.AddScoped<IIndexacaoManualRepository, IndexacaoManualRepository>();
builder.Services.AddScoped<ITextExtractor, PdfTextExtractor>();
builder.Services.AddScoped<IChunkingExtractor, ChunkingExtractor>();
builder.Services.AddScoped<IEmbeddingExtractor, EmbeddingExtractor>();
builder.Services.AddScoped<IManualVectorStore, QdrantManualVectorStore>();

// Singleton: o QdrantClient carrega o canal gRPC e nao pode ser criado por requisicao.
builder.Services.AddSingleton(_ => {
    var qdrantUrl = Environment.GetEnvironmentVariable("QDRANT_URL");
    var qdrantApiKey = Environment.GetEnvironmentVariable("QDRANT_API_KEY");
    if (string.IsNullOrWhiteSpace(qdrantUrl) || string.IsNullOrWhiteSpace(qdrantApiKey)) {
        throw new InvalidOperationException("QDRANT_URL ou QDRANT_API_KEY não configuradas.");
    }

    var channel = QdrantChannel.ForAddress(
        qdrantUrl,
        new ClientConfiguration {
            ApiKey = qdrantApiKey
        });

    return new QdrantClient(new QdrantGrpcClient(channel));
});

// Toda chamada paga nasce na fabrica, que instala o registro de uso em cada cliente:
// escapar do ledger passa a exigir intencao, nao esquecimento. Falhar por falta de chave
// so derruba a indexacao, que roda em background e ja trata o erro por manual.
builder.Services.AddSingleton<IFabricaOpenRouter, FabricaOpenRouter>();
builder.Services.AddSingleton<IRegistradorUsoLlm, RegistradorUsoLlm>();
builder.Services.AddScoped<IUsoLlmRepository, UsoLlmRepository>();

builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
    sp.GetRequiredService<IFabricaOpenRouter>().CriarEmbedding(IAModel.EMBEDDING_MODEL));

// Chave propria porque o embedding ja registra um cliente, e cada um fala com um modelo
// diferente. Sem raciocinio um bloco responde em segundos: dois minutos ja e folga, e uma
// chamada que para no provedor custa no maximo quatro minutos ao manual, nao quinze.
builder.Services.AddKeyedSingleton<IChatClient>(LlmMarkdownRevisor.ChaveChat, (sp, _) =>
    sp.GetRequiredService<IFabricaOpenRouter>()
      .CriarChat(IAModel.REVISOR_MODEL, OperacaoLlm.RevisaoMarkdown, TimeSpan.FromMinutes(2), tentativas: 1));

builder.Services.AddScoped<IRevisorMarkdown, LlmMarkdownRevisor>();

// Chat de regras: uma chamada de chat por pergunta, mais o embedding da busca, cada um com
// a propria operacao no ledger. Timeout curto e uma tentativa so: tem alguem esperando.
builder.Services.AddKeyedSingleton<IChatClient>(ResponderPerguntaRegras.ChaveResposta, (sp, _) =>
    sp.GetRequiredService<IFabricaOpenRouter>()
      .CriarChat(IAModel.CHAT_RESPOSTA_MODEL, OperacaoLlm.ChatResposta, TimeSpan.FromSeconds(60), tentativas: 1));
builder.Services.AddKeyedSingleton<IEmbeddingGenerator<string, Embedding<float>>>(ResponderPerguntaRegras.ChaveEmbedding, (sp, _) =>
    sp.GetRequiredService<IFabricaOpenRouter>().CriarEmbedding(IAModel.EMBEDDING_MODEL, OperacaoLlm.ChatEmbedding));

// Memoria do chat: sem corte fixo. Passando de ResumoLimiteMensagens mensagens, as mais
// antigas viram um resumo e ficam as ResumoMensagensMantidas mais recentes. O resumo e uma
// chamada paga e cai no credito de quem perguntou, com operacao propria no ledger.
// SummarizingChatReducer ainda e marcado como experimental (MEAI001) no Microsoft.Extensions.AI:
// a API pode mudar numa atualizacao do pacote, e a quebra aparece aqui, na compilacao.
#pragma warning disable MEAI001
builder.Services.AddKeyedSingleton<IChatReducer>(ResponderPerguntaRegras.ChaveRedutor, (sp, _) =>
    new SummarizingChatReducer(
        sp.GetRequiredService<IFabricaOpenRouter>()
          .CriarChat(IAModel.CHAT_RESPOSTA_MODEL, OperacaoLlm.ChatResumo, TimeSpan.FromSeconds(60), tentativas: 1),
        targetCount: ResponderPerguntaRegras.ResumoMensagensMantidas,
        threshold: ResponderPerguntaRegras.ResumoLimiteMensagens - ResponderPerguntaRegras.ResumoMensagensMantidas) {
        SummarizationPrompt = ResponderPerguntaRegras.InstrucoesResumo,
    });
#pragma warning restore MEAI001
builder.Services.AddScoped<IChatConversaRepository, ChatConversaRepository>();

builder.Services.AddHttpClient(CotacaoDolarAwesomeApi.NomeHttpClient, cliente => cliente.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddSingleton<ICotacaoDolar>(sp => new CotacaoDolarAwesomeApi(
    sp.GetRequiredService<ILogger<CotacaoDolarAwesomeApi>>(),
    sp.GetRequiredService<IHttpClientFactory>(),
    LerDecimal(builder.Configuration, "COTACAO_USD_BRL_PADRAO", 5.50m)));
builder.Services.AddSingleton(new ConfiguracaoChat(
    LerDecimal(builder.Configuration, "CHAT_PERCENTUAL_CREDITO", ConfiguracaoChat.Padrao.PercentualCredito),
    LerDecimal(builder.Configuration, "CHAT_BONUS_USD", ConfiguracaoChat.Padrao.BonusUsd),
    (float)LerDecimal(builder.Configuration, "CHAT_SCORE_MINIMO", (decimal)ConfiguracaoChat.ScoreMinimoPadrao)));
builder.Services.AddScoped<IChatRegrasRepository, ChatRegrasRepository>();
builder.Services.AddScoped<ObterSaldoChat>();
builder.Services.AddScoped<ResponderPerguntaRegras>();

// Cada pergunta custa dinheiro: um limite por usuario segura clique repetido e script.
builder.Services.AddRateLimiter(opcoes => {
    opcoes.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opcoes.AddPolicy(ChatController.PoliticaLimite, contexto => RateLimitPartition.GetFixedWindowLimiter(
        contexto.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? contexto.Connection.RemoteIpAddress?.ToString() ?? "anonimo",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    opcoes.OnRejected = async (contexto, cancellationToken) => {
        await contexto.HttpContext.Response.WriteAsJsonAsync(
            ApiResultDTO<string>.CreateFailureResult("Muitas perguntas em pouco tempo. Aguarde um minuto e tente de novo."),
            cancellationToken);
    };
});
builder.Services.AddScoped<SincronizarManual>();
builder.Services.AddScoped<ReindexarManuais>();
builder.Services.AddScoped<SituacaoManuais>();
builder.Services.AddScoped<ObterMarkdownManual>();

builder.Services.AddHostedService<IndexacaoManuaisWorker>();

builder.Services.AddTransient<IEmailSender<Usuario>, IdentityEmailSender>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<IAutentiqueService, AutentiqueService>();
builder.Services.AddScoped<IContratoPdfService, ContratoPdfService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddSingleton(ConfiguracaoPush.DaConfiguracao(builder.Configuration));
builder.Services.AddScoped<IInscricaoPushRepository, InscricaoPushRepository>();
builder.Services.AddHttpClient<IEnviadorWebPush, EnviadorWebPush>(cliente => cliente.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<IPushService, PushService>();
builder.Services.AddScoped<IResetSenhaLinkService, ResetSenhaLinkService>();
builder.Services.AddSingleton<IValidadorTokenGoogle, ValidadorTokenGoogle>();
builder.Services.AddScoped<ILoginExternoRepository, LoginExternoRepository>();

// Use Cases
// Wishlist
builder.Services.AddScoped<GerenciarListaDesejos>();

// Pedido
builder.Services.AddScoped<BuscarPedidos>();
builder.Services.AddScoped<CadastroPedido>();
// Carrinho: reservas de 15 minutos em memória (uma instância da API)
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IReservasCarrinho, ReservasCarrinhoMemoria>();
builder.Services.AddScoped<ReservarJogoCarrinho>();
builder.Services.AddScoped<AtualizarPedido>();
builder.Services.AddScoped<EntregarPedido>();
builder.Services.AddScoped<CancelarPedido>();
builder.Services.AddScoped<RenovarPedido>();
builder.Services.AddScoped<DevolverItensPedido>();
builder.Services.AddScoped<EnviarLembretesDevolucao>();
builder.Services.AddHostedService<LembreteDevolucaoBackgroundService>();
builder.Services.AddScoped<EnviarAlertaPedidosAtrasados>();
builder.Services.AddHostedService<AlertaPedidosAtrasadosBackgroundService>();
builder.Services.AddScoped<ObterRelatorioFaturamento>();
builder.Services.AddScoped<ObterRelatorioParceiros>();
builder.Services.AddScoped<MarcarRepasse>();
builder.Services.AddScoped<DesfazerRepasse>();
builder.Services.AddScoped<ObterRelatorioCustosIa>();
builder.Services.AddSingleton(ArquivosLogOptions.DaConfiguracao(builder.Configuration, Directory.GetCurrentDirectory()));
builder.Services.AddScoped<ConsultarLogs>();
builder.Services.AddScoped<ListarUsoLlm>();
builder.Services.AddScoped<AuditoriaConversasChat>();

// Comentarios
builder.Services.AddScoped<SalvarComentario>();
builder.Services.AddScoped<PodeComentarJogo>();
builder.Services.AddScoped<ObterComentariosJogo>();
builder.Services.AddScoped<ObterComentariosFiltrados>();
builder.Services.AddScoped<AtualizarStatusComentario>();
builder.Services.AddScoped<ObterComentarioPorId>();
builder.Services.AddScoped<ExcluirComentario>();

// Categoria
builder.Services.AddScoped<CadastroCategoria>();
builder.Services.AddScoped<AtualizarCategoria>();

// Cliente
builder.Services.AddScoped<CadastroCliente>();
builder.Services.AddScoped<AtualizarCliente>();
builder.Services.AddScoped<AtualizarStatusCliente>();
builder.Services.AddScoped<EnviarEmailsClientes>();
builder.Services.AddScoped<ExcluirContaCliente>();
builder.Services.AddScoped<LoginGoogle>();

// Upload
builder.Services.AddScoped<UploadManual>();

// Jogo
builder.Services.AddScoped<CadastroJogo>();
builder.Services.AddScoped<AtualizarJogo>();
builder.Services.AddScoped<ObterJogo>();

// Tag
builder.Services.AddScoped<CadastroTag>();
builder.Services.AddScoped<SalvarParceiro>();
builder.Services.AddScoped<AtualizarTag>();

// Push
builder.Services.AddScoped<RegistrarInscricaoPush>();

// Loja
builder.Services.AddScoped<ObterStatusLoja>();
builder.Services.AddScoped<AtualizarStatusLoja>();

// Cupom
builder.Services.AddScoped<ValidarCupom>();
builder.Services.AddScoped<CadastroCupom>();
builder.Services.AddScoped<AtualizarCupom>();
builder.Services.AddScoped<ListarCupons>();
builder.Services.AddScoped<ExcluirCupom>();

// Contrato Use Cases
builder.Services.AddScoped<GerarContratoPedido>();
builder.Services.AddScoped<ConsultarContratoPedido>();
builder.Services.AddScoped<ProcessarWebhookAutentique>();


builder.Services.AddIdentityUser();
builder.Services.AddDocumentation();

// Configure CORS based on environment
builder.Services.AddCors(options => {
    if (builder.Environment.IsDevelopment()) {
        // Dev: permitir tudo
        options.AddDefaultPolicy(policy => {
            policy.AllowAnyOrigin()
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        });
    } else {
        // Prod: permitir apenas proximoturno.com.br
        options.AddDefaultPolicy(policy => {
            policy.WithOrigins("https://proximoturno.com.br")
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        });
    }
});

builder.Services.AddHealthChecks();

builder.Host.UseSerilog((hostingContext, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(hostingContext.Configuration)
    // Fica no codigo, e nao no appsettings, porque o enricher e uma classe deste
    // assembly: via configuracao exigiria expor um metodo de extensao so para isso.
    // O nivel e o corte entre "so a classe" (barato) e "classe + metodo" (pilha).
    .Enrich.With(new CallerEnricher(LogEventLevel.Warning)));


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment()) {
    app.MapOpenApi();
    app.UseSwaggerUI(options => {
        options.SwaggerEndpoint("/openapi/v1.json", "Próximo Turno API v1");
    });
}

app.UseCors();

// Depois da autenticacao, que o WebApplication instala no inicio do pipeline: o limite do
// chat e por usuario.
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

var uploadsPath = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads");
if (!Directory.Exists(uploadsPath)) {
    Directory.CreateDirectory(uploadsPath);
}

app.UseStaticFiles(new StaticFileOptions {
    FileProvider = new PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});

app.MapHealthChecks("/health");

app.MapGroup("/api")
   .MapIdentityApi<Usuario>();

app.MapControllers();


// A carga inicial roda fora de qualquer requisicao, entao nao existe Activity e os
// logs sairiam sem trace id. O bloco fecha a Activity antes do app.Run(): deixa-la
// aberta faria toda requisicao herdar este mesmo trace id como pai.
using (RastreioBackground.Iniciar("Inicializacao")) {
    using var scope = app.Services.CreateScope();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    if (!await roleManager.RoleExistsAsync(Roles.Admin)) {
        await roleManager.CreateAsync(new IdentityRole(Roles.Admin));
    }

    if (!await roleManager.RoleExistsAsync(Roles.Member)) {
        await roleManager.CreateAsync(new IdentityRole(Roles.Member));
    }

    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
    var admin = await userManager.FindByEmailAsync("contato@proximoturno.com.br");
    if (admin is null) {
        var adminEmail = "contato@proximoturno.com.br";
        admin = new Usuario() {
            Nome = "Rafael",
            UserName = adminEmail,
            Email = adminEmail,
            EmailConfirmed = true
        };
        userManager.Options.Password.RequiredLength = 1;
        var result = await userManager.CreateAsync(admin, "admin");
        if (!result.Succeeded) {
            throw new Exception("Failed to create admin user: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }
    if (!await userManager.IsInRoleAsync(admin, Roles.Admin)) {
        await userManager.AddToRoleAsync(admin, Roles.Admin);
    }
}

app.Run();


static decimal LerDecimal(IConfiguration configuracao, string chave, decimal padrao) =>
    decimal.TryParse(configuracao[chave], System.Globalization.NumberStyles.Number,
                     System.Globalization.CultureInfo.InvariantCulture, out var valor) ? valor : padrao;

static class Extensions {
    public static void AddIdentityUser(this IServiceCollection services) {
        services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "keys")));

        services.AddAuthorization()
                .AddAuthentication()
                //In case you are working with cookies
                //.AddCookie(IdentityConstants.ApplicationScheme);
                .AddBearerToken(IdentityConstants.BearerScheme, options => {
                    options.BearerTokenExpiration = TimeSpan.FromHours(1);
                    options.RefreshTokenExpiration = TimeSpan.FromDays(14);
                });


        // services.AddIdentity<Usuario, IdentityRole>(op => {
        //     op.User.RequireUniqueEmail = true;
        // })
        services.AddIdentityCore<Usuario>(options => {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 6;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireLowercase = false;
        })
            .AddRoles<IdentityRole>()
            .AddErrorDescriber<PortugueseIdentityErrorDescriber>()
            .AddApiEndpoints()
            .AddEntityFrameworkStores<DatabaseContext>()
            .AddDefaultTokenProviders();
    }

    public static void AddDocumentation(this IServiceCollection services) {
        services.AddOpenApi("v1", options => {
            options.AddDocumentTransformer((document, context, cancellationToken) => {
                document.Info = new OpenApiInfo {
                    Title = "Próximo Turno API",
                    Version = "v1",
                    Description = "API para gerenciamento de jogos de tabuleiro, incluindo funcionalidades de cadastro, consulta e empréstimo de jogos.",
                    Contact = new OpenApiContact {
                        Name = "Rafael",
                        Email = "contato@proximoturno.com.br"
                    }
                };
                var schemeName = "Bearer";
                document.Components ??= new Microsoft.OpenApi.OpenApiComponents();
                if (document.Components.SecuritySchemes == null) {
                    document.Components.SecuritySchemes = new Dictionary<string, Microsoft.OpenApi.IOpenApiSecurityScheme>();
                }
                document.Components.SecuritySchemes.Add(schemeName, new Microsoft.OpenApi.OpenApiSecurityScheme {
                    Type = Microsoft.OpenApi.SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Autenticação JWT usando o esquema Bearer. Exemplo: \"Authorization: Bearer {token}\""
                });

                var requirement = new Microsoft.OpenApi.OpenApiSecurityRequirement();
                var schemeReference = new Microsoft.OpenApi.OpenApiSecuritySchemeReference(schemeName, document);
                requirement.Add(schemeReference, new List<string>());
                document.Security ??= new List<Microsoft.OpenApi.OpenApiSecurityRequirement>();
                document.Security.Add(requirement);

                return Task.CompletedTask;
            });
        });
    }
}