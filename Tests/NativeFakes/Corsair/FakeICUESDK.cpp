// A fake of the iCUE SDK. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug devices, end the session and look at the LEDs.

#include "iCUESDK.h"

#include <condition_variable>
#include <cstdlib>
#include <cstring>
#include <deque>
#include <functional>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace
{
    struct Channel
    {
        std::vector<int> types;
        std::vector<int> ledCounts;
    };

    struct Led
    {
        CorsairLedLuid id = 0;
        CorsairLedColor color = {};
    };

    struct Device
    {
        CorsairDeviceType type = CDT_Unknown;
        std::string id;
        std::string serial;
        std::string model;
        unsigned int ledGroup = 0;
        int ownLedCount = 0;
        std::vector<Channel> channels;
        std::vector<Led> leds;
        bool isControlled = false; // Requested by the provider and not released
        CorsairAccessLevel accessLevel = CAL_Shared;
        bool isTaken = false;      // Another client has the exclusive control

        int LedCount() const
        {
            int count = ownLedCount;
            for (const Channel &channel : channels)
                for (int ledCount : channel.ledCounts)
                    count += ledCount;

            return count;
        }

        // The LEDs of the channels follow the ones of the device, a changed channel keeps the colors of the others
        void UpdateLeds()
        {
            int count = LedCount();
            leds.resize(count);
            for (int i = 0; i < count; i++)
                leds[i].id = (ledGroup << 16) | static_cast<unsigned int>(i + 1);
        }

        Led *Find(CorsairLedLuid ledId)
        {
            for (Led &led : leds)
                if (led.id == ledId)
                    return &led;

            return nullptr;
        }
    };

    std::recursive_mutex _lock;
    std::vector<Device> _devices;
    bool _isConnected = false;
    CorsairSessionStateChangedHandler _onStateChanged = nullptr;
    void *_stateContext = nullptr;
    CorsairEventHandler _onEvent = nullptr;
    void *_eventContext = nullptr;
    int _controlRequests = 0;
    bool _refusesControl = false;
    int _openProperties = 0;

    // The SDK calls back on its own thread, never on the one of the caller
    std::mutex _queueLock;
    std::condition_variable _queueChanged;
    std::deque<std::function<void()>> _queue;
    std::thread *_worker = nullptr;
    bool _isStopping = false;

    void Work()
    {
        while (true)
        {
            std::function<void()> item;
            {
                std::unique_lock<std::mutex> queueLock(_queueLock);
                _queueChanged.wait(queueLock, [] { return _isStopping || !_queue.empty(); });
                if (_queue.empty()) return;

                item = std::move(_queue.front());
                _queue.pop_front();
            }

            item();
        }
    }

    void Post(std::function<void()> item)
    {
        std::lock_guard<std::mutex> queueLock(_queueLock);
        if (_worker == nullptr)
        {
            _isStopping = false;
            _worker = new std::thread(Work);
        }

        _queue.push_back(std::move(item));
        _queueChanged.notify_one();
    }

    void StopWorker()
    {
        std::thread *worker;
        {
            std::lock_guard<std::mutex> queueLock(_queueLock);
            worker = _worker;
            _worker = nullptr;
            _isStopping = true;
            _queueChanged.notify_one();
        }

        if (worker != nullptr)
        {
            worker->join();
            delete worker;
        }
    }

    void PostState(CorsairSessionState state)
    {
        Post([state]
        {
            CorsairSessionStateChangedHandler handler;
            void *context;
            {
                std::lock_guard<std::recursive_mutex> lock(_lock);
                handler = _onStateChanged;
                context = _stateContext;
            }

            CorsairSessionStateChanged eventData = {};
            eventData.state = state;
            eventData.details.clientVersion = { 4, 0, 84 };
            if (handler != nullptr)
                handler(context, &eventData);
        });
    }

    // Copies the string with its terminator, cut to the size of the SDK
    void Copy(char *target, const std::string &value)
    {
        size_t length = value.size() < (CORSAIR_STRING_SIZE_M - 1) ? value.size() : (CORSAIR_STRING_SIZE_M - 1);
        std::memset(target, 0, CORSAIR_STRING_SIZE_M);
        std::memcpy(target, value.data(), length);
    }

    void PostDeviceEvent(const std::string &deviceId, bool isConnected)
    {
        Post([deviceId, isConnected]
        {
            CorsairEventHandler handler;
            void *context;
            {
                std::lock_guard<std::recursive_mutex> lock(_lock);
                if (!_isConnected) return;

                handler = _onEvent;
                context = _eventContext;
            }

            CorsairDeviceConnectionStatusChangedEvent statusChanged = {};
            Copy(statusChanged.deviceId, deviceId);
            statusChanged.isConnected = isConnected;

            CorsairEvent event = {};
            event.id = CEI_DeviceConnectionStatusChangedEvent;
            event.deviceConnectionStatusChangedEvent = &statusChanged;
            if (handler != nullptr)
                handler(context, &event);
        });
    }

    Device *Find(const char *deviceId)
    {
        if (deviceId == nullptr) return nullptr;

        for (Device &device : _devices)
            if (device.id == deviceId)
                return &device;

        return nullptr;
    }

    void Describe(const Device &device, CorsairDeviceInfo *info)
    {
        info->type = device.type;
        Copy(info->id, device.id);
        Copy(info->serial, device.serial);
        Copy(info->model, device.model);
        info->ledCount = device.LedCount();
        info->channelCount = static_cast<int>(device.channels.size());
    }

    // The arrays are owned by the SDK until CorsairFreeProperty, the tests check that every one is freed
    CorsairDataType_Int32Array CreateArray(const std::vector<int> &values)
    {
        CorsairDataType_Int32Array array = {};
        array.count = static_cast<unsigned int>(values.size());
        array.items = static_cast<int *>(std::malloc(sizeof(int) * (values.empty() ? 1 : values.size())));
        if (!values.empty())
            std::memcpy(array.items, values.data(), sizeof(int) * values.size());

        _openProperties++;
        return array;
    }
}

