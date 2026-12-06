using System;
using System.Globalization;

namespace RGB.NET.Core.Tests;

/// <summary>
/// Sets the current culture until it is disposed.
/// </summary>
internal sealed class TestCulture : IDisposable
{
    #region Properties & Fields

    private readonly CultureInfo _previous;

    #endregion

    #region Constructors

    public TestCulture(string name)
    {
        _previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
    }

    #endregion

    #region Methods

    public void Dispose() => CultureInfo.CurrentCulture = _previous;

    #endregion
}
