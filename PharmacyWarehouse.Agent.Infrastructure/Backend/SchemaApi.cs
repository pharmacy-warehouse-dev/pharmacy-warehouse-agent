using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Schema;

namespace PharmacyWarehouse.Agent.Infrastructure.Backend;

public sealed class SchemaApi : ISchemaApi
{
    private const string Route = "api/warehouse/schema";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _http;
    private readonly Func<CancellationToken, Task<string?>> _getAccessToken;
    private readonly Func<CancellationToken, Task<bool>> _refreshTokens;

    public SchemaApi(
        HttpClient http,
        Func<CancellationToken, Task<string?>> getAccessToken,
        Func<CancellationToken, Task<bool>> refreshTokens)
    {
        _http = http;
        _getAccessToken = getAccessToken;
        _refreshTokens = refreshTokens;
    }

    public async Task<SchemaUploadResult> UploadAsync(DatabaseSchema schema, CancellationToken ct)
    {
        try
        {
            var response = await SendAsync(schema, ct);

            // Expired access token: refresh once, then try once more.
            if (response?.StatusCode == HttpStatusCode.Unauthorized && await _refreshTokens(ct))
            {
                response.Dispose();
                response = await SendAsync(schema, ct);
            }

            if (response is null)
                return new(false, true, "Not signed in.");

            using (response)
            {
                if (response.IsSuccessStatusCode)
                    return new(true, false, null);

                // These fail the same way every time. Everything else is retried,
                // including 404 while the endpoint does not exist yet.
                var permanent = (int)response.StatusCode is 400 or 403 or 413 or 422;
                var message = await ReadMessageAsync(response, ct)
                    ?? $"The platform returned {(int)response.StatusCode}.";
                return new(false, !permanent, message);
            }
        }
        catch (HttpRequestException)
        {
            return new(false, true, "Cannot reach the platform.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, true, "The platform did not answer in time.");
        }
    }

    private async Task<HttpResponseMessage?> SendAsync(DatabaseSchema schema, CancellationToken ct)
    {
        var token = await _getAccessToken(ct);
        if (string.IsNullOrEmpty(token))
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Put, Route)
        {
            Content = JsonContent.Create(schema, options: Json)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _http.SendAsync(request, ct);
    }

    private static async Task<string?> ReadMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<ApiErrorBody>(Json, ct);
            return body?.Message;
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; } // not a JSON response
    }
}

