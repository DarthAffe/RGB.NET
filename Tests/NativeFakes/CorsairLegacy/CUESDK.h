#pragma once

// The parts of the CUE SDK 3 used by RGB.NET, declared like the ones in RGB.NET.Devices.Corsair_Legacy/Native.
// Except for the errors the enums only contain the values the fake uses.

#include "../FakeExport.h"

const unsigned int CORSAIR_DEVICE_ID_MAX = 128;

enum CorsairDeviceType
{
    CDT_Unknown = 0
};

enum CorsairPhysicalLayout
{
    CPL_Invalid = 0
};

enum CorsairLogicalLayout
{
    CLL_Invalid = 0
};

enum CorsairDeviceCaps
{
    CDC_Lighting = 0x0001
};

enum CorsairError
{
    CE_Success = 0,
    CE_ServerNotFound = 1,
    CE_NoControl = 2,
    CE_ProtocolHandshakeMissing = 3,
    CE_IncompatibleProtocol = 4,
    CE_InvalidArguments = 5
};

enum CorsairChannelDeviceType
{
    CCDT_Invalid = 0
};

enum CorsairLedId
{
    CLI_Invalid = 0
};

struct CorsairChannelDeviceInfo
{
    CorsairChannelDeviceType type;
    int deviceLedCount;
};

struct CorsairChannelInfo
{
    int totalLedsCount;
    int devicesCount;
    CorsairChannelDeviceInfo *devices;
};

struct CorsairChannelsInfo
{
    int channelsCount;
    CorsairChannelInfo *channels;
};

struct CorsairDeviceInfo
{
    CorsairDeviceType type;
    const char *model;
    CorsairPhysicalLayout physicalLayout;
    CorsairLogicalLayout logicalLayout;
    int capsMask;
    int ledsCount;
    CorsairChannelsInfo channels;
    char deviceId[CORSAIR_DEVICE_ID_MAX];
};

struct CorsairLedPosition
{
    CorsairLedId ledId;
    double top;
    double left;
    double height;
    double width;
};

struct CorsairLedPositions
{
    int numberOfLed;
    CorsairLedPosition *pLedPosition;
};

struct CorsairLedColor
{
    CorsairLedId ledId;
    int r;
    int g;
    int b;
};

struct CorsairProtocolDetails
{
    const char *sdkVersion;
    const char *serverVersion;
    int sdkProtocolVersion;
    int serverProtocolVersion;
    bool breakingChanges;
};

FAKE_EXPORT CorsairProtocolDetails CorsairPerformProtocolHandshake();
FAKE_EXPORT CorsairError CorsairGetLastError();
FAKE_EXPORT bool CorsairSetLayerPriority(int priority);
FAKE_EXPORT int CorsairGetDeviceCount();
FAKE_EXPORT CorsairDeviceInfo *CorsairGetDeviceInfo(int deviceIndex);
FAKE_EXPORT CorsairLedPositions *CorsairGetLedPositionsByDeviceIndex(int deviceIndex);
FAKE_EXPORT bool CorsairSetLedsColorsBufferByDeviceIndex(int deviceIndex, int size, CorsairLedColor *ledsColors);
FAKE_EXPORT bool CorsairSetLedsColorsFlushBuffer();
