#pragma once

// The parts of the Cooler Master SDK used by RGB.NET, declared like the ones in RGB.NET.Devices.CoolerMaster/Native.
// The enums only contain the values the fake uses, it knows all devices up to DEV_MM831.

#include "../FakeExport.h"

#define MAX_LED_ROW    8
#define MAX_LED_COLUMN 24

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

enum DEVICE_INDEX
{
    DEV_MM831 = 25
};

enum LAYOUT_KEYBOARD
{
    LAYOUT_UNINIT = 0
};

FAKE_EXPORT int GetCM_SDK_DllVer();
FAKE_EXPORT bool IsDevicePlug(DEVICE_INDEX devIndex);
FAKE_EXPORT LAYOUT_KEYBOARD GetDeviceLayout(DEVICE_INDEX devIndex);
FAKE_EXPORT bool EnableLedControl(bool bEnable, DEVICE_INDEX devIndex);
FAKE_EXPORT bool SetAllLedColor(COLOR_MATRIX colorMatrix, DEVICE_INDEX devIndex);
