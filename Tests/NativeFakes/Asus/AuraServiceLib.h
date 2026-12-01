#pragma once

// The interfaces of the Aura SDK used by RGB.NET, transcribed from its type library as imported in RGB.NET.Devices.Asus/lib/Interop.AuraServiceLib.dll.
// All of them are dual, so the members follow the ones of IDispatch in the order of the type library.

#include <oaidl.h>

struct IAuraSyncDevice;
struct IAuraSyncDeviceCollection;
struct IAuraRgbLight;
struct IAuraRgbLightCollection;
struct IAuraRgbKey;
struct IAuraRgbKeyCollection;

// coclass AuraSdk
class __declspec(uuid("05921124-5057-483E-A037-E9497B523590")) AuraSdk;

struct __declspec(uuid("3CED2297-27BD-492C-9934-D1D153B0FAC1")) __declspec(novtable) IAuraSdk : public IDispatch
{
    virtual HRESULT STDMETHODCALLTYPE Enumerate(ULONG devType, IAuraSyncDeviceCollection **devices) = 0;
    virtual HRESULT STDMETHODCALLTYPE SwitchMode() = 0;
};

struct __declspec(uuid("EE69DBAE-33FF-4E45-B378-01797A59852D")) __declspec(novtable) IAuraSdk2 : public IAuraSdk
{
    virtual HRESULT STDMETHODCALLTYPE ReleaseControl(ULONG reserve) = 0;
};

struct __declspec(uuid("87FC56AB-99CA-4FD3-B561-2EEDD719DA57")) __declspec(novtable) IAuraSyncDeviceCollection : public IDispatch
{
    virtual HRESULT STDMETHODCALLTYPE get__NewEnum(IUnknown **enumerator) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Count(long *count) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Item(long index, IAuraSyncDevice **device) = 0;
};

struct __declspec(uuid("6A30D789-F5DA-4F26-BF09-6DFB9DEDF91E")) __declspec(novtable) IAuraSyncDevice : public IDispatch
{
    virtual HRESULT STDMETHODCALLTYPE get_Lights(IAuraRgbLightCollection **lights) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Type(ULONG *type) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Name(BSTR *name) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Width(ULONG *width) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Height(ULONG *height) = 0;
    virtual HRESULT STDMETHODCALLTYPE Apply() = 0;
};

struct __declspec(uuid("87B03DD6-59E6-44F5-8772-56A7494F9900")) __declspec(novtable) IAuraSyncKeyboard : public IAuraSyncDevice
{
    virtual HRESULT STDMETHODCALLTYPE get_Key(USHORT keyCode, IAuraRgbLight **light) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Keys(IAuraRgbKeyCollection **keys) = 0;
};

struct __declspec(uuid("003065BC-B562-454E-ADCB-A9B70042D486")) __declspec(novtable) IAuraRgbLightCollection : public IDispatch
{
    virtual HRESULT STDMETHODCALLTYPE get__NewEnum(IUnknown **enumerator) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Count(long *count) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Item(long index, IAuraRgbLight **light) = 0;
};

struct __declspec(uuid("9AF6260E-4311-417D-B3EF-B85A34CF3244")) __declspec(novtable) IAuraRgbLight : public IDispatch
{
    virtual HRESULT STDMETHODCALLTYPE get_Red(BYTE *value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_Red(BYTE value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Green(BYTE *value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_Green(BYTE value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Blue(BYTE *value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_Blue(BYTE value) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Name(BSTR *name) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Color(ULONG *value) = 0;
    virtual HRESULT STDMETHODCALLTYPE put_Color(ULONG value) = 0;
};

struct __declspec(uuid("95E6C828-6DE4-441E-873A-C44AE850F3A2")) __declspec(novtable) IAuraRgbKey : public IAuraRgbLight
{
    virtual HRESULT STDMETHODCALLTYPE get_Code(USHORT *code) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_X(long *x) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Y(long *y) = 0;
};

struct __declspec(uuid("81C61F82-4DA0-4081-BDDE-108E1FCDDA7F")) __declspec(novtable) IAuraRgbKeyCollection : public IDispatch
{
    virtual HRESULT STDMETHODCALLTYPE get__NewEnum(IUnknown **enumerator) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Count(long *count) = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Item(long index, IAuraRgbKey **key) = 0;
};
