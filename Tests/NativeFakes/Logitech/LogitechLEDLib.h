#pragma once

// The parts of the Logitech LED SDK used by RGB.NET, declared like the ones in RGB.NET.Devices.Logitech/Native.
// The key names and device types are passed through as numbers, so their values are not needed.

#include "../FakeExport.h"

#define LOGI_DEVICETYPE_MONOCHROME (1 << 0)
#define LOGI_DEVICETYPE_RGB        (1 << 1)
#define LOGI_DEVICETYPE_PERKEY_RGB (1 << 2)
#define LOGI_DEVICETYPE_ALL        (LOGI_DEVICETYPE_MONOCHROME | LOGI_DEVICETYPE_RGB | LOGI_DEVICETYPE_PERKEY_RGB)

namespace LogiLed
{
    enum KeyName : int { };
    enum DeviceType : int { };
}

FAKE_EXPORT bool LogiLedInit();
FAKE_EXPORT void LogiLedShutdown();
FAKE_EXPORT bool LogiLedSetTargetDevice(int targetDevice);
FAKE_EXPORT bool LogiLedSaveCurrentLighting();
FAKE_EXPORT bool LogiLedRestoreLighting();
FAKE_EXPORT bool LogiLedSetLighting(int redPercentage, int greenPercentage, int bluePercentage);
FAKE_EXPORT bool LogiLedSetLightingForKeyWithKeyName(LogiLed::KeyName keyName, int redPercentage, int greenPercentage, int bluePercentage);
FAKE_EXPORT bool LogiLedSetLightingForTargetZone(LogiLed::DeviceType deviceType, int zone, int redPercentage, int greenPercentage, int bluePercentage);
