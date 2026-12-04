#pragma once

// The parts of the iCUE SDK 4 used by RGB.NET, declared like the ones in RGB.NET.Devices.Corsair/Native.
// Except for the errors and session states the enums only contain the values the fake uses.

#include "../FakeExport.h"

const unsigned int CORSAIR_STRING_SIZE_M = 128;

typedef char CorsairDeviceId[CORSAIR_STRING_SIZE_M];
typedef unsigned int CorsairLedLuid;

enum CorsairError
{
    CE_Success = 0,
    CE_NotConnected = 1,
    CE_NoControl = 2,
    CE_IncompatibleProtocol = 3,
    CE_InvalidArguments = 4,
    CE_InvalidOperation = 5,
    CE_DeviceNotFound = 6,
    CE_NotAllowed = 7
};

enum CorsairSessionState
{
    CSS_Invalid = 0,
    CSS_Closed = 1,
    CSS_Connecting = 2,
    CSS_Timeout = 3,
    CSS_ConnectionRefused = 4,
    CSS_ConnectionLost = 5,
    CSS_Connected = 6
};

enum CorsairDeviceType
{
    CDT_Unknown = 0x0000,
    CDT_Keyboard = 0x0001
};

enum CorsairEventId
{
    CEI_Invalid = 0,
    CEI_DeviceConnectionStatusChangedEvent = 1
};

enum CorsairDevicePropertyId
{
    CDPI_Invalid = 0,
    CDPI_PhysicalLayout = 6,
    CDPI_LogicalLayout = 7,
    CDPI_ChannelLedCount = 10,
    CDPI_ChannelDeviceCount = 11,
    CDPI_ChannelDeviceLedCountArray = 12,
    CDPI_ChannelDeviceTypeArray = 13
};

enum CorsairDataType
{
    CT_Int32 = 1,
    CT_Int32_Array = 17
};

enum CorsairPhysicalLayout
{
    CPL_US = 1
};

enum CorsairLogicalLayout
{
    CLL_US_Int = 1
};

enum CorsairAccessLevel
{
    CAL_Shared = 0
};

struct CorsairVersion
{
    int major;
    int minor;
    int patch;
};

struct CorsairSessionDetails
{
    CorsairVersion clientVersion;
    CorsairVersion serverVersion;
    CorsairVersion serverHostVersion;
};

struct CorsairSessionStateChanged
{
    CorsairSessionState state;
    CorsairSessionDetails details;
};

struct CorsairDeviceInfo
{
    CorsairDeviceType type;
    CorsairDeviceId id;
    char serial[CORSAIR_STRING_SIZE_M];
    char model[CORSAIR_STRING_SIZE_M];
    int ledCount;
    int channelCount;
};

struct CorsairLedPosition
{
    CorsairLedLuid id;
    double cx;
    double cy;
};

struct CorsairDeviceFilter
{
    int deviceTypeMask;
};

struct CorsairDeviceConnectionStatusChangedEvent
{
    CorsairDeviceId deviceId;
    bool isConnected;
};

struct CorsairKeyEvent;

struct CorsairEvent
{
    CorsairEventId id;
    union
    {
        const CorsairDeviceConnectionStatusChangedEvent *deviceConnectionStatusChangedEvent;
        const CorsairKeyEvent *keyEvent;
    };
};

struct CorsairDataType_BooleanArray
{
    bool *items;
    unsigned int count;
};

struct CorsairDataType_Int32Array
{
    int *items;
    unsigned int count;
};

struct CorsairDataType_Float64Array
{
    double *items;
    unsigned int count;
};

struct CorsairDataType_StringArray
{
    char **items;
    unsigned int count;
};

union CorsairDataValue
{
    bool boolean;
    int int32;
    double float64;
    char *string;
    CorsairDataType_BooleanArray boolean_array;
    CorsairDataType_Int32Array int32_array;
    CorsairDataType_Float64Array float64_array;
    CorsairDataType_StringArray string_array;
};

struct CorsairProperty
{
    CorsairDataType type;
    CorsairDataValue value;
};

struct CorsairLedColor
{
    CorsairLedLuid id;
    unsigned char r;
    unsigned char g;
    unsigned char b;
    unsigned char a;
};

typedef void (*CorsairSessionStateChangedHandler)(void *context, const CorsairSessionStateChanged *eventData);
typedef void (*CorsairEventHandler)(void *context, const CorsairEvent *event);

FAKE_EXPORT CorsairError CorsairConnect(CorsairSessionStateChangedHandler onStateChanged, void *context);
FAKE_EXPORT CorsairError CorsairGetSessionDetails(CorsairSessionDetails *details);
FAKE_EXPORT CorsairError CorsairDisconnect();
FAKE_EXPORT CorsairError CorsairGetDevices(const CorsairDeviceFilter *filter, int sizeMax, CorsairDeviceInfo *devices, int *size);
FAKE_EXPORT CorsairError CorsairGetDeviceInfo(const CorsairDeviceId deviceId, CorsairDeviceInfo *deviceInfo);
FAKE_EXPORT CorsairError CorsairGetLedPositions(const CorsairDeviceId deviceId, int sizeMax, CorsairLedPosition *ledPositions, int *size);
FAKE_EXPORT CorsairError CorsairSubscribeForEvents(CorsairEventHandler onEvent, void *context);
FAKE_EXPORT CorsairError CorsairUnsubscribeFromEvents();
FAKE_EXPORT CorsairError CorsairReadDeviceProperty(const CorsairDeviceId deviceId, CorsairDevicePropertyId propertyId, unsigned int index, CorsairProperty *property);
FAKE_EXPORT CorsairError CorsairFreeProperty(CorsairProperty *property);
FAKE_EXPORT CorsairError CorsairSetLedColors(const CorsairDeviceId deviceId, int size, const CorsairLedColor *ledColors);
FAKE_EXPORT CorsairError CorsairGetLedColors(const CorsairDeviceId deviceId, int size, CorsairLedColor *ledColors);
FAKE_EXPORT CorsairError CorsairRequestControl(const CorsairDeviceId deviceId, CorsairAccessLevel accessLevel);
FAKE_EXPORT CorsairError CorsairReleaseControl(const CorsairDeviceId deviceId);
