using System;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RGB.NET.Devices.Tests.PhilipsHue;

/// <summary>
/// The certificates of the fake bridges. No fake can be signed by the roots of the bridges, so the tests trust a root of their own.
/// </summary>
internal static class TestHueCertificates
{
    #region Properties & Fields

    private static readonly Lazy<(X509Certificate2 Root, X509Certificate2 Bridge, X509Certificate2 Untrusted)> _certificates = new(Create);

    /// <summary>
    /// Gets the root the provider is told to trust.
    /// </summary>
    public static X509Certificate2Collection Roots => [_certificates.Value.Root];

    /// <summary>
    /// Gets the certificate of a bridge, signed by the root. Like a real bridge it names the bridge id, not the address.
    /// </summary>
    public static X509Certificate2 Bridge => _certificates.Value.Bridge;

    /// <summary>
    /// Gets a certificate with the same name that is signed by itself.
    /// </summary>
    public static X509Certificate2 Untrusted => _certificates.Value.Untrusted;

    #endregion

    #region Methods

    private static (X509Certificate2, X509Certificate2, X509Certificate2) Create()
    {
        DateTimeOffset notBefore = DateTimeOffset.UtcNow.AddDays(-1);
        DateTimeOffset notAfter = DateTimeOffset.UtcNow.AddDays(30);

        using ECDsa rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest rootRequest = new("C=NL, O=RGB.NET Test, CN=test-root-bridge", rootKey, HashAlgorithmName.SHA256);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        rootRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(rootRequest.PublicKey, false));
        using X509Certificate2 rootWithKey = rootRequest.CreateSelfSigned(notBefore, notAfter);
        X509Certificate2 root = X509CertificateLoader.LoadCertificate(rootWithKey.RawData);

        X509Certificate2 bridge = CreateServerCertificate(rootWithKey, notBefore, notAfter);
        X509Certificate2 untrusted = CreateServerCertificate(null, notBefore, notAfter);
        return (root, bridge, untrusted);
    }

    private static X509Certificate2 CreateServerCertificate(X509Certificate2 issuer, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new($"C=NL, O=RGB.NET Test, CN={TestPhilipsHue.BRIDGE_ID}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));

        using X509Certificate2 certificate = issuer == null
                                                 ? request.CreateSelfSigned(notBefore, notAfter)
                                                 : request.Create(issuer, notBefore, notAfter, RandomNumberGenerator.GetBytes(8)).CopyWithPrivateKey(key);

        // The TLS of Windows cannot use a key that only lives in memory
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null);
    }

    #endregion
}
