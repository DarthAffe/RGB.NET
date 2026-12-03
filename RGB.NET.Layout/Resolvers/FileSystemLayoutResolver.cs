// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RGB.NET.Core;

namespace RGB.NET.Layout;

/// <inheritdoc />
/// <summary>
/// Represents a resolver loading layouts from files named after the device.
/// </summary>
/// <remarks>
/// Loaded files are cached until they change. Files that can't be loaded are logged once per change and resolve to <c>null</c>.
/// </remarks>
public sealed class FileSystemLayoutResolver : ILayoutResolver
{
    #region Constants

    /// <summary>
    /// The default pattern "{Manufacturer}/{DeviceType}/{Model}.xml".
    /// </summary>
    public const string DEFAULT_PATTERN = "{Manufacturer}/{DeviceType}/{Model}.xml";

    // the characters Windows doesn't allow in file names, used on every OS so a device maps to the same file everywhere
    private const string INVALID_FILE_NAME_CHARS = "\"<>|:*?\\/";

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Dictionary<string, CacheEntry> _cache = [];
    private readonly ILogger _logger;

    /// <summary>
    /// Gets the full path of the directory the pattern is relative to.
    /// </summary>
    public string Root { get; }

    /// <summary>
    /// Gets the pattern of the file paths relative to <see cref="Root"/>.
    /// </summary>
    public string Pattern { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="FileSystemLayoutResolver"/> class.
    /// </summary>
    /// <param name="root">The directory the pattern is relative to.</param>
    /// <param name="pattern">
    /// The pattern of the file paths relative to <paramref name="root"/>.
    /// "{Manufacturer}", "{DeviceType}" and "{Model}" are replaced with the values of the <see cref="IRGBDevice.DeviceInfo"/>,
    /// characters that aren't allowed in file names are replaced with '-'.
    /// </param>
    /// <param name="loggerFactory">The logger factory used to report files that can't be loaded.</param>
    public FileSystemLayoutResolver(string root, string pattern = DEFAULT_PATTERN, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        this.Root = Path.GetFullPath(root);
        this.Pattern = pattern;
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<FileSystemLayoutResolver>();
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// Devices with an empty value for a placeholder used in the pattern have no layout.
    /// </remarks>
    public DeviceLayout? Resolve(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        string? path = GetPath(device.DeviceInfo);
        if (path == null) return null;

        FileInfo file = new(path);
        if (!file.Exists) return null;

        DateTime lastWriteTime = file.LastWriteTimeUtc;
        lock (_lock)
        {
            if (_cache.TryGetValue(path, out CacheEntry? entry) && (entry.LastWriteTime == lastWriteTime))
                return entry.Layout;

            if (!DeviceLayoutSerializer.TryLoad(path, out DeviceLayout? layout, out LayoutError? error))
                _logger.LayoutLoadFailed(path, error);

            _cache[path] = new CacheEntry(lastWriteTime, layout);
            return layout;
        }
    }

    private string? GetPath(IRGBDeviceInfo deviceInfo)
    {
        string relativePath = Pattern;
        if (!TryReplace(ref relativePath, "{Manufacturer}", deviceInfo.Manufacturer)
         || !TryReplace(ref relativePath, "{DeviceType}", deviceInfo.DeviceType.ToString())
         || !TryReplace(ref relativePath, "{Model}", deviceInfo.Model))
            return null;

        return Path.GetFullPath(Path.Combine(Root, relativePath));
    }

    private static bool TryReplace(ref string pattern, string placeholder, string? value)
    {
        if (!pattern.Contains(placeholder, StringComparison.Ordinal)) return true;
        if (string.IsNullOrWhiteSpace(value)) return false;

        pattern = pattern.Replace(placeholder, ToFileName(value), StringComparison.Ordinal);
        return true;
    }

    private static string ToFileName(string value)
    {
        // a value of only dots would point to a parent directory
        if (value.AsSpan().TrimStart('.').IsEmpty)
            return new string('-', value.Length);

        return string.Create(value.Length, value, static (span, value) =>
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                span[i] = ((c < ' ') || INVALID_FILE_NAME_CHARS.Contains(c)) ? '-' : c;
            }
        });
    }

    #endregion

    #region Data

    private sealed record CacheEntry(DateTime LastWriteTime, DeviceLayout? Layout);

    #endregion
}
