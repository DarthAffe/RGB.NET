// A fake of the MSI Mystic Light SDK. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug devices, close MSI Center and look at the LEDs.
// MSI ships no header, the functions are declared like in the C++ sample of the SDK and the status codes are the ones of its C# sample.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <oleauto.h>

#include <mutex>
#include <string>
#include <vector>

#include "../FakeExport.h"

namespace
{
    const int MLAPI_OK = 0;
    const int MLAPI_NO_IMPLEMENTED = -3;
    const int MLAPI_NOT_INITIALIZED = -4;
    const int MLAPI_INVALID_ARGUMENT = -101;
    const int MLAPI_DEVICE_NOT_FOUND = -102;
    const int MLAPI_NOT_SUPPORTED = -103;

    struct Led
    {
        DWORD red = 0;
        DWORD green = 0;
        DWORD blue = 0;
        std::wstring style = L"Rainbow";
    };

    struct Device
    {
        std::wstring type;
        std::vector<Led> leds;
        int styleChanges = 0;
    };

    std::recursive_mutex _lock;
    bool _isRunning = true;
    bool _isInitialized = false;
    std::vector<Device> _devices;

    Device *Find(const wchar_t *type)
    {
        if (type == nullptr) return nullptr;

        for (Device &device : _devices)
            if (device.type == type)
                return &device;

        return nullptr;
    }

    // A one-dimensional array of strings, owned by the caller
    SAFEARRAY *CreateStrings(const std::vector<std::wstring> &values)
    {
        SAFEARRAY *array = SafeArrayCreateVector(VT_BSTR, 0, static_cast<ULONG>(values.size()));
        for (LONG i = 0; i < static_cast<LONG>(values.size()); i++)
        {
            BSTR value = SysAllocString(values[i].c_str());
            SafeArrayPutElement(array, &i, value);
            SysFreeString(value);
        }

        return array;
    }

    int Check(const wchar_t *type, DWORD index, Device **device)
    {
        if (!_isInitialized) return MLAPI_NOT_INITIALIZED;

        *device = Find(type);
        if (*device == nullptr) return MLAPI_DEVICE_NOT_FOUND;
        if (index >= (*device)->leds.size()) return MLAPI_INVALID_ARGUMENT;

        return MLAPI_OK;
    }
}

// ---------------------------------------------------------------- SDK

FAKE_EXPORT int MLAPI_Initialize()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isRunning) return MLAPI_NO_IMPLEMENTED;

    _isInitialized = true;
    return MLAPI_OK;
}

FAKE_EXPORT int MLAPI_GetDeviceInfo(SAFEARRAY **pDevType, SAFEARRAY **pLedCount)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isInitialized) return MLAPI_NOT_INITIALIZED;
    if ((pDevType == nullptr) || (pLedCount == nullptr)) return MLAPI_INVALID_ARGUMENT;

    // The counts are strings as well
    std::vector<std::wstring> types;
    std::vector<std::wstring> ledCounts;
    for (const Device &device : _devices)
    {
        types.push_back(device.type);
        ledCounts.push_back(std::to_wstring(device.leds.size()));
    }

    *pDevType = CreateStrings(types);
    *pLedCount = CreateStrings(ledCounts);
    return MLAPI_OK;
}

FAKE_EXPORT int MLAPI_GetErrorMessage(int ErrorCode, BSTR *pDesc)
{
    if (pDesc == nullptr) return MLAPI_INVALID_ARGUMENT;

    const wchar_t *description;
    switch (ErrorCode)
    {
        case MLAPI_NO_IMPLEMENTED: description = L"MSI Application not found or installed version not supported."; break;
        case MLAPI_NOT_INITIALIZED: description = L"MLAPI_Initialize has not been called successful."; break;
        case MLAPI_INVALID_ARGUMENT: description = L"The parameter value is not valid."; break;
        case MLAPI_DEVICE_NOT_FOUND: description = L"The device is not found."; break;
        case MLAPI_NOT_SUPPORTED: description = L"Requested feature is not supported in the selected LED."; break;
        default: return MLAPI_INVALID_ARGUMENT;
    }

    *pDesc = SysAllocString(description);
    return MLAPI_OK;
}

FAKE_EXPORT int MLAPI_SetLedColor(BSTR type, DWORD index, DWORD R, DWORD G, DWORD B)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device;
    int result = Check(type, index, &device);
    if (result != MLAPI_OK) return result;
    if ((R > 255) || (G > 255) || (B > 255)) return MLAPI_INVALID_ARGUMENT;

    Led &led = device->leds[index];
    led.red = R;
    led.green = G;
    led.blue = B;
    return MLAPI_OK;
}

FAKE_EXPORT int MLAPI_SetLedStyle(BSTR type, DWORD index, BSTR style)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device;
    int result = Check(type, index, &device);
    if (result != MLAPI_OK) return result;
    if (style == nullptr) return MLAPI_INVALID_ARGUMENT;

    std::wstring value = style;
    if ((value != L"Steady") && (value != L"Rainbow") && (value != L"Breathing")) return MLAPI_NOT_SUPPORTED;

    device->leds[index].style = value;
    device->styleChanges++;
    return MLAPI_OK;
}

// ---------------------------------------------------------------- control of the tests

// Forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = true;
    _isInitialized = false;
    _devices.clear();
}

FAKE_EXPORT void Fake_AddDevice(const wchar_t *type, int ledCount)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device device;
    device.type = type;
    device.leds.resize(ledCount);
    _devices.push_back(device);
}

FAKE_EXPORT void Fake_RemoveDevice(const wchar_t *type)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    for (size_t i = 0; i < _devices.size(); i++)
        if (_devices[i].type == type)
        {
            _devices.erase(_devices.begin() + i);
            return;
        }
}

// Starts or closes MSI Center, a started one needs to be initialized again
FAKE_EXPORT void Fake_SetRunning(int isRunning)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = isRunning != 0;
    if (!_isRunning)
        _isInitialized = false;
}

// Turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    for (Device &device : _devices)
        for (Led &led : device.leds)
            led.red = led.green = led.blue = 0;
}

// Copies the colors of the LEDs of the device as RGB triples, returns the number of LEDs
FAKE_EXPORT int Fake_GetColors(const wchar_t *type, int *rgb, int maxLeds)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(type);
    if (device == nullptr) return 0;

    int count = 0;
    for (const Led &led : device->leds)
        if (count < maxLeds)
        {
            rgb[(count * 3)] = static_cast<int>(led.red);
            rgb[(count * 3) + 1] = static_cast<int>(led.green);
            rgb[(count * 3) + 2] = static_cast<int>(led.blue);
            count++;
        }

    return count;
}

// The number of LEDs of the device using the style
FAKE_EXPORT int Fake_CountStyle(const wchar_t *type, const wchar_t *style)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(type);
    if (device == nullptr) return 0;

    int count = 0;
    for (const Led &led : device->leds)
        if (led.style == style)
            count++;

    return count;
}

// The number of times the style of a LED of the device was set
FAKE_EXPORT int Fake_GetStyleChanges(const wchar_t *type)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(type);
    return device == nullptr ? 0 : device->styleChanges;
}