// ---------------------------------------------------------------- SDK

CorsairError CorsairConnect(CorsairSessionStateChangedHandler onStateChanged, void *context)
{
    if (onStateChanged == nullptr) return CE_InvalidArguments;

    {
        std::lock_guard<std::recursive_mutex> lock(_lock);
        _onStateChanged = onStateChanged;
        _stateContext = context;
        _isConnected = true;
    }

    PostState(CSS_Connecting);
    PostState(CSS_Connected);
    return CE_Success;
}

CorsairError CorsairGetSessionDetails(CorsairSessionDetails *details)
{
    if (details == nullptr) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    *details = {};
    details->clientVersion = { 4, 0, 84 };
    if (!_isConnected) return CE_NotConnected;

    details->serverVersion = { 4, 0, 84 };
    details->serverHostVersion = { 5, 0, 0 };
    return CE_Success;
}

CorsairError CorsairDisconnect()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isConnected = false;
    _onStateChanged = nullptr;
    _stateContext = nullptr;

    // The control of a client ends with its session
    for (Device &device : _devices)
        device.isControlled = false;

    return CE_Success;
}

CorsairError CorsairGetDevices(const CorsairDeviceFilter *filter, int sizeMax, CorsairDeviceInfo *devices, int *size)
{
    if ((filter == nullptr) || (devices == nullptr) || (size == nullptr) || (sizeMax <= 0)) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    int count = 0;
    for (const Device &device : _devices)
        if (((filter->deviceTypeMask & device.type) != 0) && (count < sizeMax))
            Describe(device, &devices[count++]);

    *size = count;
    return CE_Success;
}

CorsairError CorsairGetDeviceInfo(const CorsairDeviceId deviceId, CorsairDeviceInfo *deviceInfo)
{
    if (deviceInfo == nullptr) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;

    Describe(*device, deviceInfo);
    return CE_Success;
}

CorsairError CorsairGetLedPositions(const CorsairDeviceId deviceId, int sizeMax, CorsairLedPosition *ledPositions, int *size)
{
    if ((ledPositions == nullptr) || (size == nullptr) || (sizeMax <= 0)) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;

    int count = 0;
    for (const Led &led : device->leds)
    {
        if (count >= sizeMax) break;

        ledPositions[count] = { led.id, count * 10.0, 5.0 };
        count++;
    }

    *size = count;
    return CE_Success;
}

