using System;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.DynamicLighting;

namespace RGB.NET.Devices.Tests.DynamicLighting;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
public class ProxyPipeTest
{
    #region Constants

    private static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(1);

    #endregion

    #region Tests

    [TestMethod]
    public async Task APipeOfAnotherUserIsRefused()
    {
        await using TestDynamicLightingProxy proxy = new();

        // The test pipe belongs to the user running the tests, any other user stands in for a process that took the name
        SecurityIdentifier other = new(WellKnownSidType.LocalSystemSid, null);
        IOException exception = Assert.ThrowsExactly<IOException>(() => ProxyPipe.Connect(proxy.PipeName, TIMEOUT, TIMEOUT, other, CancellationToken.None));
        Assert.Contains("belongs to another user", exception.Message);

        using ProxyPipe pipe = ProxyPipe.Connect(proxy.PipeName, TIMEOUT, TIMEOUT, CancellationToken.None);
    }

    #endregion
}
