using System.Net;
using System.Net.Http.Json;
using Clyvo.AI.Api.Clients;
using Clyvo.AI.Api.DTOs;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Clyvo.AI.Api.Tests;

public sealed class AiHttpContractTests
{
    [Fact]
    public async Task DisabledPersistence_PreservesJavaPostContractAndValidation()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IGemmaClient>(new FakeClient())));
        using var http = factory.CreateClient();
        var response = await http.PostAsJsonAsync("/api/v1/ai/chat", TestRequestFactory.CreateEmpty());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<AiResponse>();
        Assert.NotNull(payload);
        Assert.Equal("Resposta fictícia", payload.Answer);
        Assert.Equal("gemma3:1b", payload.Model);
        Assert.Equal(3, typeof(AiResponse).GetProperties().Length);

        var invalid = await http.PostAsJsonAsync("/api/v1/ai/chat", TestRequestFactory.CreateEmpty("   "));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private sealed class FakeClient : IGemmaClient
    {
        public string ModelName => "gemma3:1b";
        public Task<string> GenerateAsync(string prompt, CancellationToken cancellationToken) => Task.FromResult("Resposta fictícia");
    }
}
