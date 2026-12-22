// A fake of the Wooting RGB SDK, built against its official headers. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug keyboards and look at their LEDs.
// Like the SDK it only looks for keyboards while it has none open, a failed write closes all of them.

#define WOOTINGRGBSDK_EXPORTS
#include "wooting-rgb-sdk.h"

#include <cstring>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

#include "../FakeExport.h"

namespace
{
    const size_t BUFFER_SIZE = WOOTING_RGB_ROWS * WOOTING_RGB_COLS * 3;

    struct Device
    {
        std::string id;
        std::string model;
        WOOTING_USB_META meta = {};
        bool isPlugged = true;
        bool isReset = false;
        uint8_t profile = 0;
        std::vector<uint8_t> buffer = std::vector<uint8_t>(BUFFER_SIZE);
        std::vector<uint8_t> shown = std::vector<uint8_t>(BUFFER_SIZE);
    };

    std::recursive_mutex _lock;
    std::vector<std::unique_ptr<Device>> _devices; // Unplugged ones are kept, their info may still be read
    std::vector<Device *> _open;
    size_t _selected = 0;
    WOOTING_USB_META _noDevice = {};

    void Disconnect()
    {
        for (Device *device : _open)
            device->meta.connected = false;

        _open.clear();
        _selected = 0;
    }

    bool Find()
    {
        if (!_open.empty()) return true;

        for (std::unique_ptr<Device> &device : _devices)
            if (device->isPlugged && (_open.size() < WOOTING_MAX_RGB_DEVICES))
            {
                device->meta.connected = true;
                _open.push_back(device.get());
            }

        _selected = 0;
        return !_open.empty();
    }

    Device *Selected() { return _selected < _open.size() ? _open[_selected] : nullptr; }

    Device *Find(const char *id)
    {
        for (std::unique_ptr<Device> &device : _devices)
            if (device->isPlugged && (device->id == id))
                return device.get();

        return nullptr;
    }
}

// ---------------------------------------------------------------- SDK

bool wooting_rgb_kbd_connected(void)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return Find();
}

uint8_t wooting_usb_device_count(void)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return static_cast<uint8_t>(_open.size());
}

bool wooting_usb_select_device(uint8_t device_index)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (device_index >= _open.size()) return false;

    _selected = device_index;
    return true;
}

const WOOTING_USB_META *wooting_rgb_device_info(void)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    Find();

    Device *device = Selected();
    return device != nullptr ? &device->meta : &_noDevice;
}

bool wooting_rgb_array_set_full(const uint8_t *colors_buffer)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Selected();
    if ((device == nullptr) || !device->meta.connected || (colors_buffer == nullptr)) return false;

    std::memcpy(device->buffer.data(), colors_buffer, BUFFER_SIZE);
    return true;
}

bool wooting_rgb_array_update_keyboard(void)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!Find()) return false;

    Device *device = Selected();
    if ((device == nullptr) || !device->isPlugged)
    {
        Disconnect();
        return false;
    }

    device->shown = device->buffer;
    device->isReset = false;
    return true;
}

bool wooting_rgb_reset_rgb(void)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Selected();
    if (device == nullptr) return false;
    if (!device->isPlugged)
    {
        Disconnect();
        return false;
    }

    device->isReset = true;
    return true;
}

// Only answers the request for the active profile, at the position the interface of the keyboard uses.
// The result is the size of the whole answer, no matter how much of it is asked for
int wooting_usb_send_feature_with_response(uint8_t *buff, size_t len, uint8_t commandId, uint8_t, uint8_t, uint8_t, uint8_t)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Selected();
    if (device == nullptr) return -1;

    // Like a write, a keyboard that does not answer closes all of them
    if (!device->isPlugged)
    {
        Disconnect();
        return -1;
    }

    // The SDK reads behind the answer if more is asked for
    const size_t responseSize = device->meta.v2_interface ? 256 : 128;
    if ((buff == nullptr) || (len < 6) || (len > responseSize) || (commandId != 11)) return -1;

    std::memset(buff, 0, len);
    buff[device->meta.v2_interface ? 5 : 4] = device->profile;
    return static_cast<int>(responseSize);
}

bool wooting_rgb_close(void)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    bool result = false;
    for (Device *device : _open)
        if (device->isPlugged)
        {
            device->isReset = true;
            result = true;
        }

    Disconnect();
    return result;
}

// ---------------------------------------------------------------- control of the tests

// Forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _open.clear();
    _devices.clear();
    _selected = 0;
}

// Plugs a keyboard in, the SDK finds it once it has none open
FAKE_EXPORT void Fake_Plug(const char *id, const char *model, int deviceType, int layout)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    std::unique_ptr<Device> device(new Device());
    device->id = id;
    device->model = model;
    device->meta.model = device->model.c_str();
    device->meta.max_rows = WOOTING_RGB_ROWS;
    device->meta.max_columns = WOOTING_RGB_COLS;
    device->meta.led_index_max = WOOTING_KEY_CODE_LIMIT;
    device->meta.device_type = static_cast<WOOTING_DEVICE_TYPE>(deviceType);
    device->meta.v2_interface = true;
    device->meta.layout = static_cast<WOOTING_DEVICE_LAYOUT>(layout);
    _devices.push_back(std::move(device));
}

// Unplugs the keyboard, the SDK notices it with the next write
FAKE_EXPORT void Fake_Unplug(const char *id)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(id);
    if (device != nullptr)
        device->isPlugged = false;
}

// Sets the active profile of the keyboard and whether it uses the v2 interface, which is read when the SDK finds it
FAKE_EXPORT void Fake_SetProfile(const char *id, int profile, int v2Interface)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(id);
    if (device == nullptr) return;

    device->profile = static_cast<uint8_t>(profile);
    device->meta.v2_interface = v2Interface != 0;
}

// Turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    for (std::unique_ptr<Device> &device : _devices)
        std::memset(device->shown.data(), 0, BUFFER_SIZE);
}

// Copies the colors shown by the keyboard, row by row with three bytes per key, returns their number of bytes
FAKE_EXPORT int Fake_GetColors(const char *id, uint8_t *colors, int sizeMax)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(id);
    if ((device == nullptr) || (sizeMax < static_cast<int>(BUFFER_SIZE))) return 0;

    std::memcpy(colors, device->shown.data(), BUFFER_SIZE);
    return static_cast<int>(BUFFER_SIZE);
}

// Lets another application write the keyboard, so it does not show its own colors anymore
FAKE_EXPORT void Fake_WriteFromOutside(const char *id)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(id);
    if (device != nullptr)
        device->isReset = false;
}

// Whether the keyboard shows its own colors again, until the next write
FAKE_EXPORT int Fake_IsReset(const char *id)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(id);
    return (device != nullptr) && device->isReset ? 1 : 0;
}

// Whether the SDK has keyboards open
FAKE_EXPORT int Fake_IsOpen()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _open.empty() ? 0 : 1;
}
