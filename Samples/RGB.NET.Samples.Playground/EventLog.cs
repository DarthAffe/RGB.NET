using System;
using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RGB.NET.Samples.Playground;

/// <summary>
/// Represents a list of the latest events. It can be written from any thread.
/// </summary>
internal sealed class EventLog : UserControl
{
    #region Constants

    private const int MAX_ENTRIES = 500;
    private const string TIME_FORMAT = "HH:mm:ss.fff";

    #endregion

    #region Properties & Fields

    private readonly ObservableCollection<string> _entries = [];
    private readonly ListBox _list;

    private string? _lastGroup;
    private int _repeats;

    #endregion

    #region Constructors

    public EventLog()
    {
        _list = new ListBox { ItemsSource = _entries, FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"), FontSize = 12 };
        _list.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>()) { Setters = { new Setter(PaddingProperty, new Thickness(8, 1)) } });
        Content = _list;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds an entry.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="group">Entries of the same group directly after each other are merged into one, e.g. the layout changes while a device is dragged.</param>
    public void Add(string message, string? group = null)
    {
        // The time is taken here, events of other threads are only shown later
        string entry = $"{DateTime.Now.ToString(TIME_FORMAT, CultureInfo.InvariantCulture)}  {message}";
        if (Dispatcher.UIThread.CheckAccess())
            Append(entry, group);
        else
            Dispatcher.UIThread.Post(() => Append(entry, group));
    }

    private void Append(string entry, string? group)
    {
        // Entries posted from other threads can be older than the last one, they are sorted in by their time
        int index = _entries.Count;
        while ((index > 0) && (string.CompareOrdinal(_entries[index - 1], 0, entry, 0, TIME_FORMAT.Length) > 0))
            index--;

        if ((index == _entries.Count) && (group != null) && (group == _lastGroup) && (_entries.Count > 0))
            _entries[^1] = $"{entry} (x{++_repeats})";
        else
        {
            if (index == _entries.Count)
            {
                _lastGroup = group;
                _repeats = 1;
            }

            _entries.Insert(index, entry);
            if (_entries.Count > MAX_ENTRIES)
                _entries.RemoveAt(0);
        }

        _list.ScrollIntoView(_entries.Count - 1);
    }

    #endregion
}
