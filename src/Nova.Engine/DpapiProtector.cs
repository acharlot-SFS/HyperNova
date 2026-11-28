using System.Security.Cryptography;
using Nova.Core.Data;

namespace Nova.Engine;

/// <summary>Encrypts Nova's files so that only your Windows account can read them.</summary>
public sealed class DpapiProtector : IProtector
{
    private static readonly byte[] Entropy = "NovaVoice.v1"u8.ToArray();

    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] cipher) => ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
}