CorsairError CorsairSubscribeForEvents(CorsairEventHandler onEvent, void *context)
{
    if (onEvent == nullptr) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    _onEvent = onEvent;
    _eventContext = context;
    return CE_Success;
}

CorsairError CorsairUnsubscribeFromEvents()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _onEvent = nullptr;
    _eventContext = nullptr;
    return CE_Success;
}

CorsairError CorsairReadDeviceProperty(const CorsairDeviceId deviceId, CorsairDevicePropertyId propertyId, unsigned int index, CorsairProperty *property)
{
    if (property == nullptr) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;

    *property = {};
    switch (propertyId)
    {
        case CDPI_PhysicalLayout:
        case CDPI_LogicalLayout:
            if (device->type != CDT_Keyboard) return CE_InvalidOperation;

            property->type = CT_Int32;
            property->value.int32 = propertyId == CDPI_PhysicalLayout ? static_cast<int>(CPL_US) : static_cast<int>(CLL_US_Int);
            return CE_Success;

        case CDPI_ChannelLedCount:
        case CDPI_ChannelDeviceCount:
        case CDPI_ChannelDeviceLedCountArray:
        case CDPI_ChannelDeviceTypeArray:
        {
            if (index >= device->channels.size()) return CE_InvalidArguments;

            const Channel &channel = device->channels[index];
            if (propertyId == CDPI_ChannelDeviceLedCountArray)
            {
                property->type = CT_Int32_Array;
                property->value.int32_array = CreateArray(channel.ledCounts);
            }
            else if (propertyId == CDPI_ChannelDeviceTypeArray)
            {
                property->type = CT_Int32_Array;
                property->value.int32_array = CreateArray(channel.types);
            }
            else
            {
                int ledCount = 0;
                for (int count : channel.ledCounts)
                    ledCount += count;

                property->type = CT_Int32;
                property->value.int32 = propertyId == CDPI_ChannelLedCount ? ledCount : static_cast<int>(channel.types.size());
            }

            return CE_Success;
        }

        default:
            return CE_InvalidOperation;
    }
}

CorsairError CorsairFreeProperty(CorsairProperty *property)
{
    if (property == nullptr) return CE_InvalidArguments;

    if ((property->type == CT_Int32_Array) && (property->value.int32_array.items != nullptr))
    {
        std::free(property->value.int32_array.items);
        property->value.int32_array = {};

        std::lock_guard<std::recursive_mutex> lock(_lock);
        _openProperties--;
    }

    return CE_Success;
}

CorsairError CorsairSetLedColors(const CorsairDeviceId deviceId, int size, const CorsairLedColor *ledColors)
{
    if ((size < 0) || ((size > 0) && (ledColors == nullptr))) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;
    if (device->isTaken) return CE_NoControl;

    for (int i = 0; i < size; i++)
    {
        Led *led = device->Find(ledColors[i].id);
        if (led != nullptr)
            led->color = ledColors[i];
    }

    return CE_Success;
}

CorsairError CorsairGetLedColors(const CorsairDeviceId deviceId, int size, CorsairLedColor *ledColors)
{
    if ((size < 0) || ((size > 0) && (ledColors == nullptr))) return CE_InvalidArguments;

    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;

    for (int i = 0; i < size; i++)
    {
        Led *led = device->Find(ledColors[i].id);
        CorsairLedLuid ledId = ledColors[i].id;
        ledColors[i] = led != nullptr ? led->color : CorsairLedColor {};
        ledColors[i].id = ledId;
    }

    return CE_Success;
}

CorsairError CorsairRequestControl(const CorsairDeviceId deviceId, CorsairAccessLevel accessLevel)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;

    _controlRequests++;
    if (_refusesControl) return CE_NoControl;

    // Here the newest request wins, the control taken by another client comes back
    device->isControlled = true;
    device->accessLevel = accessLevel;
    device->isTaken = false;
    return CE_Success;
}

