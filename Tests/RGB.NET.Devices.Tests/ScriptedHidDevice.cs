using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using HidSharp;
using RGB.NET.HID;

namespace RGB.NET.Devices.Tests;

/// <summary>
/// The HID-devices the providers find instead of the ones of this machine, from its creation until it is disposed.
/// </summary>
internal sealed class TestHidDeviceList : IHidDeviceList, IDisposable
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly List<HidDevice> _devices = [];
    private readonly IDisposable _scope;

    private int _enumerations;
    /// <summary>
    /// Gets the number of times the devices were listed, every snapshot of a watcher lists them.
    /// </summary>
    public int Enumerations => Volatile.Read(ref _enumerations);

    #endregion

    #region Constructors

    public TestHidDeviceList()
    {
        _scope = HidDeviceLists.Replace(this);
    }

    #endregion

    #region Events

    public event EventHandler Changed;

    #endregion

    #region Methods

    public IEnumerable<HidDevice> GetHidDevices()
    {
        Interlocked.Increment(ref _enumerations);
        lock (_lock)
            return [.. _devices];
    }

    /// <summary>
    /// Plugs the specified device in and tells the watchers.
    /// </summary>
    public void Add(HidDevice device)
    {
        lock (_lock)
            _devices.Add(device);

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Unplugs the specified device and tells the watchers.
    /// </summary>
    public void Remove(HidDevice device)
    {
        lock (_lock)
            _devices.Remove(device);

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Tells the watchers that something else was plugged in or out.
    /// </summary>
    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// Gives the providers the devices of this machine again.
    /// </summary>
    public void Dispose() => _scope.Dispose();

    #endregion
}

/// <summary>
/// A HID-interface answering the reports written to it like the firmware of the device. Its streams fail once it is unplugged.
/// </summary>
internal abstract class ScriptedHidDevice(int vendorId, int productId, string path, int reportLength, byte[] reportDescriptor = null) : HidDevice
{
    #region Properties & Fields

    private readonly Lock _lock = new();

    /// <summary>
    /// Gets or sets a value indicating whether the device is plugged in. Unplugged it cannot be opened and its open streams fail.
    /// </summary>
    public bool IsPluggedIn
    {
        get { lock (_lock) return field; }
        set { lock (_lock) field = value; }
    } = true;

    private int _openStreams;
    /// <summary>
    /// Gets the number of streams that are not closed yet.
    /// </summary>
    public int OpenStreams { get { lock (_lock) return _openStreams; } }

    private int _openCount;
    /// <summary>
    /// Gets the number of times the device was opened.
    /// </summary>
    public int OpenCount { get { lock (_lock) return _openCount; } }

    public override string DevicePath => path;
    public override int VendorID => vendorId;
    public override int ProductID => productId;
    public override int ReleaseNumberBcd => 0;

    #endregion

    #region Methods

    public override string GetFileSystemName() => path;
    public override string GetManufacturer(GetStringFlags flags) => "Test";
    public override string GetProductName(GetStringFlags flags) => "Test";
    public override string GetSerialNumber(GetStringFlags flags) => path;
    public override int GetMaxInputReportLength() => reportLength;
    public override int GetMaxOutputReportLength() => reportLength;
    public override int GetMaxFeatureReportLength() => 0;
    public override byte[] GetRawReportDescriptor() => reportDescriptor ?? [];
    public override bool HasImplementationDetail(Guid detail) => false;

    protected override DeviceStream OpenDeviceDirectly(OpenConfiguration openConfig)
    {
        lock (_lock)
        {
            if (!IsPluggedIn) throw new IOException("The device is not plugged in.");

            _openStreams++;
            _openCount++;
            return new ScriptedStream(this);
        }
    }

    /// <summary>
    /// Handles a report written to the device. It is called under the lock.
    /// </summary>
    /// <param name="report">The report, starting with the report id.</param>
    /// <param name="answers">The reports read next.</param>
    protected abstract void Receive(byte[] report, Queue<byte[]> answers);

    /// <summary>
    /// Runs the specified function under the lock, for reading the state of the device.
    /// </summary>
    protected T Read<T>(Func<T> read)
    {
        lock (_lock)
            return read();
    }

    private void Write(Queue<byte[]> answers, byte[] report)
    {
        lock (_lock)
        {
            if (!IsPluggedIn) throw new IOException("The device was removed.");

            Receive(report, answers);
        }
    }

    private int Read(Queue<byte[]> answers, byte[] buffer, int offset, int count)
    {
        lock (_lock)
        {
            if (!IsPluggedIn) throw new IOException("The device was removed.");
            if (!answers.TryDequeue(out byte[] answer)) throw new TimeoutException("The device did not answer.");

            int length = Math.Min(answer.Length, count);
            answer.AsSpan(0, length).CopyTo(buffer.AsSpan(offset));
            return length;
        }
    }

    private void Close()
    {
        lock (_lock)
            _openStreams--;
    }

    #endregion

    private sealed class ScriptedStream(ScriptedHidDevice device) : HidStream(device)
    {
        #region Properties & Fields

        private readonly Queue<byte[]> _answers = new();
        private bool _isClosed;

        public override int ReadTimeout { get; set; }
        public override int WriteTimeout { get; set; }

        #endregion

        #region Methods

        public override void Write(byte[] buffer, int offset, int count) => device.Write(_answers, buffer[offset..(offset + count)]);
        public override int Read(byte[] buffer, int offset, int count) => device.Read(_answers, buffer, offset, count);

        public override void GetFeature(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void SetFeature(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override IAsyncResult BeginRead(byte[] buffer, int offset, int count, AsyncCallback callback, object state) => throw new NotSupportedException();
        public override int EndRead(IAsyncResult asyncResult) => throw new NotSupportedException();
        public override IAsyncResult BeginWrite(byte[] buffer, int offset, int count, AsyncCallback callback, object state) => throw new NotSupportedException();
        public override void EndWrite(IAsyncResult asyncResult) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_isClosed)
            {
                _isClosed = true;
                device.Close();
            }

            base.Dispose(disposing);
        }

        #endregion
    }
}
