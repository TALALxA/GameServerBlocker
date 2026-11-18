using System.Security.Cryptography.X509Certificates;

namespace GameServerBlocker.Infrastructure.Locators;

/// <summary>
/// Verifies optional PE Authenticode publisher signatures for candidate game executables.
/// </summary>
internal static class AuthenticodeVerifier
{
#pragma warning disable SYSLIB0057 // X509Certificate.CreateFromSignedFile is required for reading PE Authenticode signers
    public static bool IsUnsignedOrSignedBy(string path, params string[] allowedPublishers)
    {
        try
        {
            using var cert = X509Certificate.CreateFromSignedFile(path);
            if (cert == null)
                return true;

            var subject = cert.Subject ?? string.Empty;
            foreach (var publisher in allowedPublishers)
            {
                if (subject.Contains(publisher, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
        catch
        {
            // Unsigned binaries or unsupported signature formats fall back to filename validation
            return true;
        }
    }
#pragma warning restore SYSLIB0057
}
