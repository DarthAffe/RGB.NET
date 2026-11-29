using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace RGB.NET.Core.Tests.TestDevices;

/// <summary>
/// A library every test machine has, standing in for a vendor SDK.
/// </summary>
internal static class TestNativeLibrary
{
    private static readonly string[] LIBC_PATHS = ["/lib/x86_64-linux-gnu/libc.so.6", "/lib/aarch64-linux-gnu/libc.so.6", "/lib64/libc.so.6", "/usr/lib64/libc.so.6", "/usr/lib/libc.so.6"];

    public static (string Path, string Export) Get()
    {
        if (OperatingSystem.IsWindows())
            return (Path.Combine(Environment.SystemDirectory, "kernel32.dll"), "GetCurrentProcessId");

        if (OperatingSystem.IsLinux())
        {
            string libc = LIBC_PATHS.FirstOrDefault(File.Exists);
            if (libc != null)
                return (libc, "getpid");
        }

        Assert.Inconclusive("There is no known system library on this platform.");
        return default;
    }
}
