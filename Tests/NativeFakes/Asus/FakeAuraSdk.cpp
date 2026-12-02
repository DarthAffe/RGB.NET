// A fake of the Asus Aura SDK, a COM server built against the interfaces of its type library. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests plug devices, stop the Aura service and look at the lights.
// The class object is registered in the multithreaded apartment of the process, so the AuraSdk class is created without touching the registry.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <objbase.h>
#include <oleauto.h>

#include "AuraServiceLib.h"

#include <atomic>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

#include "../FakeExport.h"

namespace
{
    const ULONG KEYBOARD_RGB = 0x80000;
    const ULONG NB_KB_RGB = 0x81000;

    struct LightState
    {
        BYTE red = 0;
        BYTE green = 0;
        BYTE blue = 0;
        ULONG shown = 0; // 0x00BBGGRR after the last apply
    };

    struct KeyState
    {
        USHORT code = 0;
        LightState light;
    };

    struct DeviceState
    {
        ULONG type = 0;
        std::wstring name;
        std::vector<LightState> lights;
        std::vector<KeyState> keys;
        bool isPlugged = true;

        bool HasKeys() const { return (type == KEYBOARD_RGB) || (type == NB_KB_RGB); }
    };

    std::recursive_mutex _lock;
    std::vector<std::shared_ptr<DeviceState>> _devices;
    bool _isRunning = true;
    bool _isControlled = false;
    int _generation = 0; // a restarted service disconnects the objects of the old one
    int _uncontrolledApplies = 0;
    int _foreignApartmentCalls = 0;
    DWORD _registration = 0;

    ULONG ToColor(const LightState &light) { return light.red | (static_cast<ULONG>(light.green) << 8) | (static_cast<ULONG>(light.blue) << 16); }

    // the SDK is only used from the multithreaded apartment, the source generated COM of the provider doesnt marshal between apartments
    void CheckApartment()
    {
        APTTYPE type;
        APTTYPEQUALIFIER qualifier;
        if (FAILED(CoGetApartmentType(&type, &qualifier)) || (type != APTTYPE_MTA))
            _foreignApartmentCalls++;
    }

    HRESULT CheckService(int generation)
    {
        CheckApartment();
        return _isRunning && (generation == _generation) ? S_OK : RPC_E_DISCONNECTED;
    }

    HRESULT Check(int generation, const DeviceState &device)
    {
        HRESULT result = CheckService(generation);
        if (FAILED(result)) return result;

        return device.isPlugged ? S_OK : E_FAIL;
    }

    // IUnknown and the IDispatch of the dual interfaces, they're only called early bound
    template <typename TInterface>
    class Object : public TInterface
    {
    private:
        std::atomic<ULONG> _references { 1 };

    protected:
        const int _generation;

        explicit Object(int generation) : _generation(generation) { }

        virtual void *Find(REFIID iid)
        {
            return (iid == IID_IUnknown) || (iid == IID_IDispatch) || (iid == __uuidof(TInterface)) ? static_cast<TInterface *>(this) : nullptr;
        }

    public:
        virtual ~Object() = default;

        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void **object) override
        {
            if (object == nullptr) return E_POINTER;

            *object = Find(iid);
            if (*object == nullptr) return E_NOINTERFACE;

            this->AddRef();
            return S_OK;
        }

        ULONG STDMETHODCALLTYPE AddRef() override { return ++_references; }

        ULONG STDMETHODCALLTYPE Release() override
        {
            ULONG references = --_references;
            if (references == 0)
                delete this;

            return references;
        }

        HRESULT STDMETHODCALLTYPE GetTypeInfoCount(UINT *count) override
        {
            if (count == nullptr) return E_POINTER;

            *count = 0;
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE GetTypeInfo(UINT, LCID, ITypeInfo **) override { return E_NOTIMPL; }
        HRESULT STDMETHODCALLTYPE GetIDsOfNames(REFIID, LPOLESTR *, UINT, LCID, DISPID *) override { return E_NOTIMPL; }
        HRESULT STDMETHODCALLTYPE Invoke(DISPID, REFIID, LCID, WORD, DISPPARAMS *, VARIANT *, EXCEPINFO *, UINT *) override { return E_NOTIMPL; }
    };

    // a light of a device or a key of a keyboard
    class Light final : public Object<IAuraRgbKey>
    {
    private:
        std::shared_ptr<DeviceState> _device;
        LightState &_light;
        USHORT _code;
        bool _isKey;

