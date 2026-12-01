// A fake of the CUE SDK 3, built against its official header. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug devices, stop CUE and look at the LEDs.

// cmake defines CUESDK_EXPORTS for the target already
#ifndef CUESDK_EXPORTS
#   define CUESDK_EXPORTS
#endif
#include "CUESDK.h"

#include <cstring>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

#include "../FakeExport.h"

namespace
{
    const char *SDK_VERSION = "3.0.464";
    const char *SERVER_VERSION = "3.38.61";
    const int PROTOCOL_VERSION = 16;

    struct Device
    {
        std::string id;
        std::string model;
        CorsairDeviceType type = CDT_Unknown;
        std::vector<CorsairLedColor> leds;
        std::vector<std::vector<CorsairChannelDeviceInfo>> channels;

        // owned by the SDK, so the pointers handed out stay valid as long as the device is known
        CorsairDeviceInfo info = {};
        std::vector<CorsairChannelInfo> channelInfos;
        std::vector<CorsairLedPosition> positions;
        CorsairLedPositions ledPositions = {};

        void Update()
        {
            channelInfos.resize(channels.size());
            for (size_t i = 0; i < channels.size(); i++)
            {
                int ledCount = 0;
                for (const CorsairChannelDeviceInfo &channelDevice : channels[i])
                    ledCount += channelDevice.deviceLedCount;

                channelInfos[i].totalLedsCount = ledCount;
                channelInfos[i].devicesCount = static_cast<int>(channels[i].size());
                channelInfos[i].devices = channels[i].empty() ? nullptr : channels[i].data();
            }

            positions.resize(leds.size());
            for (size_t i = 0; i < leds.size(); i++)
                positions[i] = { leds[i].ledId, 5.0, static_cast<double>(i) * 10.0, 10.0, 10.0 };

            ledPositions.numberOfLed = static_cast<int>(positions.size());
            ledPositions.pLedPosition = positions.empty() ? nullptr : positions.data();

            info = {};
            info.type = type;
            info.model = model.c_str();
            info.physicalLayout = CPL_Invalid;
            info.logicalLayout = CLL_Invalid;
            info.capsMask = CDC_Lighting;
            info.ledsCount = static_cast<int>(leds.size());
            info.channels.channelsCount = static_cast<int>(channelInfos.size());
            info.channels.channels = channelInfos.empty() ? nullptr : channelInfos.data();

            size_t length = id.size() < (CORSAIR_DEVICE_ID_MAX - 1) ? id.size() : (CORSAIR_DEVICE_ID_MAX - 1);
            std::memcpy(info.deviceId, id.data(), length);
        }

        CorsairLedColor *Find(CorsairLedId ledId)
        {
            for (CorsairLedColor &led : leds)
                if (led.ledId == ledId)
                    return &led;

            return nullptr;
        }
    };

    struct BufferedColor
    {
        int deviceIndex = 0;
        CorsairLedColor color = {};
    };

    std::recursive_mutex _lock;
    std::vector<std::unique_ptr<Device>> _devices;
    std::vector<std::unique_ptr<Device>> _removed; // their info may still be read
    std::vector<BufferedColor> _buffer;
    CorsairError _lastError = CE_Success;
    bool _isRunning = true;
    bool _hasHandshake = false;
    bool _breakingChanges = false;
    int _layerPriority = -1;
    int _failingFlushes = 0;
    CorsairError _flushError = CE_Success;

    bool Fail(CorsairError error)
    {
        _lastError = error;
        return false;
    }

    // CUE has to run and know the client for every call after the handshake
    bool CheckSession()
    {
        if (!_isRunning) return Fail(CE_ServerNotFound);
        if (!_hasHandshake) return Fail(CE_ProtocolHandshakeMissing);

        _lastError = CE_Success;
        return true;
    }

    Device *Find(const char *deviceId)
    {
        if (deviceId == nullptr) return nullptr;

        for (std::unique_ptr<Device> &device : _devices)
            if (device->id == deviceId)
                return device.get();

        return nullptr;
    }
}

// ---------------------------------------------------------------- SDK

CorsairProtocolDetails CorsairPerformProtocolHandshake()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    CorsairProtocolDetails details = {};
    details.sdkVersion = SDK_VERSION;
    details.sdkProtocolVersion = PROTOCOL_VERSION;
    if (!_isRunning)
    {
        _lastError = CE_ServerNotFound;
        return details;
    }

    details.serverVersion = SERVER_VERSION;
    details.serverProtocolVersion = PROTOCOL_VERSION;
    details.breakingChanges = _breakingChanges;

    _hasHandshake = true;
    _lastError = CE_Success;
    return details;
}

CorsairError CorsairGetLastError()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _lastError;
}

bool CorsairSetLayerPriority(int priority)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!CheckSession()) return false;
    if ((priority < 0) || (priority > 255)) return Fail(CE_InvalidArguments);

    _layerPriority = priority;
    return true;
}

int CorsairGetDeviceCount()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!CheckSession()) return -1;

    return static_cast<int>(_devices.size());
}

CorsairDeviceInfo *CorsairGetDeviceInfo(int deviceIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!CheckSession()) return nullptr;
    if ((deviceIndex < 0) || (static_cast<size_t>(deviceIndex) >= _devices.size()))
    {
        _lastError = CE_InvalidArguments;
        return nullptr;
    }

    return &_devices[deviceIndex]->info;
}

