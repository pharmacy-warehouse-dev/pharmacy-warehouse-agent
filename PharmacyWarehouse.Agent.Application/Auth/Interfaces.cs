using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Auth;

public enum AuthFailure { None, Validation, InvalidCredentials, Network, Server, AccountUnavailable }

public sealed record AuthApiResult(bool Succeeded, AuthFailure Failure, string Message, LoginResponseDto? Data);

public interface IAuthApi
{
    Task<AuthApiResult> LoginAsync(LoginRequestDto request, CancellationToken ct);
}

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedValue);
}

public sealed record StoredSession(
    string Email,
    string UserId,
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAt);

public interface ISessionStore
{
    Task SaveAsync(StoredSession session, CancellationToken ct);
    Task<StoredSession?> GetAsync(CancellationToken ct);
}