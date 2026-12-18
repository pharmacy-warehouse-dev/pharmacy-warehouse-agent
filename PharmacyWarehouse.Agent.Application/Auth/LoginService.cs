using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Net.Mail;

namespace PharmacyWarehouse.Agent.Application.Auth;

public sealed record LoginOutcome(bool Succeeded, string Message);

public sealed class LoginService
{
    private readonly IAuthApi _api;
    private readonly ISessionStore _store;
    private readonly LoginPolicy _policy;

    public LoginService(IAuthApi api, ISessionStore store, LoginPolicy policy)
    {
        _api = api;
        _store = store;
        _policy = policy;
    }

    public async Task<LoginOutcome> LoginAsync(string email, string password, CancellationToken ct)
    {
        email = (email ?? "").Trim();

        // 1. Input validation (same limits as the platform's LoginRequestDto).
        if (!IsValidEmail(email))
            return new(false, "Enter a valid email address.");
        if (string.IsNullOrEmpty(password))
            return new(false, "Enter your password.");
        if (password.Length < 8 || password.Length > 128)
            return new(false, "Password must be between 8 and 128 characters.");

        // 2. Call the platform.
        var result = await _api.LoginAsync(new LoginRequestDto(email, password), ct);
        if (!result.Succeeded || result.Data is null)
            return new(false, result.Message);

        var d = result.Data;
        if (string.IsNullOrWhiteSpace(d.AccessToken) || string.IsNullOrWhiteSpace(d.RefreshToken) || d.User is null)
            return new(false, "The platform returned an incomplete login response.");

        // 3. Business rules: only an active, warehouse account may run the Agent.
        if (!d.User.IsActiveUser)
            return new(false, "This account is not active. Contact the platform admin.");

        if (!string.Equals(d.User.AccountType, _policy.WarehouseAccountType, StringComparison.OrdinalIgnoreCase))
            return new(false, "This is not a warehouse account. The Agent can only be used with a warehouse account.");

        if (!string.IsNullOrWhiteSpace(_policy.RequiredApprovalStatus) &&
            !string.Equals(d.User.ApprovalStatus, _policy.RequiredApprovalStatus, StringComparison.OrdinalIgnoreCase))
            return new(false, "This warehouse account has not been approved yet. Contact the platform admin.");

        // 4. Save the session (tokens are encrypted by the store).
        await _store.SaveAsync(new StoredSession(
            string.IsNullOrWhiteSpace(d.User.Email) ? email : d.User.Email,
            d.User.Id.ToString(),
            d.AccessToken,
            d.RefreshToken,
            ToUtcOffset(d.AccessTokenExpiresAtUtc)), ct);

        return new(true, "Signed in successfully.");
    }

    private static DateTimeOffset ToUtcOffset(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => new DateTimeOffset(value),
        DateTimeKind.Local => new DateTimeOffset(value.ToUniversalTime()),
        _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))
    };

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256) return false;
        try { return new MailAddress(email).Address == email; }
        catch (FormatException) { return false; }
    }
}