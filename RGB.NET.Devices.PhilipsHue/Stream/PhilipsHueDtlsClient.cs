using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents the DTLS client of the stream, the bridge accepts DTLS 1.2 with a pre-shared key and one cipher suite.
/// </summary>
/// <remarks>
/// The identity is the application key, the key is the client key.
/// </remarks>
internal sealed class PhilipsHueDtlsClient : PskTlsClient
{
    #region Constants

    /// <summary>
    /// The time the handshake may take, in milliseconds.
    /// </summary>
    internal const int HANDSHAKE_TIMEOUT = 5000;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PhilipsHueDtlsClient"/> class.
    /// </summary>
    /// <param name="applicationKey">The application key.</param>
    /// <param name="clientKey">The decoded client key.</param>
    internal PhilipsHueDtlsClient(string applicationKey, byte[] clientKey)
        : base(new BcTlsCrypto(), new BasicTlsPskIdentity(applicationKey, clientKey))
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ProtocolVersion[] GetSupportedVersions() => ProtocolVersion.DTLSv12.Only();

    /// <inheritdoc />
    protected override int[] GetSupportedCipherSuites() => [CipherSuite.TLS_PSK_WITH_AES_128_GCM_SHA256];

    /// <inheritdoc />
    public override int GetHandshakeTimeoutMillis() => HANDSHAKE_TIMEOUT;

    #endregion
}
