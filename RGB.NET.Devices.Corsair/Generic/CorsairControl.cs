using System;
using System.Collections.Generic;
using System.Threading;
using RGB.NET.Devices.Corsair.Native;

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// Represents the control over the iCUE devices. Devices connected to a channel share the control with their controller,
/// so it's requested for the first device of an iCUE device and released after the last one is gone.
/// </summary>
internal sealed class CorsairControl
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly CorsairAccessLevel _accessLevel;

    // the number of devices using an iCUE device, by its SDK id
    private readonly Dictionary<string, int> _users = new(StringComparer.Ordinal);

    // the iCUE devices controlled in the current session
    private readonly HashSet<string> _controlled = new(StringComparer.Ordinal);

    private _CUESDK? _sdk;
    private bool _isReleased;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairControl"/> class.
    /// </summary>
    /// <param name="accessLevel">The access level that is requested.</param>
    internal CorsairControl(CorsairAccessLevel accessLevel)
    {
        this._accessLevel = accessLevel;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts a new session. Nothing is controlled in it yet.
    /// </summary>
    /// <param name="sdk">The connected SDK.</param>
    internal void Connect(_CUESDK sdk)
    {
        lock (_lock)
        {
            _sdk = sdk;
            _controlled.Clear();
        }
    }

    /// <summary>
    /// Ends the session. The SDK releases the control with it.
    /// </summary>
    internal void Disconnect()
    {
        lock (_lock)
        {
            _sdk = null;
            _controlled.Clear();
        }
    }

    /// <summary>
    /// Adds a device using the specified iCUE device and requests the control over it if it's not controlled yet.
    /// </summary>
    /// <param name="sdkDeviceId">The SDK id of the iCUE device.</param>
    /// <exception cref="CUEException">The control couldn't be requested.</exception>
    internal void Acquire(string sdkDeviceId)
    {
        lock (_lock)
        {
            Request(sdkDeviceId);
            _users[sdkDeviceId] = _users.GetValueOrDefault(sdkDeviceId) + 1;
        }
    }

    /// <summary>
    /// Requests the control over the specified iCUE device again if it's not controlled in this session, for example after a device was rebound.
    /// </summary>
    /// <param name="sdkDeviceId">The SDK id of the iCUE device.</param>
    /// <exception cref="CUEException">The control couldn't be requested.</exception>
    internal void Refresh(string sdkDeviceId)
    {
        lock (_lock)
            Request(sdkDeviceId);
    }

    /// <summary>
    /// Marks the specified iCUE device as not controlled, for example after the SDK reported that the control is lost. It's requested again with the next <see cref="Refresh"/>.
    /// </summary>
    /// <param name="sdkDeviceId">The SDK id of the iCUE device.</param>
    internal void Invalidate(string sdkDeviceId)
    {
        lock (_lock)
            _controlled.Remove(sdkDeviceId);
    }

    /// <summary>
    /// Removes a device using the specified iCUE device and releases the control over it if it was the last one.
    /// </summary>
    /// <param name="sdkDeviceId">The SDK id of the iCUE device.</param>
    internal void Release(string sdkDeviceId)
    {
        lock (_lock)
        {
            int users = _users.GetValueOrDefault(sdkDeviceId) - 1;
            if (users > 0)
            {
                _users[sdkDeviceId] = users;
                return;
            }

            _users.Remove(sdkDeviceId);
            if (_controlled.Remove(sdkDeviceId))
                _sdk?.ReleaseControl(_CorsairString.From(sdkDeviceId));
        }
    }

    /// <summary>
    /// Hands the control over all iCUE devices back to iCUE until <see cref="ResumeAll"/> is called.
    /// </summary>
    internal void ReleaseAll()
    {
        lock (_lock)
        {
            _isReleased = true;

            foreach (string sdkDeviceId in _controlled)
                _sdk?.ReleaseControl(_CorsairString.From(sdkDeviceId));
            _controlled.Clear();
        }
    }

    /// <summary>
    /// Takes back the control over all used iCUE devices. If that fails the control stays released.
    /// </summary>
    /// <exception cref="CUEException">The control couldn't be requested.</exception>
    internal void ResumeAll()
    {
        lock (_lock)
        {
            _isReleased = false;
            try
            {
                foreach (string sdkDeviceId in _users.Keys)
                    Request(sdkDeviceId);
            }
            catch
            {
                ReleaseAll();
                throw;
            }
        }
    }

    private void Request(string sdkDeviceId)
    {
        if (_isReleased || (_sdk == null) || _controlled.Contains(sdkDeviceId)) return;

        CorsairError error = _sdk.RequestControl(_CorsairString.From(sdkDeviceId), _accessLevel);
        if (error != CorsairError.Success) throw new CUEException(error, $"Taking the control over the iCUE device '{sdkDeviceId}' failed.");

        _controlled.Add(sdkDeviceId);
    }

    #endregion
}
