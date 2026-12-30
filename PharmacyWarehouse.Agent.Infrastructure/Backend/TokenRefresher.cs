using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net.Http.Json;
using System.Text.Json;
using PharmacyWarehouse.Agent.Application.Auth;

namespace PharmacyWarehouse.Agent.Infrastructure.Backend;

public sealed class TokenRefresher
{
    private const string Route = "api/auth/refresh"; // check this matches your controller

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly Func<CancellationToken, Task<string?>> _getRefreshToken;
    private readonly Func<string, DateTimeOffset, CancellationToken, Task> _saveAccessToken;

    public TokenRefresher(
        HttpClient http,
        Func<CancellationToken, Task<string?>> getRefreshToken,
        Func<string, DateTimeOffset, CancellationToken, Task> saveAccessToken)
    {
        _http = http;
        _getRefreshToken = getRefreshToken;
        _saveAccessToken = saveAccessToken;
    }

    // Shared by all instances so two refresh calls never overlap.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    // True only when a new access token has been saved.
    public async Task<bool> RefreshAsync(CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try { return await RefreshCoreAsync(ct); }
        finally { Gate.Release(); }
    }

    private async Task<bool> RefreshCoreAsync(CancellationToken ct)
    {
        var refreshToken = await _getRefreshToken(ct);
        if (string.IsNullOrEmpty(refreshToken))
            return false;

        // Network errors are not caught here: SchemaApi already handles them.
        using var response = await _http.PostAsJsonAsync(Route, new { refreshToken }, Json, ct);
        if (!response.IsSuccessStatusCode)
            return false;

        var body = await response.Content.ReadFromJsonAsync<ApiResponse<RefreshResponse>>(Json, ct);
        if (body?.Data is not { AccessToken.Length: > 0 } data)
            return false;

        var expiresAt = new DateTimeOffset(
            DateTime.SpecifyKind(data.AccessTokenExpiresAtUtc, DateTimeKind.Utc));

        await _saveAccessToken(data.AccessToken, expiresAt, ct);
        return true;
    }

    private sealed record RefreshResponse(string AccessToken, DateTime AccessTokenExpiresAtUtc);
}
