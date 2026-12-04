// A fake of the Cooler Master SDK (SDKDLL, distributed as CMSDK), built against its official header. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug devices and look at their LEDs.
// The header declares the functions without exporting them, they are listed in a module definition like in the SDK.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>

#include "SDKDLL.h"

#include <cstring>
#include <mutex>

#include "../FakeExport.h"

namespace
{
    const int DEVICE_COUNT = DEV_MM831 + 1;

    struct Device
    {
        bool isPlugged = false;
        LAYOUT_KEYBOARD layout = LAYOUT_UNINIT;
        bool isControlled = false;
        COLOR_MATRIX colors;

        // The constructors of the SDK do not initialize the colors
        Device() { std::memset(&colors, 0, sizeof(colors)); }
    };

    std::recursive_mutex _lock;
    int _version = 1;
    int _uncontrolledWrites = 0;
    Device _devices[DEVICE_COUNT];

    // The default device is not a device of its own
    Device *Find(int devIndex) { return (devIndex >= 0) && (devIndex < DEVICE_COUNT) ? &_devices[devIndex] : nullptr; }

    Device *FindPlugged(int devIndex)
    {
        Device *device = Find(devIndex);
        return (device != nullptr) && device->isPlugged ? device : nullptr;
    }
}

// ---------------------------------------------------------------- SDK

int GetCM_SDK_DllVer()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _version;
}

bool IsDevicePlug(DEVICE_INDEX devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return FindPlugged(devIndex) != nullptr;
}

LAYOUT_KEYBOARD GetDeviceLayout(DEVICE_INDEX devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = FindPlugged(devIndex);
    return device != nullptr ? device->layout : LAYOUT_UNINIT;
}

// true lets the software control the LEDs, false the firmware
bool EnableLedControl(bool bEnable, DEVICE_INDEX devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = FindPlugged(devIndex);
    if (device == nullptr) return false;

    device->isControlled = bEnable;
    return true;
}

bool SetAllLedColor(COLOR_MATRIX colorMatrix, DEVICE_INDEX devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = FindPlugged(devIndex);
    if (device == nullptr) return false;

    // The firmware shows its own effect while the software does not control the LEDs
    if (!device->isControlled)
    {
        _uncontrolledWrites++;
        return false;
    }

    device->colors = colorMatrix;
    return true;
}

// ---------------------------------------------------------------- control of the tests

// Forgets everything, called between the tests while no provider uses the SDK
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

// Plugs a device in with the specified physical layout, a plugged one only gets the layout
FAKE_EXPORT void Fake_Plug(int devIndex, int layout)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(devIndex);
    if (device == nullptr) return;

    device->isPlugged = true;
    device->layout = static_cast<LAYOUT_KEYBOARD>(layout);
}

// Unplugs the device, it loses its colors and the control
FAKE_EXPORT void Fake_Unplug(int devIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(devIndex);
    if (device != nullptr)
        *device = Device();
}

// Turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    for (Device &device : _devices)
        std::memset(&device.colors, 0, sizeof(device.colors));
}

// The number of LEDs of the device with the specified color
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

// The number of writes to devices that were not controlled
FAKE_EXPORT int Fake_GetUncontrolledWrites()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _uncontrolledWrites;
}
