using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using PharmacyWarehouse.Agent.Application.Auth;

namespace PharmacyWarehouse.Agent.Infrastructure.Persistence;

public sealed class SqliteSessionStore : ISessionStore
{
    private readonly ISecretProtector _secrets;
    public SqliteSessionStore(ISecretProtector secrets) => _secrets = secrets;

    public async Task SaveAsync(StoredSession s, CancellationToken ct)
    {
        await using var conn = SqliteDatabaseInitializer.Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AgentSettings (Id, Email, UserId, EncryptedBackendToken, BackendTokenExpiresAt, EncryptedRefreshToken, UpdatedAt)
            VALUES (1, @email, @uid, @tok, @exp, @ref, @now)
            ON CONFLICT(Id) DO UPDATE SET
                Email = excluded.Email,
                UserId = excluded.UserId,
                EncryptedBackendToken = excluded.EncryptedBackendToken,
                BackendTokenExpiresAt = excluded.BackendTokenExpiresAt,
                EncryptedRefreshToken = excluded.EncryptedRefreshToken,
                UpdatedAt = excluded.UpdatedAt;
            """;
        cmd.Parameters.AddWithValue("@email", s.Email);
        cmd.Parameters.AddWithValue("@uid", s.UserId);
        cmd.Parameters.AddWithValue("@tok", _secrets.Protect(s.AccessToken));
        cmd.Parameters.AddWithValue("@exp", s.AccessTokenExpiresAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("@ref", _secrets.Protect(s.RefreshToken));
        cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<StoredSession?> GetAsync(CancellationToken ct)
    {
        await using var conn = SqliteDatabaseInitializer.Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Email, UserId, EncryptedBackendToken, BackendTokenExpiresAt, EncryptedRefreshToken
            FROM AgentSettings WHERE Id = 1;
            """;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct) || r.IsDBNull(2) || r.IsDBNull(4)) return null;

        return new StoredSession(
            r.GetString(0),
            r.GetString(1),
            _secrets.Unprotect(r.GetString(2)),
            _secrets.Unprotect(r.GetString(4)),
            DateTimeOffset.Parse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }
}