using System;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RGB.NET.Devices.PicoPi;

namespace RGB.NET.Devices.Tests.PicoPi;

[TestClass]
public class GuardedUsbContextTest
{
    #region Methods

    [TestMethod]
    public void FailedInitializationDoesntThrowInTheFinalizer()
    {
        if (!TryCreate()) Assert.Inconclusive("libusb is available, so the context does not fail.");

        // an exception on the finalizer-thread would end the test run
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // the context is created in its own frame, so nothing keeps it alive
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryCreate()
    {
        try
        {
            using GuardedUsbContext context = new();
            return false;
        }
        catch (DllNotFoundException)
        {
            return true;
        }
    }

    #endregion
}
