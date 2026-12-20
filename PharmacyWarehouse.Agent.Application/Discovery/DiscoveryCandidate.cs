using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Discovery;

/// <summary>Whether the thing we found is running right now (services) or just present (files).</summary>
public enum CandidateState
{
    Running,
    Stopped,
    FileFound
}

/// <summary>Do we know if a username/password is needed? Discovery often can't tell.</summary>
public enum CredentialRequirement
{
    Unknown,
    Required,
    NotRequired
}

/// <summary>
/// One discovered source: a SQL Server instance, a MySQL service, or an Access file.
/// It is NOT a connection: no connection string, no credentials, no database name.
/// </summary>
public sealed record DiscoveryCandidate(
    DatabaseProvider Provider,
    string DisplayName,
    string Location,
    CandidateState State,
    CredentialRequirement Credentials)
{
    /// <summary>Used to remove duplicates (same provider + same location, case-insensitive).</summary>
    public string Key => $"{Provider}|{Location.Trim().ToUpperInvariant()}";
}