CorsairLedPositions *CorsairGetLedPositionsByDeviceIndex(int deviceIndex)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!CheckSession()) return nullptr;
    if ((deviceIndex < 0) || (static_cast<size_t>(deviceIndex) >= _devices.size()))
    {
        _lastError = CE_InvalidArguments;
        return nullptr;
    }

    return &_devices[deviceIndex]->ledPositions;
}

// the colors are only kept here, CUE gets them with the flush
bool CorsairSetLedsColorsBufferByDeviceIndex(int deviceIndex, int size, CorsairLedColor *ledsColors)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_hasHandshake) return Fail(CE_ProtocolHandshakeMissing);
    if ((size < 0) || ((size > 0) && (ledsColors == nullptr))) return Fail(CE_InvalidArguments);
    if ((deviceIndex < 0) || (static_cast<size_t>(deviceIndex) >= _devices.size())) return Fail(CE_InvalidArguments);

    for (int i = 0; i < size; i++)
        _buffer.push_back({ deviceIndex, ledsColors[i] });

    _lastError = CE_Success;
    return true;
}

bool CorsairSetLedsColorsFlushBuffer()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!CheckSession()) return false;

    if (_failingFlushes > 0)
    {
        _failingFlushes--;
        _buffer.clear();
        return Fail(_flushError);
    }

    for (const BufferedColor &buffered : _buffer)
    {
        if (static_cast<size_t>(buffered.deviceIndex) >= _devices.size()) continue;

        CorsairLedColor *led = _devices[buffered.deviceIndex]->Find(buffered.color.ledId);
        if (led != nullptr)
            *led = buffered.color;
    }

    _buffer.clear();
    return true;
}

// ---------------------------------------------------------------- control of the tests

// forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _devices.clear();
    _removed.clear();
    _buffer.clear();
    _lastError = CE_Success;
    _isRunning = true;
    _hasHandshake = false;
    _breakingChanges = false;
    _layerPriority = -1;
    _failingFlushes = 0;
    _flushError = CE_Success;
}

// plugs a device in, its LEDs follow the specified one
FAKE_EXPORT void Fake_AddDevice(int type, const char *deviceId, const char *model, int firstLedId, int ledCount)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    std::unique_ptr<Device> device(new Device());
    device->type = static_cast<CorsairDeviceType>(type);
    device->id = deviceId;
    device->model = model;
    for (int i = 0; i < ledCount; i++)
    {
        CorsairLedColor led = {};
        led.ledId = static_cast<CorsairLedId>(firstLedId + i);
        device->leds.push_back(led);
    }

    device->Update();
    _devices.push_back(std::move(device));
}

// sets the devices connected to a channel of the device
FAKE_EXPORT void Fake_SetChannel(const char *deviceId, int channel, int deviceCount, const int *types, const int *ledCounts)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(deviceId);
    if ((device == nullptr) || (channel < 0)) return;

    if (device->channels.size() <= static_cast<size_t>(channel))
        device->channels.resize(channel + 1);

    device->channels[channel].clear();
    for (int i = 0; i < deviceCount; i++)
    {
        CorsairChannelDeviceInfo channelDevice = {};
        channelDevice.type = static_cast<CorsairChannelDeviceType>(types[i]);
        channelDevice.deviceLedCount = ledCounts[i];
        device->channels[channel].push_back(channelDevice);
    }

    device->Update();
}

// unplugs the device, the indices of the ones after it move up like in CUE
FAKE_EXPORT void Fake_RemoveDevice(const char *deviceId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    for (size_t i = 0; i < _devices.size(); i++)
        if (_devices[i]->id == deviceId)
        {
            _removed.push_back(std::move(_devices[i]));
            _devices.erase(_devices.begin() + i);
            return;
        }
}

// stops or starts CUE, a started CUE doesn't know the client until the next handshake
FAKE_EXPORT void Fake_SetRunning(int isRunning)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = isRunning != 0;
    if (_isRunning)
        _hasHandshake = false;
}

// makes the handshake report a CUE the SDK isn't compatible with
FAKE_EXPORT void Fake_SetBreakingChanges(int breakingChanges)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _breakingChanges = breakingChanges != 0;
}

// lets the next flushes fail with the specified error, their colors are lost
FAKE_EXPORT void Fake_FailFlushes(int count, int error)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _failingFlushes = count;
    _flushError = static_cast<CorsairError>(error);
}

// the number of flushes still failing
FAKE_EXPORT int Fake_GetFailingFlushes()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _failingFlushes;
}

// turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    for (std::unique_ptr<Device> &device : _devices)
        for (CorsairLedColor &led : device->leds)
            led.r = led.g = led.b = 0;
}

// copies the colors of the LEDs of the device, returns their number
FAKE_EXPORT int Fake_GetColors(const char *deviceId, CorsairLedColor *colors, int sizeMax)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(deviceId);
    if (device == nullptr) return 0;

    int count = 0;
    for (const CorsairLedColor &led : device->leds)
        if (count < sizeMax)
            colors[count++] = led;

    return count;
}

// the layer priority set by the client, -1 if it never set one
FAKE_EXPORT int Fake_GetLayerPriority()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _layerPriority;
}
