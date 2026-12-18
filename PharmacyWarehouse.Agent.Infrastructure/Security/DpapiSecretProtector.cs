using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Security.Cryptography;
using PharmacyWarehouse.Agent.Application.Auth;

namespace PharmacyWarehouse.Agent.Infrastructure.Security;

/// <summary>LocalMachine scope, so the Worker Service (SYSTEM) can later read what the wizard wrote.</summary>
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PharmacyWarehouse.Agent.v1");

    public string Protect(string plaintext) => Convert.ToBase64String(
        ProtectedData.Protect(Encoding.UTF8.GetBytes(plaintext), Entropy, DataProtectionScope.LocalMachine));

    public string Unprotect(string protectedValue) => Encoding.UTF8.GetString(
        ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), Entropy, DataProtectionScope.LocalMachine));
}
