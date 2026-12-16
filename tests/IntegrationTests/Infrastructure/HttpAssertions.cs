using System.Net;
using System.Text.Json;

namespace IntegrationTests.Infrastructure;

internal static class HttpAssertions
{
    // Verifica el status y el código estable del ProblemDetails.
    public static async Task ShouldBeProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.ShouldBe(status);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().ShouldBe(code);
    }
}
