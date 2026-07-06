using System.Net.Http.Json;

namespace InventoMIS.Web.Services;

/// <summary>
/// Forwards the caller's Identity cookie to the API so its endpoints see the same signed-in
/// user. Interactive Server circuits run on the server, so the cookie is taken from the
/// circuit's originating HTTP request.
/// </summary>
public class CookieForwardingHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var cookie = httpContextAccessor.HttpContext?.Request.Headers.Cookie.ToString();
        if (!string.IsNullOrEmpty(cookie))
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        return base.SendAsync(request, cancellationToken);
    }
}

/// <summary>
/// Typed client for the InventoMIS API. Generic verbs cover the CRUD endpoints; non-success
/// responses surface as <see cref="ApiException"/> for the UI to display.
/// </summary>
public class InventoApiClient(HttpClient http)
{
    public record MeResponse(string? UserName, string[] Roles);

    public Task<MeResponse?> GetMeAsync(CancellationToken ct = default) =>
        http.GetFromJsonAsync<MeResponse>("api/me", ct);

    public async Task<List<T>> GetListAsync<T>(string url, CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<T>>(url, ct) ?? [];

    public async Task<T?> GetAsync<T>(string url, CancellationToken ct = default)
    {
        var response = await http.GetAsync(url, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return default;
        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    public async Task<TResponse?> PostAsync<TRequest, TResponse>(
        string url, TRequest body, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync(url, body, ct);
        await EnsureSuccessAsync(response);
        return response.Content.Headers.ContentLength > 0
            ? await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken: ct)
            : default;
    }

    public async Task PostAsync<TRequest>(string url, TRequest body, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync(url, body, ct);
        await EnsureSuccessAsync(response);
    }

    public async Task PutAsync<TRequest>(string url, TRequest body, CancellationToken ct = default)
    {
        var response = await http.PutAsJsonAsync(url, body, ct);
        await EnsureSuccessAsync(response);
    }

    public async Task DeleteAsync(string url, CancellationToken ct = default)
    {
        var response = await http.DeleteAsync(url, ct);
        await EnsureSuccessAsync(response);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw await ApiException.FromResponseAsync(response);
    }
}
