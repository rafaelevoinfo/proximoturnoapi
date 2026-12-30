using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ProximoTurnoApi.Application.DTOs;
using ProximoTurnoApi.Application.UseCases;
using ProximoTurnoApi.Infrastructure.Models;
using ProximoTurnoApi.Infrastructure.Services;
using ProximoTurnoApi.Tests.Fakes;

namespace ProximoTurnoApi.Tests.Domain;

public class LoginGoogleTests {
    private static readonly IdentidadeGoogle Ana = new("sub-ana", "ana@x.com", "Ana Silva");

    private class FakeValidador(IdentidadeGoogle? identidade) : IValidadorTokenGoogle {
        public Task<IdentidadeGoogle?> ValidarAsync(string credencial) => Task.FromResult(identidade);
    }

    /// <summary>Identity em memória: só o que login e cadastro usam.</summary>
    private class IdentityEmMemoria() : FakeUserManager(null) {
        public List<Usuario> Usuarios { get; } = [];
        public Dictionary<string, Usuario> Logins { get; } = [];
        public bool Bloqueado { get; set; }

        public override Task<Usuario?> FindByEmailAsync(string email) =>
            Task.FromResult(Usuarios.FirstOrDefault(u => u.Email == email));
        public override Task<Usuario?> FindByIdAsync(string userId) =>
            Task.FromResult(Usuarios.FirstOrDefault(u => u.Id == userId));
        public override Task<Usuario?> FindByLoginAsync(string loginProvider, string providerKey) =>
            Task.FromResult(Logins.GetValueOrDefault(providerKey));
        public override Task<bool> IsLockedOutAsync(Usuario user) => Task.FromResult(Bloqueado);
        public override Task<IdentityResult> AddLoginAsync(Usuario user, UserLoginInfo login) {
            Logins.Add(login.ProviderKey, user);
            return Task.FromResult(IdentityResult.Success);
        }
        public override Task<IdentityResult> RemovePasswordAsync(Usuario user) {
            user.PasswordHash = null;
            return Task.FromResult(IdentityResult.Success);
        }
        public override Task<IdentityResult> UpdateAsync(Usuario user) => Task.FromResult(IdentityResult.Success);
        public override Task<IdentityResult> CreateAsync(Usuario user) {
            Usuarios.Add(user);
            return Task.FromResult(IdentityResult.Success);
        }
        public override Task<IdentityResult> AddToRoleAsync(Usuario user, string role) => Task.FromResult(IdentityResult.Success);
    }

    private static (LoginGoogle useCase, IdentityEmMemoria identity, FakeClienteRepository clientes, FakeEmailService email) Montar(
        IdentidadeGoogle? identidade, Usuario? usuario = null) {
        var identity = new IdentityEmMemoria();
        if (usuario is not null) {
            identity.Usuarios.Add(usuario);
        }
        var clientes = new FakeClienteRepository();
        var email = new FakeEmailService();
        var cadastro = new CadastroCliente(clientes, new FakeParceiroRepository(), identity, null!, email,
            NullLogger<CadastroCliente>.Instance);
        return (new LoginGoogle(new FakeValidador(identidade), identity, clientes, cadastro, NullLogger<LoginGoogle>.Instance),
            identity, clientes, email);
    }

    private static Usuario UsuarioAna(bool confirmado = true) =>
        new() { Email = "ana@x.com", EmailConfirmed = confirmado, PasswordHash = "hash" };

    private static ClienteDTO Formulario(string email = "ana@x.com") =>
        new() { Nome = "Ana Silva", Email = email, Telefone = "11999998888", Endereco = "Rua A, 1" };

    [Fact]
    public async Task ContaExistente_VinculaPeloEmail_EMantemASenha() {
        var usuario = UsuarioAna();
        var (useCase, identity, _, _) = Montar(Ana, usuario);

        Assert.Same(usuario, await useCase.EntrarAsync("token"));
        Assert.Same(usuario, identity.Logins["sub-ana"]);
        Assert.Equal("hash", usuario.PasswordHash);
    }

