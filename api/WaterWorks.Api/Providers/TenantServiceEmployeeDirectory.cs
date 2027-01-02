using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using WaterWorks.Core.Common;
using WaterWorks.Core.Maintenance;

namespace WaterWorks.Api.Providers;

/// <summary>Reads the company's employees from Tenant Service with the caller's own token, so they see what Admin lets them see.</summary>
public sealed class TenantServiceEmployeeDirectory(HttpClient http, IHttpContextAccessor accessor, ILogger<TenantServiceEmployeeDirectory> logger) : IEmployeeDirectory
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<IReadOnlyList<Employee>> SearchAsync(string? search, CancellationToken token) =>
        ReadAsync($"api/v1/employees/lookup?search={Uri.EscapeDataString(search ?? "")}", token);

    public async Task<Employee?> FindAsync(Guid id, CancellationToken token) =>
        (await ReadAsync($"api/v1/employees/lookup?id={id}", token)).FirstOrDefault(e => e.Id == id);

    private async Task<IReadOnlyList<Employee>> ReadAsync(string path, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (AuthenticationHeaderValue.TryParse(accessor.HttpContext?.Request.Headers.Authorization.ToString(), out var bearer)) request.Headers.Authorization = bearer;
        try
        {
            using var response = await http.SendAsync(request, token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized) throw new RuleException("You may not see the employees in Admin. Ask for the permission.");
            response.EnsureSuccessStatusCode();
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
            // The answer may or may not come inside the platform's { data } envelope.
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var data)) root = data;
            return root.Deserialize<List<Employee>>(Json) ?? [];
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !token.IsCancellationRequested))
        {
            logger.LogWarning(ex, "The employees could not be read from Tenant Service");
            throw new RuleException("The employees can't be read from Admin right now. Try again in a moment.");
        }
    }
}