CorsairError CorsairReleaseControl(const CorsairDeviceId deviceId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isConnected) return CE_NotConnected;

    Device *device = Find(deviceId);
    if (device == nullptr) return CE_DeviceNotFound;

    device->isControlled = false;
    device->accessLevel = CAL_Shared;
    return CE_Success;
}

// ---------------------------------------------------------------- control of the tests

// Forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    StopWorker();

    std::lock_guard<std::recursive_mutex> lock(_lock);
    _devices.clear();
    _isConnected = false;
    _onStateChanged = nullptr;
    _stateContext = nullptr;
    _onEvent = nullptr;
    _eventContext = nullptr;
    _controlRequests = 0;
    _refusesControl = false;
    _openProperties = 0;

    std::lock_guard<std::mutex> queueLock(_queueLock);
    _queue.clear();
}

// Plugs a device in, its LEDs are numbered from 1 in the specified group
FAKE_EXPORT void Fake_AddDevice(int type, const char *deviceId, const char *serial, const char *model, unsigned int ledGroup, int ledCount)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device device;
    device.type = static_cast<CorsairDeviceType>(type);
    device.id = deviceId;
    device.serial = serial;
    device.model = model;
    device.ledGroup = ledGroup;
    device.ownLedCount = ledCount;
    device.UpdateLeds();
    _devices.push_back(device);

    PostDeviceEvent(deviceId, true);
}

// Sets the devices connected to a channel, the provider is told like after a change in iCUE
FAKE_EXPORT void Fake_SetChannel(const char *deviceId, int channel, int deviceCount, const int *types, const int *ledCounts)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(deviceId);
    if ((device == nullptr) || (channel < 0)) return;

    if (device->channels.size() <= static_cast<size_t>(channel))
        device->channels.resize(channel + 1);

    device->channels[channel].types.assign(types, types + deviceCount);
    device->channels[channel].ledCounts.assign(ledCounts, ledCounts + deviceCount);
    device->UpdateLeds();

    PostDeviceEvent(deviceId, true);
}

FAKE_EXPORT void Fake_RemoveDevice(const char *deviceId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    for (size_t i = 0; i < _devices.size(); i++)
        if (_devices[i].id == deviceId)
        {
            _devices.erase(_devices.begin() + i);
            PostDeviceEvent(deviceId, false);
            return;
        }
}

// Ends the session like a closed iCUE, a new connect starts the next one
FAKE_EXPORT void Fake_LoseSession()
{
    {
        std::lock_guard<std::recursive_mutex> lock(_lock);
        _isConnected = false;

        for (Device &device : _devices)
            device.isControlled = false;
    }

    PostState(CSS_ConnectionLost);
}

// Another client takes the exclusive control over the device
FAKE_EXPORT void Fake_TakeControl(const char *deviceId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(deviceId);
    if (device != nullptr)
        device->isTaken = true;
}

// Another client keeps the exclusive control, requests for it fail
FAKE_EXPORT void Fake_SetRefusesControl(int refusesControl)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _refusesControl = refusesControl != 0;
}

// Turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    for (Device &device : _devices)
        for (Led &led : device.leds)
        {
            led.color = {};
            led.color.id = led.id;
        }
}

// Copies the colors of the LEDs of the device, returns their number
FAKE_EXPORT int Fake_GetColors(const char *deviceId, CorsairLedColor *colors, int sizeMax)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(deviceId);
    if (device == nullptr) return 0;

    int count = 0;
    for (const Led &led : device->leds)
        if (count < sizeMax)
            colors[count++] = led.color;

    return count;
}

FAKE_EXPORT int Fake_IsConnected()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _isConnected ? 1 : 0;
}

FAKE_EXPORT int Fake_IsControlled(const char *deviceId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    Device *device = Find(deviceId);
    return (device != nullptr) && device->isControlled ? 1 : 0;
}

FAKE_EXPORT int Fake_GetControlRequests()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _controlRequests;
}

// The number of properties read but not freed yet
FAKE_EXPORT int Fake_GetOpenProperties()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _openProperties;
}