    protected:
        void *Find(REFIID iid) override
        {
            if (iid == __uuidof(IAuraRgbLight)) return static_cast<IAuraRgbLight *>(this);
            return (iid == __uuidof(IAuraRgbKey)) && !_isKey ? nullptr : Object::Find(iid);
        }

    public:
        Light(int generation, std::shared_ptr<DeviceState> device, LightState &light, USHORT code, bool isKey)
            : Object(generation), _device(std::move(device)), _light(light), _code(code), _isKey(isKey) { }

        HRESULT Get(BYTE LightState::*component, BYTE *value)
        {
            if (value == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = Check(_generation, *_device);
            if (SUCCEEDED(result))
                *value = _light.*component;

            return result;
        }

        HRESULT Put(BYTE LightState::*component, BYTE value)
        {
            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = Check(_generation, *_device);
            if (SUCCEEDED(result))
                _light.*component = value;

            return result;
        }

        HRESULT STDMETHODCALLTYPE get_Red(BYTE *value) override { return Get(&LightState::red, value); }
        HRESULT STDMETHODCALLTYPE put_Red(BYTE value) override { return Put(&LightState::red, value); }
        HRESULT STDMETHODCALLTYPE get_Green(BYTE *value) override { return Get(&LightState::green, value); }
        HRESULT STDMETHODCALLTYPE put_Green(BYTE value) override { return Put(&LightState::green, value); }
        HRESULT STDMETHODCALLTYPE get_Blue(BYTE *value) override { return Get(&LightState::blue, value); }
        HRESULT STDMETHODCALLTYPE put_Blue(BYTE value) override { return Put(&LightState::blue, value); }

        HRESULT STDMETHODCALLTYPE get_Name(BSTR *name) override
        {
            if (name == nullptr) return E_POINTER;

            *name = SysAllocString(_isKey ? L"Key" : L"Light");
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Color(ULONG *value) override
        {
            if (value == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            *value = ToColor(_light);
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE put_Color(ULONG value) override
        {
            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = Check(_generation, *_device);
            if (FAILED(result)) return result;

            _light.red = static_cast<BYTE>(value);
            _light.green = static_cast<BYTE>(value >> 8);
            _light.blue = static_cast<BYTE>(value >> 16);
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Code(USHORT *code) override
        {
            if (code == nullptr) return E_POINTER;

            *code = _code;
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_X(long *x) override
        {
            if (x == nullptr) return E_POINTER;

            *x = 0;
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Y(long *y) override
        {
            if (y == nullptr) return E_POINTER;

            *y = 0;
            return S_OK;
        }
    };

    class LightCollection final : public Object<IAuraRgbLightCollection>
    {
    private:
        std::shared_ptr<DeviceState> _device;

    public:
        LightCollection(int generation, std::shared_ptr<DeviceState> device) : Object(generation), _device(std::move(device)) { }

        HRESULT STDMETHODCALLTYPE get__NewEnum(IUnknown **) override { return E_NOTIMPL; }

        HRESULT STDMETHODCALLTYPE get_Count(long *count) override
        {
            if (count == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            *count = static_cast<long>(_device->lights.size());
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Item(long index, IAuraRgbLight **light) override
        {
            if (light == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            if ((index < 0) || (static_cast<size_t>(index) >= _device->lights.size())) return E_INVALIDARG;

            *light = new Light(_generation, _device, _device->lights[index], 0, false);
            return S_OK;
        }
    };

    class KeyCollection final : public Object<IAuraRgbKeyCollection>
    {
    private:
        std::shared_ptr<DeviceState> _device;

    public:
        KeyCollection(int generation, std::shared_ptr<DeviceState> device) : Object(generation), _device(std::move(device)) { }

        HRESULT STDMETHODCALLTYPE get__NewEnum(IUnknown **) override { return E_NOTIMPL; }

        HRESULT STDMETHODCALLTYPE get_Count(long *count) override
        {
            if (count == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            *count = static_cast<long>(_device->keys.size());
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Item(long index, IAuraRgbKey **key) override
        {
            if (key == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            if ((index < 0) || (static_cast<size_t>(index) >= _device->keys.size())) return E_INVALIDARG;

            KeyState &state = _device->keys[index];
            *key = new Light(_generation, _device, state.light, state.code, true);
            return S_OK;
        }
    };

    // every device is a sync device, keyboards are sync keyboards as well
    class Device final : public Object<IAuraSyncKeyboard>
    {
    private:
        std::shared_ptr<DeviceState> _device;

    protected:
        void *Find(REFIID iid) override
        {
            if (iid == __uuidof(IAuraSyncDevice)) return static_cast<IAuraSyncDevice *>(this);
            return (iid == __uuidof(IAuraSyncKeyboard)) && !_device->HasKeys() ? nullptr : Object::Find(iid);
        }

    public:
        Device(int generation, std::shared_ptr<DeviceState> device) : Object(generation), _device(std::move(device)) { }

        HRESULT STDMETHODCALLTYPE get_Lights(IAuraRgbLightCollection **lights) override
        {
            if (lights == nullptr) return E_POINTER;

            *lights = new LightCollection(_generation, _device);
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Type(ULONG *type) override
        {
            if (type == nullptr) return E_POINTER;

            *type = _device->type;
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Name(BSTR *name) override
        {
            if (name == nullptr) return E_POINTER;

            *name = SysAllocString(_device->name.c_str());
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Width(ULONG *width) override
        {
            if (width == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            *width = static_cast<ULONG>(_device->lights.size());
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Height(ULONG *height) override
        {
            if (height == nullptr) return E_POINTER;

            *height = 1;
            return S_OK;
        }

        // the lights only show their colors after an apply, and only while the SDK has the control
        HRESULT STDMETHODCALLTYPE Apply() override
        {
            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = Check(_generation, *_device);
            if (FAILED(result)) return result;

            if (!_isControlled)
            {
                _uncontrolledApplies++;
                return S_OK;
            }

            for (LightState &light : _device->lights)
                light.shown = ToColor(light);
            for (KeyState &key : _device->keys)
                key.light.shown = ToColor(key.light);

            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Key(USHORT keyCode, IAuraRgbLight **light) override
        {
            if (light == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            for (KeyState &key : _device->keys)
                if (key.code == keyCode)
                {
                    *light = new Light(_generation, _device, key.light, key.code, true);
                    return S_OK;
                }

            return E_INVALIDARG;
        }

        HRESULT STDMETHODCALLTYPE get_Keys(IAuraRgbKeyCollection **keys) override
        {
            if (keys == nullptr) return E_POINTER;

            *keys = new KeyCollection(_generation, _device);
            return S_OK;
        }
    };

    class DeviceCollection final : public Object<IAuraSyncDeviceCollection>
    {
    private:
        std::vector<std::shared_ptr<DeviceState>> _devices;

    public:
        DeviceCollection(int generation, std::vector<std::shared_ptr<DeviceState>> devices) : Object(generation), _devices(std::move(devices)) { }

        HRESULT STDMETHODCALLTYPE get__NewEnum(IUnknown **) override { return E_NOTIMPL; }

        HRESULT STDMETHODCALLTYPE get_Count(long *count) override
        {
            if (count == nullptr) return E_POINTER;

            *count = static_cast<long>(_devices.size());
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE get_Item(long index, IAuraSyncDevice **device) override
        {
            if (device == nullptr) return E_POINTER;
            if ((index < 0) || (static_cast<size_t>(index) >= _devices.size())) return E_INVALIDARG;

            *device = static_cast<IAuraSyncDevice *>(new Device(_generation, _devices[index]));
            return S_OK;
        }
    };

    class Sdk final : public Object<IAuraSdk2>
    {
    protected:
        void *Find(REFIID iid) override
        {
            return iid == __uuidof(IAuraSdk) ? static_cast<IAuraSdk *>(this) : Object::Find(iid);
        }

    public:
        explicit Sdk(int generation) : Object(generation) { }

        HRESULT STDMETHODCALLTYPE Enumerate(ULONG devType, IAuraSyncDeviceCollection **devices) override
        {
            if (devices == nullptr) return E_POINTER;

            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = CheckService(_generation);
            if (FAILED(result)) return result;

            std::vector<std::shared_ptr<DeviceState>> found;
            for (const std::shared_ptr<DeviceState> &device : ::_devices)
                if (device->isPlugged && ((devType == 0) || (device->type == devType)))
                    found.push_back(device);

            *devices = new DeviceCollection(_generation, found);
            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE SwitchMode() override
        {
            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = CheckService(_generation);
            if (SUCCEEDED(result))
                _isControlled = true;

            return result;
        }

        HRESULT STDMETHODCALLTYPE ReleaseControl(ULONG) override
        {
            std::lock_guard<std::recursive_mutex> lock(_lock);
            HRESULT result = CheckService(_generation);
            if (SUCCEEDED(result))
                _isControlled = false;

            return result;
        }
    };

    class Factory final : public IClassFactory
    {
    public:
        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void **object) override
        {
            if (object == nullptr) return E_POINTER;

            *object = (iid == IID_IUnknown) || (iid == IID_IClassFactory) ? static_cast<IClassFactory *>(this) : nullptr;
            return *object != nullptr ? S_OK : E_NOINTERFACE;
        }

        // the factory lives as long as the fake
        ULONG STDMETHODCALLTYPE AddRef() override { return 2; }
        ULONG STDMETHODCALLTYPE Release() override { return 1; }

        HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown *outer, REFIID iid, void **object) override
        {
            if (object == nullptr) return E_POINTER;

            *object = nullptr;
            if (outer != nullptr) return CLASS_E_NOAGGREGATION;

            Sdk *sdk;
            {
                std::lock_guard<std::recursive_mutex> lock(_lock);
                CheckApartment();
                if (!_isRunning) return CO_E_SERVER_EXEC_FAILURE;

                sdk = new Sdk(_generation);
            }

            HRESULT result = sdk->QueryInterface(iid, object);
            sdk->Release();
            return result;
        }

        HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
    };

    Factory _factory;
}

// ---------------------------------------------------------------- control of the tests

// registers the AuraSdk class for the multithreaded apartment of the process
// the objects can outlive the tests until their finalizers ran, so the fake stays loaded
FAKE_EXPORT HRESULT Fake_Register()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (_registration != 0) return S_OK;

    HMODULE module;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN, reinterpret_cast<LPCWSTR>(&Fake_Register), &module))
        return HRESULT_FROM_WIN32(GetLastError());

    HRESULT result = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(result)) return result;

    return CoRegisterClassObject(__uuidof(AuraSdk), &_factory, CLSCTX_INPROC_SERVER, REGCLS_MULTIPLEUSE, &_registration);
}

// forgets everything and revokes the class, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if ((_registration != 0) && SUCCEEDED(CoInitializeEx(nullptr, COINIT_MULTITHREADED)))
    {
        CoRevokeClassObject(_registration);
        _registration = 0;
    }

    _devices.clear();
    _isRunning = true;
    _isControlled = false;
    _generation++;
    _uncontrolledApplies = 0;
    _foreignApartmentCalls = 0;
}

// plugs a device in, keyboards get the specified keys
FAKE_EXPORT void Fake_AddDevice(ULONG type, const wchar_t *name, int lightCount, const USHORT *keyCodes, int keyCount)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    std::shared_ptr<DeviceState> device = std::make_shared<DeviceState>();
    device->type = type;
    device->name = name;
    device->lights.resize(lightCount);
    for (int i = 0; i < keyCount; i++)
    {
        KeyState key;
        key.code = keyCodes[i];
        device->keys.push_back(key);
    }

    _devices.push_back(device);
}

FAKE_EXPORT void Fake_RemoveDevice(const wchar_t *name)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    for (size_t i = 0; i < _devices.size(); i++)
        if (_devices[i]->name == name)
        {
            _devices[i]->isPlugged = false;
            _devices.erase(_devices.begin() + i);
            return;
        }
}

// stops or starts the Aura service, the objects of a stopped one stay disconnected
FAKE_EXPORT void Fake_SetRunning(int isRunning)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = isRunning != 0;
    if (!_isRunning)
    {
        _isControlled = false;
        _generation++;
    }
}

// turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearColors()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    for (std::shared_ptr<DeviceState> &device : _devices)
    {
        for (LightState &light : device->lights)
            light.shown = 0;
        for (KeyState &key : device->keys)
            key.light.shown = 0;
    }
}

// the number of lights and keys of the device showing the color, 0x00BBGGRR
FAKE_EXPORT int Fake_CountShown(const wchar_t *name, ULONG color)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    int count = 0;
    for (std::shared_ptr<DeviceState> &device : _devices)
        if (device->name == name)
        {
            for (const LightState &light : device->lights)
                if (light.shown == color)
                    count++;
            for (const KeyState &key : device->keys)
                if (key.light.shown == color)
                    count++;
        }

    return count;
}

FAKE_EXPORT int Fake_IsControlled()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _isControlled ? 1 : 0;
}

// the number of applies while the SDK didn't have the control
FAKE_EXPORT int Fake_GetUncontrolledApplies()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _uncontrolledApplies;
}

// the number of calls from outside the multithreaded apartment
FAKE_EXPORT int Fake_GetForeignApartmentCalls()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _foreignApartmentCalls;
}
