using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GaleriaApi.Application.Dtos.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace GaleriaApi.Tests;

/// <summary>
/// Arrancan la API entera, con sus sembradores, y escriben: solo corren contra una copia (<see cref="BaseDePrueba"/>), nunca contra
/// GaleriaDev. Sin <c>GALERIA_TEST_CONNECTION</c> salen omitidas y ni siquiera se crea el host (B-13 del CODIGO 123). Usan el usuario
/// de desarrollo juan@ejemplo.com, así que la copia tiene que traer su clave (una copia de GaleriaDev; la de QA no la tiene).
/// </summary>
public sealed class AccesosEndpointIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _client;

    public AccesosEndpointIntegrationTests(WebApplicationFactory<Program> factory)
    {
        // La API lee la cadena del appsettings (GaleriaDev en la PC): la variable de entorno la pisa con la de la copia.
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", BaseDePrueba.CadenaSegura());
        _client = factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
            })
            .CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });
    }

    [FactIntegracion]
    [Trait("Category", "Integration")]
    public async Task GetAccesosUsuarios_WithFullAuthFlow_SetsJuanAsSuperAdmin()
    {
        var juan = await GetJuanFromAccesosAsync();

        Assert.NotNull(juan);
        Assert.True(juan!.IsSuperAdmin);
        Assert.Contains(juan.Roles, role => string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase));
    }

    [FactIntegracion]
    [Trait("Category", "Integration")]
    public async Task GetAccesosUsuarios_WithFullAuthFlow_SetsJuanAsProtectedSystemUser()
    {
        var juan = await GetJuanFromAccesosAsync();

        Assert.NotNull(juan);
        Assert.True(juan!.IsProtectedSystemUser);
    }

    private async Task<UsuarioDto?> GetJuanFromAccesosAsync()
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto
        {
            EmailOrUsername = "juan@ejemplo.com",
            Password = "Password123!"
        });

        loginResponse.EnsureSuccessStatusCode();
        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponseDto>(JsonOptions);
        Assert.NotNull(login);
        Assert.True(login!.Success);
        Assert.False(string.IsNullOrWhiteSpace(login.Token));

        var preAuthToken = login.Token!;

        var selectRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/select-empresa")
        {
            Content = JsonContent.Create(new { })
        };
        selectRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", preAuthToken);

        var selectResponse = await _client.SendAsync(selectRequest);
        selectResponse.EnsureSuccessStatusCode();

        var selectEmpresa = await selectResponse.Content.ReadFromJsonAsync<LoginResponseDto>(JsonOptions);
        Assert.NotNull(selectEmpresa);
        Assert.True(selectEmpresa!.Success);
        var empresaId = selectEmpresa.EmpresasDisponibles?.FirstOrDefault()?.EmpresaId;
        Assert.True(empresaId.HasValue && empresaId.Value > 0);

        var confirmRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/confirmar-empresa")
        {
            Content = JsonContent.Create(new ConfirmarEmpresaRequestDto
            {
                EmpresaId = empresaId!.Value
            })
        };
        confirmRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", preAuthToken);

        var confirmResponse = await _client.SendAsync(confirmRequest);
        confirmResponse.EnsureSuccessStatusCode();

        var confirm = await confirmResponse.Content.ReadFromJsonAsync<LoginResponseDto>(JsonOptions);
        Assert.NotNull(confirm);
        Assert.True(confirm!.Success);
        Assert.False(string.IsNullOrWhiteSpace(confirm.Token));

        var accessToken = confirm.Token!;

        var usuariosRequest = new HttpRequestMessage(HttpMethod.Get, "/api/accesos/usuarios");
        usuariosRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var usuariosResponse = await _client.SendAsync(usuariosRequest);
        usuariosResponse.EnsureSuccessStatusCode();

        var usuarios = await usuariosResponse.Content.ReadFromJsonAsync<ApiResponse<List<UsuarioDto>>>(JsonOptions);
        Assert.NotNull(usuarios);
        Assert.True(usuarios!.Success);
        Assert.NotNull(usuarios.Data);

        return usuarios.Data!.SingleOrDefault(u => string.Equals(u.Email, "juan@ejemplo.com", StringComparison.OrdinalIgnoreCase));
    }
}