    [Fact]
    public async Task ContaJaVinculada_EntraMesmoComEmailDoGoogleAlterado() {
        var usuario = UsuarioAna();
        var (useCase, identity, _, _) = Montar(Ana with { Email = "novo@x.com" }, usuario);
        identity.Logins["sub-ana"] = usuario;

        Assert.Same(usuario, await useCase.EntrarAsync("token"));
    }

    [Fact]
    public async Task EmailNuncaConfirmado_DescartaASenhaDeQuemRegistrou() {
        var usuario = UsuarioAna(confirmado: false);
        var (useCase, _, _, _) = Montar(Ana, usuario);

        Assert.Same(usuario, await useCase.EntrarAsync("token"));
        Assert.Null(usuario.PasswordHash);
        Assert.True(usuario.EmailConfirmed);
    }

    [Fact]
    public async Task ContaBloqueada_NaoEntraNemVincula() {
        var (useCase, identity, _, _) = Montar(Ana, UsuarioAna());
        identity.Bloqueado = true;

        Assert.Null(await useCase.EntrarAsync("token"));
        Assert.False(useCase.IsValid);
        Assert.Null(useCase.CadastroPendente);
        Assert.Empty(identity.Logins);
    }

    [Fact]
    public async Task ClienteInativo_NaoEntra() {
        var (useCase, _, clientes, _) = Montar(Ana, UsuarioAna());
        clientes.Clientes.Add(new Cliente { Id = 1, Nome = "ana", Email = "ana@x.com", Telefone = "11999998888", Endereco = "x", Ativo = false });

        Assert.Null(await useCase.EntrarAsync("token"));
        Assert.False(useCase.IsValid);
    }

    [Fact]
    public async Task TokenInvalido_Recusa() {
        var (useCase, _, _, _) = Montar(null, UsuarioAna());

        Assert.Null(await useCase.EntrarAsync("token"));
        Assert.False(useCase.IsValid);
    }

    [Fact]
    public async Task SemCadastro_PedeParaCompletar() {
        var (useCase, identity, _, _) = Montar(Ana);

        Assert.Null(await useCase.EntrarAsync("token"));
        Assert.Equal(Ana, useCase.CadastroPendente);
        Assert.Empty(identity.Usuarios);
    }

    [Fact]
    public async Task Cadastro_UsaOEmailDoGoogle_VinculaENaoEnviaAtivacao() {
        var (useCase, identity, clientes, email) = Montar(Ana);

        var usuario = await useCase.CadastrarAsync("token", Formulario(email: "vitima@x.com"));

        Assert.Equal("ana@x.com", usuario?.Email);
        Assert.Equal("ana@x.com", Assert.Single(clientes.Clientes).Email);
        Assert.Same(usuario, identity.Logins["sub-ana"]);
        Assert.Empty(email.Destinatarios);
    }

    [Fact]
    public async Task Cadastro_EmailContidoEmOutro_NaoEhRepetido() {
        var (useCase, _, clientes, _) = Montar(Ana);
        clientes.Clientes.Add(new Cliente { Id = 9, Nome = "mariana", Email = "mariana@x.com", Telefone = "11911112222", Endereco = "x" });

        Assert.NotNull(await useCase.CadastrarAsync("token", Formulario()));
    }

    [Fact]
    public async Task Cadastro_ComTelefoneRepetido_DevolveOErro() {
        var (useCase, identity, clientes, _) = Montar(Ana);
        clientes.Clientes.Add(new Cliente { Id = 9, Nome = "bia", Email = "bia@x.com", Telefone = "11999998888", Endereco = "x" });

        Assert.Null(await useCase.CadastrarAsync("token", Formulario()));
        Assert.Contains("telefone", useCase.AggregateErrors());
        Assert.Empty(identity.Usuarios);
    }

    [Fact]
    public async Task Validador_SemClientIdConfigurado_Falha() {
        var validador = new ValidadorTokenGoogle(new ConfigurationBuilder().Build(), NullLogger<ValidadorTokenGoogle>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => validador.ValidarAsync("token"));
    }

    [Fact]
    public async Task Validador_TokenMalformado_DevolveNull() {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GOOGLE_CLIENT_ID"] = "app" }).Build();

        Assert.Null(await new ValidadorTokenGoogle(config, NullLogger<ValidadorTokenGoogle>.Instance).ValidarAsync("nao-e-jwt"));
    }
}
