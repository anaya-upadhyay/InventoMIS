using System.Net;
using System.Text.Json;

namespace InventoMIS.Web.Services;

/// <summary>API error surfaced to the UI: validation problems, business-rule 422s, conflicts.</summary>
public class ApiException(HttpStatusCode statusCode, string message, Dictionary<string, string[]>? errors)
    : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
    public Dictionary<string, string[]> Errors { get; } = errors ?? [];

    /// <summary>Builds the exception from a non-success response, reading ProblemDetails when present.</summary>
    public static async Task<ApiException> FromResponseAsync(HttpResponseMessage response)
    {
        var message = $"Request failed ({(int)response.StatusCode}).";
        Dictionary<string, string[]>? errors = null;
        try
        {
            var body = await response.Content.ReadAsStringAsync();
            if (!string.IsNullOrWhiteSpace(body))
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("detail", out var detail))
                    message = detail.GetString() ?? message;
                else if (doc.RootElement.TryGetProperty("title", out var title))
                    message = title.GetString() ?? message;
                if (doc.RootElement.TryGetProperty("errors", out var errs))
                {
                    errors = [];
                    foreach (var prop in errs.EnumerateObject())
                    {
                        errors[prop.Name] = prop.Value.EnumerateArray()
                            .Select(v => v.GetString() ?? "")
                            .ToArray();
                        message = errors[prop.Name].FirstOrDefault() ?? message;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Non-JSON body; keep the generic message.
        }

        return new ApiException(response.StatusCode, message, errors);
    }
}
