using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Heartbeat;

namespace PharmacyWarehouse.Agent.Infrastructure.Backend;

public sealed class HeartbeatApi : IHeartbeatApi
{
    private const string Route = "api/agent/heartbeat";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly Func<CancellationToken, Task<string?>> _getAccessToken;
    private readonly Func<CancellationToken, Task<bool>> _refreshTokens;

    public HeartbeatApi(HttpClient http,
        Func<CancellationToken, Task<string?>> getAccessToken,
        Func<CancellationToken, Task<bool>> refreshTokens)
    {
        _http = http;
        _getAccessToken = getAccessToken;
        _refreshTokens = refreshTokens;
    }

    public async Task<HeartbeatResult> SendAsync(HeartbeatRequest heartbeat, CancellationToken ct)
    {
        try
        {
            var response = await PostAsync(heartbeat, ct);

            // Expired access token: refresh once, then try once more.
            if (response?.StatusCode == HttpStatusCode.Unauthorized && await _refreshTokens(ct))
            {
                response.Dispose();
                response = await PostAsync(heartbeat, ct);
            }

            if (response is null)
                return new(false, null, "Not signed in.");

            using (response)
            {
                var status = (int)response.StatusCode;
                if (response.IsSuccessStatusCode)
                    return new(true, status, "OK");

                return new(false, status, await ReadMessageAsync(response, ct) ?? "No message.");
            }
        }
        catch (HttpRequestException)
        {
            return new(false, null, "Cannot reach the platform.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, null, "The platform did not answer in time.");
        }
    }

    private async Task<HttpResponseMessage?> PostAsync(HeartbeatRequest heartbeat, CancellationToken ct)
    {
        var token = await _getAccessToken(ct);
        if (string.IsNullOrEmpty(token))
            return null;

        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = JsonContent.Create(heartbeat, options: Json)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _http.SendAsync(request, ct);
    }

    private static async Task<string?> ReadMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<ApiErrorBody>(Json, ct))?.Message;
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }
}
