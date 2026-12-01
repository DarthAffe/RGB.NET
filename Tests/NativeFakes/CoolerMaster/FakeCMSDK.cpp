// A fake of the Cooler Master SDK. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug devices and look at their LEDs.
// Cooler Master doesn't offer the SDK anymore, the declarations are the ones the provider was written against.

#include <mutex>

#include "../FakeExport.h"

namespace
{
    const int MAX_LED_ROW = 8;
    const int MAX_LED_COLUMN = 24;
    const int DEVICE_COUNT = 32;

    struct KEY_COLOR
    {
        unsigned char r;
        unsigned char g;
        unsigned char b;
    };

    struct COLOR_MATRIX
    {
        KEY_COLOR KeyColor[MAX_LED_ROW][MAX_LED_COLUMN];
    };

    struct Device
    {
        bool isPlugged = false;
        int layout = 0;
        bool isControlled = false;
        COLOR_MATRIX colors = {};
    };

    std::recursive_mutex _lock;
    int _version = 1;
    int _uncontrolledWrites = 0;
    Device _devices[DEVICE_COUNT];

    // the default device (-1) isn't a device of its own
    Device *Find(int devIndex) { return (devIndex >= 0) && (devIndex < DEVICE_COUNT) ? &_devices[devIndex] : nullptr; }

    Device *FindPlugged(int devIndex)
    {
        Device *device = Find(devIndex);
        return (device != nullptr) && device->isPlugged ? device : nullptr;
    }
}

// ---------------------------------------------------------------- SDK

FAKE_EXPORT int GetCM_SDK_DllVer()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _version;
}

FAKE_EXPORT bool IsDevicePlug(int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return FindPlugged(devIndex) != nullptr;
}

FAKE_EXPORT int GetDeviceLayout(int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = FindPlugged(devIndex);
    return device != nullptr ? device->layout : 0;
}

FAKE_EXPORT bool EnableLedControl(bool bEnable, int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = FindPlugged(devIndex);
    if (device == nullptr) return false;

    device->isControlled = bEnable;
    return true;
}

// the matrix is passed by value like in the SDK
FAKE_EXPORT bool SetAllLedColor(COLOR_MATRIX colorMatrix, int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = FindPlugged(devIndex);
    if (device == nullptr) return false;

    // the device shows its own effect while it isn't controlled
    if (!device->isControlled)
    {
        _uncontrolledWrites++;
        return false;
    }

    device->colors = colorMatrix;
    return true;
}

// ---------------------------------------------------------------- control of the tests

// forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _version = 1;
    _uncontrolledWrites = 0;
    for (Device &device : _devices)
        device = Device();
}

FAKE_EXPORT void Fake_SetVersion(int version)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _version = version;
}

// plugs a device in with the specified physical layout, a plugged one only gets the layout
FAKE_EXPORT void Fake_Plug(int devIndex, int layout)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(devIndex);
    if (device == nullptr) return;

    device->isPlugged = true;
    device->layout = layout;
}

// unplugs the device, it loses its colors and the control
FAKE_EXPORT void Fake_Unplug(int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(devIndex);
    if (device != nullptr)
        *device = Device();
}

// turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    for (Device &device : _devices)
        device.colors = {};
}

// the number of LEDs of the device with the specified color
FAKE_EXPORT int Fake_CountColor(int devIndex, int red, int green, int blue)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(devIndex);
    if (device == nullptr) return 0;

    int count = 0;
    for (const KEY_COLOR(&row)[MAX_LED_COLUMN] : device->colors.KeyColor)
        for (const KEY_COLOR &color : row)
            if ((color.r == red) && (color.g == green) && (color.b == blue))
                count++;

    return count;
}

FAKE_EXPORT int Fake_IsControlled(int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(devIndex);
    return (device != nullptr) && device->isControlled ? 1 : 0;
}

// the number of writes to devices that weren't controlled
FAKE_EXPORT int Fake_GetUncontrolledWrites()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _uncontrolledWrites;
}
