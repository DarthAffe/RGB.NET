// A fake of the Logitech LED SDK, built against its official header. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests close G HUB and look at the lighting set for the keys, zones and devices.
// The SDK does not know single devices: the keys go to all per-key devices, the zones to all devices of their type.

// The header declares the functions without a linkage, the SDK exports them as C through a module definition
extern "C"
{
#include "LogitechLEDLib.h"
}

#include <map>
#include <mutex>
#include <utility>

#include "../FakeExport.h"

namespace
{
    struct Lighting
    {
        int red = 0;
        int green = 0;
        int blue = 0;
    };

    std::recursive_mutex _lock;
    bool _isRunning = true;
    bool _isInitialized = false;
    bool _isSaved = false;
    bool _isRestored = false;
    int _target = LOGI_DEVICETYPE_ALL;
    std::map<int, Lighting> _devices; // By the bit of the target
    std::map<int, Lighting> _keys;
    std::map<std::pair<int, int>, Lighting> _zones;

    // The SDK takes percentages
    bool IsValid(int red, int green, int blue)
    {
        return (red >= 0) && (red <= 100) && (green >= 0) && (green <= 100) && (blue >= 0) && (blue <= 100);
    }

    bool IsConnected() { return _isRunning && _isInitialized; }

    void Set(Lighting &lighting, int red, int green, int blue)
    {
        lighting.red = red;
        lighting.green = green;
        lighting.blue = blue;
        _isRestored = false;
    }

    int Copy(const Lighting *lighting, int *rgb)
    {
        if (lighting == nullptr) return 0;

        rgb[0] = lighting->red;
        rgb[1] = lighting->green;
        rgb[2] = lighting->blue;
        return 1;
    }
}

// ---------------------------------------------------------------- SDK

bool LogiLedInit()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isRunning) return false;

    _isInitialized = true;
    _target = LOGI_DEVICETYPE_ALL;
    return true;
}

void LogiLedShutdown()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isInitialized = false;
}

bool LogiLedSetTargetDevice(int targetDevice)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!IsConnected() || ((targetDevice & ~LOGI_DEVICETYPE_ALL) != 0)) return false;

    _target = targetDevice;
    return true;
}

bool LogiLedSaveCurrentLighting()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!IsConnected()) return false;

    _isSaved = true;
    return true;
}

bool LogiLedRestoreLighting()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!IsConnected() || !_isSaved) return false;

    _isRestored = true;
    return true;
}

bool LogiLedSetLighting(int redPercentage, int greenPercentage, int bluePercentage)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!IsConnected() || !IsValid(redPercentage, greenPercentage, bluePercentage)) return false;

    for (int bit = LOGI_DEVICETYPE_MONOCHROME; bit <= LOGI_DEVICETYPE_PERKEY_RGB; bit <<= 1)
        if ((_target & bit) != 0)
            Set(_devices[bit], redPercentage, greenPercentage, bluePercentage);

    return true;
}

bool LogiLedSetLightingForKeyWithKeyName(LogiLed::KeyName keyName, int redPercentage, int greenPercentage, int bluePercentage)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!IsConnected() || ((_target & LOGI_DEVICETYPE_PERKEY_RGB) == 0) || !IsValid(redPercentage, greenPercentage, bluePercentage)) return false;

    Set(_keys[keyName], redPercentage, greenPercentage, bluePercentage);
    return true;
}

bool LogiLedSetLightingForTargetZone(LogiLed::DeviceType deviceType, int zone, int redPercentage, int greenPercentage, int bluePercentage)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!IsConnected() || (zone < 0) || !IsValid(redPercentage, greenPercentage, bluePercentage)) return false;

    Set(_zones[std::make_pair(static_cast<int>(deviceType), zone)], redPercentage, greenPercentage, bluePercentage);
    return true;
}

// ---------------------------------------------------------------- control of the tests

// Forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = true;
    _isInitialized = false;
    _isSaved = false;
    _isRestored = false;
    _target = LOGI_DEVICETYPE_ALL;
    _devices.clear();
    _keys.clear();
    _zones.clear();
}

// Starts or closes G HUB, the SDK cannot do anything while it is closed
FAKE_EXPORT void Fake_SetRunning(int isRunning)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = isRunning != 0;
}

// Turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearLighting()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _devices.clear();
    _keys.clear();
    _zones.clear();
}

// Copies the lighting set for the devices of the target bit, returns 0 if none was set
FAKE_EXPORT int Fake_GetDevice(int targetBit, int *rgb)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    std::map<int, Lighting>::const_iterator lighting = _devices.find(targetBit);
    return Copy(lighting == _devices.end() ? nullptr : &lighting->second, rgb);
}

FAKE_EXPORT int Fake_GetKey(int keyName, int *rgb)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    std::map<int, Lighting>::const_iterator lighting = _keys.find(keyName);
    return Copy(lighting == _keys.end() ? nullptr : &lighting->second, rgb);
}

// The number of zones of the device type with the specified lighting
FAKE_EXPORT int Fake_CountZones(int deviceType, int red, int green, int blue)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    int count = 0;
    for (const std::pair<const std::pair<int, int>, Lighting> &zone : _zones)
        if ((zone.first.first == deviceType) && (zone.second.red == red) && (zone.second.green == green) && (zone.second.blue == blue))
            count++;

    return count;
}

FAKE_EXPORT int Fake_IsInitialized()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _isInitialized ? 1 : 0;
}

FAKE_EXPORT int Fake_IsSaved()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _isSaved ? 1 : 0;
}

// Whether the saved lighting is shown again, until the next change
FAKE_EXPORT int Fake_IsRestored()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _isRestored ? 1 : 0;
}
