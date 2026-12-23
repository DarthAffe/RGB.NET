// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
/// If the device has a <see cref="IRGBDeviceInfo.UsbId"/>, a JSON layout in the directory of the pattern that lists it in <see cref="DeviceLayout.UsbIds"/> is used first.
/// Then the file of the pattern: if its file name has no extension, "{Model}.json" is used and "{Model}.xml" if there is no JSON file.
/// Without a file for the model, the JSON layouts in the same directory are searched for one that lists the model in
/// <see cref="DeviceLayout.Model"/> or <see cref="DeviceLayout.Models"/>.
/// Of several JSON layouts that fit, the first by file name wins.
/// <para>
/// Loaded files are cached until they change. Files with errors are logged once per change and resolve to <c>null</c>.
/// Files that cannot be read, for example because another program locks them, resolve to <c>null</c> as well, but are tried again every time. They are logged once until they can be read.
/// Layouts in the deprecated XML format are logged once per file.
/// </para>
/// </remarks>
public sealed class FileSystemLayoutResolver : ILayoutResolver
{
    #region Constants

    /// <summary>
    /// The default pattern "{Manufacturer}/{DeviceType}/{Model}", which finds "{Model}.json" and "{Model}.xml".
    /// </summary>
    public const string DEFAULT_PATTERN = "{Manufacturer}/{DeviceType}/{Model}";

    private const string MODEL = "{Model}";

    // The characters Windows does not allow in file names, used on every OS so a device maps to the same file everywhere
    private const string INVALID_FILE_NAME_CHARS = "\"<>|:*?\\/";

    // JSON first, XML layouts are deprecated
    private static readonly string[] EXTENSIONS = [".json", ".xml"];

    private static readonly EnumerationOptions JSON_FILES = new() { MatchType = MatchType.Simple, MatchCasing = MatchCasing.CaseInsensitive, IgnoreInaccessible = true };

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Dictionary<string, CacheEntry> _cache = [];
    private readonly HashSet<string> _legacyFiles = [];
    private readonly HashSet<string> _unreadableFiles = [];
    private readonly ILogger _logger;
    private readonly bool _hasExtension;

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
    /// characters that are not allowed in file names are replaced with '-'.
    /// Without an extension ".json" and then ".xml" is tried.
    /// </param>
    /// <param name="loggerFactory">The logger factory used to report files that cannot be loaded.</param>
    public FileSystemLayoutResolver(string root, string pattern = DEFAULT_PATTERN, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);

        this.Root = Path.GetFullPath(root);
        this.Pattern = pattern;

        // "{Manufacturer}.{Model}" has no extension either
        string extension = Path.GetExtension(pattern);
        this._hasExtension = (extension.Length > 0) && !extension.Contains('{');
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

        IRGBDeviceInfo deviceInfo = device.DeviceInfo;
        string? path = GetPath(deviceInfo);
        if (path == null) return null;

        lock (_lock)
        {
            // The USB id tells variants of a model apart, the model name often does not
            if (deviceInfo.UsbId is UsbId usbId)
            {
                DeviceLayout? byUsbId = Find(Path.GetDirectoryName(path), x => x.UsbIds.Contains(usbId));
                if (byUsbId != null) return byUsbId;
            }

            // The first existing file is used, even if it cannot be loaded
            foreach (string candidate in _hasExtension ? [path] : EXTENSIONS.Select(x => path + x))
            {
                FileInfo file = new(candidate);
                if (file.Exists) return Load(file);
            }

            string model = deviceInfo.Model;
            return Pattern.Contains(MODEL, StringComparison.Ordinal)
                       ? Find(Path.GetDirectoryName(path), x => string.Equals(x.Model, model, StringComparison.OrdinalIgnoreCase) || x.Models.Contains(model, StringComparer.OrdinalIgnoreCase))
                       : null;
        }
    }

    private DeviceLayout? Find(string? directory, Func<DeviceLayout, bool> predicate)
    {
        if ((directory == null) || !Directory.Exists(directory)) return null;

        // Only JSON layouts can list other models and USB ids, the files are cached like the others so only changed ones are loaded again
        foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles("*.json", JSON_FILES).OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            DeviceLayout? layout = Load(file);
            if ((layout != null) && predicate(layout))
                return layout;
        }

        return null;
    }

    private DeviceLayout? Load(FileInfo file)
    {
        string path = file.FullName;
        DateTime lastWriteTime = file.LastWriteTimeUtc;
        if (_cache.TryGetValue(path, out CacheEntry? entry) && (entry.LastWriteTime == lastWriteTime))
            return entry.Layout;

        DeviceLayout? layout = null;
        try
        {
            layout = DeviceLayoutSerializer.Load(path, out bool isXml);
            if (isXml && _legacyFiles.Add(path))
                _logger.LegacyLayoutLoaded(path);
        }
        catch (LayoutException ex)
        {
            _logger.LayoutLoadFailed(path, ex.Error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not cached, unlocking a file does not change it
            if (_unreadableFiles.Add(path))
                _logger.LayoutLoadFailed(path, new LayoutError(ex.Message, path, 0, 0));

            return null;
        }

        _unreadableFiles.Remove(path);
        _cache[path] = new CacheEntry(lastWriteTime, layout);
        return layout;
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

    // Used by the tools as well, so the files they write are found
    internal static string ToFileName(string value)
    {
        // Only dots would point to a parent directory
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

    private sealed record CacheEntry(DateTime LastWriteTime, DeviceLayout? Layout);
}
