using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PharmacyWarehouse.Agent.Application.Auth;

public sealed record LoginRequestDto(string EmailOrPhone, string Password);

public sealed class LoginResponseDto
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; init; }
    public ResponseUserDto? User { get; init; }
}

public sealed class ResponseUserDto
{
    public Guid Id { get; init; }
    public int PublicId { get; init; }
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;

    /// <summary>UserType enum, read as text whether it arrives as a number or a name.</summary>
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? AccountType { get; init; }

    /// <summary>ApprovalState enum, read as text whether it arrives as a number or a name.</summary>
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string? ApprovalStatus { get; init; }

    public bool IsActiveUser { get; init; }
}

/// <summary>Success body: { statusCode, message, data }.</summary>
public sealed class ApiResponse<T>
{
    public int StatusCode { get; init; }
    public string? Message { get; init; }
    public T? Data { get; init; }
}

/// <summary>Failure body: { statusCode, message, errors }.</summary>
public sealed class ApiErrorBody
{
    public int StatusCode { get; init; }
    public string? Message { get; init; }
    public JsonElement? Errors { get; init; }
}

/// <summary>Reads a JSON string or number as a string, so enum values work either way.</summary>
public sealed class FlexibleStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out var l)
                ? l.ToString(CultureInfo.InvariantCulture)
                : reader.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            _ => null
        };

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}