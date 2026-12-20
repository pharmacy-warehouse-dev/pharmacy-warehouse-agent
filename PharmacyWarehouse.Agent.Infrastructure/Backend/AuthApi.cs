using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PharmacyWarehouse.Agent.Application.Auth;

namespace PharmacyWarehouse.Agent.Infrastructure.Backend;

public sealed class AuthApi : IAuthApi
{
    private const string LoginRoute = "api/auth/login";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;

    /// <param name="http">BaseAddress must be set (the platform URL, ending with "/").</param>
    public AuthApi(HttpClient http) => _http = http;

    public async Task<AuthApiResult> LoginAsync(LoginRequestDto request, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.PostAsJsonAsync(LoginRoute, request, Json, ct);

            if (resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(Json, ct);
                return body?.Data is null
                    ? Fail(AuthFailure.Server, "The platform returned an empty response.")
                    : new AuthApiResult(true, AuthFailure.None, body.Message ?? "OK", body.Data);
            }

            var message = await ReadErrorAsync(resp, ct);
            return resp.StatusCode switch
            {
                HttpStatusCode.BadRequest => Fail(AuthFailure.Validation, message ?? "The login data is invalid."),
                HttpStatusCode.Unauthorized => Fail(AuthFailure.InvalidCredentials, message ?? "Incorrect email or password."),
                HttpStatusCode.Forbidden => Fail(AuthFailure.AccountUnavailable, message ?? "The account is pending approval or inactive."),
                _ => Fail(AuthFailure.Server, message ?? $"The platform returned an error ({(int)resp.StatusCode}).")
            };
        }
        catch (HttpRequestException)
        {
            return Fail(AuthFailure.Network, "Cannot reach the platform. Check the URL and your internet connection.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return Fail(AuthFailure.Network, "The platform did not answer in time.");
        }
        catch (JsonException)
        {
            return Fail(AuthFailure.Server, "The platform returned an unreadable response.");
        }
    }

    /// <summary>Message plus any strings found in "errors" (array, or object of arrays).</summary>
    private static async Task<string?> ReadErrorAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            var body = await resp.Content.ReadFromJsonAsync<ApiErrorBody>(Json, ct);
            if (body is null) return null;

            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(body.Message)) lines.Add(body.Message!);
            if (body.Errors is { } errors) CollectStrings(errors, lines);

            return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines.Distinct());
        }
        catch { return null; }
    }

    private static void CollectStrings(JsonElement e, List<string> into)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.String:
                if (!string.IsNullOrWhiteSpace(e.GetString())) into.Add(e.GetString()!);
                break;
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray()) CollectStrings(item, into);
                break;
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject()) CollectStrings(p.Value, into);
                break;
        }
    }

    private static AuthApiResult Fail(AuthFailure kind, string message) => new(false, kind, message, null);
}