using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.IdentityModel.Tokens;

namespace CodeBrix.VideoEncoding.StreamServer.Access;

/// <summary>Reads public keys from PEM text or PEM files.</summary>
internal static class PublicKeyFile
{
    /// <exception cref="FormatException">There is no usable public key.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static List<SecurityKey> Read(string pemOrPath, string baseFolder)
    {
        string pem = pemOrPath;
        if (!pem.Contains("-----BEGIN ", StringComparison.Ordinal))
            pem = File.ReadAllText(baseFolder == null ? pemOrPath : Path.Combine(baseFolder, pemOrPath));
        if (pem.Contains("PRIVATE KEY-----", StringComparison.Ordinal))
            throw new FormatException("This is a private key. Only the public key belongs here; the private one stays with whoever signs.");
        List<SecurityKey> keys = new List<SecurityKey>();
        ReadOnlySpan<char> rest = pem;
        while (PemEncoding.TryFind(rest, out PemFields fields))
        {
            keys.Add(Import(rest[fields.Location].ToString(), rest[fields.Label].ToString()));
            rest = rest[fields.Location.End..];
        }

        return keys.Count > 0 ? keys : throw new FormatException("There is no public key in PEM format here.");
    }

    private static SecurityKey Import(string pem, string label)
    {
        try
        {
            if (label == "CERTIFICATE")
            {
                using X509Certificate2 certificate = X509Certificate2.CreateFromPem(pem);
                if (certificate.GetECDsaPublicKey() is ECDsa fromCertificate) return new ECDsaSecurityKey(fromCertificate);
                return new RsaSecurityKey(certificate.GetRSAPublicKey() ?? throw new FormatException("The certificate has neither an RSA nor an EC key."));
            }

            RSA rsa = RSA.Create();
            try
            {
                rsa.ImportFromPem(pem);
                return new RsaSecurityKey(rsa);
            }
            catch (Exception e) when (e is CryptographicException or ArgumentException && label == "PUBLIC KEY")
            {
                rsa.Dispose();
                ECDsa ec = ECDsa.Create();
                ec.ImportFromPem(pem);
                return new ECDsaSecurityKey(ec);
            }
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            throw new FormatException("This public key is neither an RSA nor an EC key.", e);
        }
    }
}
