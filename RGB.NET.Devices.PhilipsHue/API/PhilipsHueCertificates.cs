using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace RGB.NET.Devices.PhilipsHue;

/// <summary>
/// Contains the root certificates the certificates of the bridges are signed with.
/// </summary>
/// <remarks>
/// A bridge is addressed by its IP or a local name, which its certificate does not name. So the certificate is trusted if it is signed by one of the roots, whatever name it has.
/// </remarks>
internal static class PhilipsHueCertificates
{
    #region Constants

    // Philips Hue "root-bridge", valid from 2017 to 2038, SHA-256 F0:BD:8E:65:09:E8:2F:77:4D:63:BC:00:9D:53:88:C9:69:FE:3D:CF:7D:6D:54:1D:63:51:B7:2B:89:8D:8A:CF
    private const string ROOT_BRIDGE = """
                                       -----BEGIN CERTIFICATE-----
                                       MIICMjCCAdigAwIBAgIUO7FSLbaxikuXAljzVaurLXWmFw4wCgYIKoZIzj0EAwIw
                                       OTELMAkGA1UEBhMCTkwxFDASBgNVBAoMC1BoaWxpcHMgSHVlMRQwEgYDVQQDDAty
                                       b290LWJyaWRnZTAiGA8yMDE3MDEwMTAwMDAwMFoYDzIwMzgwMTE5MDMxNDA3WjA5
                                       MQswCQYDVQQGEwJOTDEUMBIGA1UECgwLUGhpbGlwcyBIdWUxFDASBgNVBAMMC3Jv
                                       b3QtYnJpZGdlMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjNw2tx2AplOf9x86
                                       aTdvEcL1FU65QDxziKvBpW9XXSIcibAeQiKxegpq8Exbr9v6LBnYbna2VcaK0G22
                                       jOKkTqOBuTCBtjAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBhjAdBgNV
                                       HQ4EFgQUZ2ONTFrDT6o8ItRnKfqWKnHFGmQwdAYDVR0jBG0wa4AUZ2ONTFrDT6o8
                                       ItRnKfqWKnHFGmShPaQ7MDkxCzAJBgNVBAYTAk5MMRQwEgYDVQQKDAtQaGlsaXBz
                                       IEh1ZTEUMBIGA1UEAwwLcm9vdC1icmlkZ2WCFDuxUi22sYpLlwJY81Wrqy11phcO
                                       MAoGCCqGSM49BAMCA0gAMEUCIEBYYEOsa07TH7E5MJnGw557lVkORgit2Rm1h3B2
                                       sFgDAiEA1Fj/C3AN5psFMjo0//mrQebo0eKd3aWRx+pQY08mk48=
                                       -----END CERTIFICATE-----
                                       """;

    // Signify Hue "Hue Root CA 01", valid from 2025 to 2050, SHA-256 D8:B8:94:48:B2:AF:8E:16:76:18:5A:C0:72:19:EE:9D:CB:C8:F0:1C:12:2A:02:6A:2A:4B:7B:5C:FE:03:28:B8
    private const string HUE_ROOT_CA_01 = """
                                          -----BEGIN CERTIFICATE-----
                                          MIIBzDCCAXOgAwIBAgICEAAwCgYIKoZIzj0EAwIwPDELMAkGA1UEBhMCTkwxFDAS
                                          BgNVBAoMC1NpZ25pZnkgSHVlMRcwFQYDVQQDDA5IdWUgUm9vdCBDQSAwMTAgFw0y
                                          NTAyMjUwMDAwMDBaGA8yMDUwMTIzMTIzNTk1OVowPDELMAkGA1UEBhMCTkwxFDAS
                                          BgNVBAoMC1NpZ25pZnkgSHVlMRcwFQYDVQQDDA5IdWUgUm9vdCBDQSAwMTBZMBMG
                                          ByqGSM49AgEGCCqGSM49AwEHA0IABFfOO0jfSAUXGQ9kjEDzyBrcMQ3ItyA5krE+
                                          cyvb1Y3xFti7KlAad8UOnAx0FBLn7HZrlmIwm1QnX0fK3LPM13mjYzBhMB0GA1Ud
                                          DgQWBBTF1pSpsCASX/z0VHLigxU2CAaqoTAfBgNVHSMEGDAWgBTF1pSpsCASX/z0
                                          VHLigxU2CAaqoTAPBgNVHRMBAf8EBTADAQH/MA4GA1UdDwEB/wQEAwIBBjAKBggq
                                          hkjOPQQDAgNHADBEAiAk7duT+IHbOGO4UUuGLAEpyYejGZK9Z7V9oSfnvuQ5BQIg
                                          IYSgwwxHXm73/JgcU9lAM6c8Bmu3UE3kBIUwBs1qXFw=
                                          -----END CERTIFICATE-----
                                          """;

    #endregion

    #region Methods

    /// <summary>
    /// Gets the root certificates of the bridges.
    /// </summary>
    /// <returns>A new collection with the roots.</returns>
    internal static X509Certificate2Collection GetRoots()
        => [X509Certificate2.CreateFromPem(ROOT_BRIDGE), X509Certificate2.CreateFromPem(HUE_ROOT_CA_01)];

    /// <summary>
    /// Checks if the specified certificate of a bridge is signed by one of the specified roots.
    /// </summary>
    /// <param name="certificate">The certificate the bridge presented.</param>
    /// <param name="chain">The chain built for the certificate, its other certificates can be the intermediates the bridge sent.</param>
    /// <param name="errors">The errors found by the default validation.</param>
    /// <param name="roots">The trusted roots.</param>
    /// <returns><c>true</c> if the certificate is trusted; otherwise, <c>false</c>.</returns>
    internal static bool IsTrusted(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors, X509Certificate2Collection roots)
    {
        if ((certificate is not X509Certificate2 bridgeCertificate) || errors.HasFlag(SslPolicyErrors.RemoteCertificateNotAvailable)) return false;

        using X509Chain customChain = new();
        customChain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        customChain.ChainPolicy.CustomTrustStore.AddRange(roots);

        // The roots have no revocation lists
        customChain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        if (chain != null)
            foreach (X509ChainElement element in chain.ChainElements)
                if (!element.Certificate.Equals(bridgeCertificate))
                    customChain.ChainPolicy.ExtraStore.Add(element.Certificate);

        return customChain.Build(bridgeCertificate);
    }

    #endregion
}
