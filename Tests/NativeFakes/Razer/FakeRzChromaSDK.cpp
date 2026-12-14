// A fake of the Razer Chroma SDK, built against its official types. It behaves like the SDK as far as the provider uses it,
// the Fake_ functions let the tests stop the Chroma service and look at the effects shown on the endpoints.
// The SDK has no header declaring its functions, they are declared like in the documentation of the SDK.

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>

#include "RzChromaSDKTypes.h"
#include "RzErrors.h"

#include <algorithm>
#include <cstring>
#include <mutex>
#include <vector>

#include "../FakeExport.h"

using namespace ChromaSDK;

namespace
{
    enum Endpoint
    {
        Endpoint_Keyboard,
        Endpoint_Mouse,
        Endpoint_Headset,
        Endpoint_Mousepad,
        Endpoint_Keypad,
        Endpoint_ChromaLink,
        Endpoint_Count
    };

    struct Effect
    {
        RZEFFECTID id = {};
        Endpoint endpoint = Endpoint_Keyboard;
        std::vector<RZCOLOR> colors;
    };

    std::recursive_mutex _lock;
    bool _isRunning = true;
    bool _isInitialized = false;
    RZRESULT _initResult = RZRESULT_SUCCESS;
    unsigned long _nextEffectId = 0;
    std::vector<Effect> _effects;
    std::vector<RZCOLOR> _shown[Endpoint_Count];

    bool IsSame(const RZEFFECTID &a, const RZEFFECTID &b) { return std::memcmp(&a, &b, sizeof(RZEFFECTID)) == 0; }

    RZRESULT CheckSession()
    {
        if (!_isRunning) return RZRESULT_SERVICE_NOT_ACTIVE;
        if (!_isInitialized) return RZRESULT_NOT_VALID_STATE;

        return RZRESULT_SUCCESS;
    }

    // Only the custom effects used by RGB.NET are known
    template <typename TEffect>
    RZRESULT Create(Endpoint endpoint, int type, int customType, PRZPARAM param, RZEFFECTID *effectId)
    {
        std::lock_guard<std::recursive_mutex> lock(_lock);

        RZRESULT result = CheckSession();
        if (result != RZRESULT_SUCCESS) return result;
        if ((type != customType) || (param == nullptr)) return RZRESULT_INVALID_PARAMETER;

        // The whole struct is read like by the SDK, a buffer of the client that is too small shows up here
        TEffect data = *static_cast<const TEffect *>(param);
        const RZCOLOR *colors = reinterpret_cast<const RZCOLOR *>(&data.Color);

        Effect effect;
        effect.endpoint = endpoint;
        effect.colors.assign(colors, colors + (sizeof(data.Color) / sizeof(RZCOLOR)));

        // Without an id the effect is shown at once
        if (effectId == nullptr)
        {
            _shown[endpoint] = effect.colors;
            return RZRESULT_SUCCESS;
        }

        effect.id.Data1 = ++_nextEffectId;
        effect.id.Data4[7] = 0xFA;
        *effectId = effect.id;
        _effects.push_back(effect);
        return RZRESULT_SUCCESS;
    }
}

// ---------------------------------------------------------------- SDK

FAKE_EXPORT RZRESULT Init()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isRunning) return RZRESULT_SERVICE_NOT_ACTIVE;
    if (_isInitialized) return RZRESULT_ALREADY_INITIALIZED;
    if (_initResult != RZRESULT_SUCCESS) return _initResult;

    _isInitialized = true;
    return RZRESULT_SUCCESS;
}

// The effects of the client end with it
FAKE_EXPORT RZRESULT UnInit()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if (!_isInitialized) return RZRESULT_NOT_VALID_STATE;

    _isInitialized = false;
    _effects.clear();
    return RZRESULT_SUCCESS;
}

FAKE_EXPORT RZRESULT CreateKeyboardEffect(Keyboard::EFFECT_TYPE effect, PRZPARAM param, RZEFFECTID *effectId)
{
    return Create<Keyboard::v2::CUSTOM_EFFECT_TYPE>(Endpoint_Keyboard, effect, Keyboard::CHROMA_CUSTOM2, param, effectId);
}

FAKE_EXPORT RZRESULT CreateMouseEffect(Mouse::EFFECT_TYPE effect, PRZPARAM param, RZEFFECTID *effectId)
{
    return Create<Mouse::CUSTOM_EFFECT_TYPE2>(Endpoint_Mouse, effect, Mouse::CHROMA_CUSTOM2, param, effectId);
}

FAKE_EXPORT RZRESULT CreateHeadsetEffect(Headset::EFFECT_TYPE effect, PRZPARAM param, RZEFFECTID *effectId)
{
    return Create<Headset::CUSTOM_EFFECT_TYPE>(Endpoint_Headset, effect, Headset::CHROMA_CUSTOM, param, effectId);
}

FAKE_EXPORT RZRESULT CreateMousepadEffect(Mousepad::EFFECT_TYPE effect, PRZPARAM param, RZEFFECTID *effectId)
{
    return Create<Mousepad::v2::CUSTOM_EFFECT_TYPE>(Endpoint_Mousepad, effect, Mousepad::CHROMA_CUSTOM2, param, effectId);
}

FAKE_EXPORT RZRESULT CreateKeypadEffect(Keypad::EFFECT_TYPE effect, PRZPARAM param, RZEFFECTID *effectId)
{
    return Create<Keypad::CUSTOM_EFFECT_TYPE>(Endpoint_Keypad, effect, Keypad::CHROMA_CUSTOM, param, effectId);
}

FAKE_EXPORT RZRESULT CreateChromaLinkEffect(ChromaLink::EFFECT_TYPE effect, PRZPARAM param, RZEFFECTID *effectId)
{
    return Create<ChromaLink::CUSTOM_EFFECT_TYPE>(Endpoint_ChromaLink, effect, ChromaLink::CHROMA_CUSTOM, param, effectId);
}

FAKE_EXPORT RZRESULT SetEffect(RZEFFECTID effectId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    RZRESULT result = CheckSession();
    if (result != RZRESULT_SUCCESS) return result;

    for (const Effect &effect : _effects)
        if (IsSame(effect.id, effectId))
        {
            _shown[effect.endpoint] = effect.colors;
            return RZRESULT_SUCCESS;
        }

    return RZRESULT_NOT_FOUND;
}

FAKE_EXPORT RZRESULT DeleteEffect(RZEFFECTID effectId)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);

    RZRESULT result = CheckSession();
    if (result != RZRESULT_SUCCESS) return result;

    for (size_t i = 0; i < _effects.size(); i++)
        if (IsSame(_effects[i].id, effectId))
        {
            _effects.erase(_effects.begin() + i);
            return RZRESULT_SUCCESS;
        }

    return RZRESULT_NOT_FOUND;
}

// ---------------------------------------------------------------- control of the tests

// Forgets everything, called between the tests while no provider uses the SDK
FAKE_EXPORT void Fake_Reset()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = true;
    _isInitialized = false;
    _initResult = RZRESULT_SUCCESS;
    _nextEffectId = 0;
    _effects.clear();
    for (std::vector<RZCOLOR> &shown : _shown)
        shown.clear();
}

// Stops or starts the Chroma service, the clients and their effects end with it
FAKE_EXPORT void Fake_SetRunning(int isRunning)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _isRunning = isRunning != 0;
    if (!_isRunning)
    {
        _isInitialized = false;
        _effects.clear();
    }
}

// Lets Init fail with the specified result, RZRESULT_SUCCESS lets it work again
FAKE_EXPORT void Fake_SetInitResult(RZRESULT result)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    _initResult = result;
}

// Turns all LEDs off, like hardware that lost its colors
FAKE_EXPORT void Fake_ClearShown()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    for (std::vector<RZCOLOR> &shown : _shown)
        std::fill(shown.begin(), shown.end(), 0);
}

// Copies the colors shown on the endpoint, returns their number, 0 if it never showed an effect
FAKE_EXPORT int Fake_GetShown(int endpoint, RZCOLOR *colors, int sizeMax)
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    if ((endpoint < 0) || (endpoint >= Endpoint_Count)) return 0;

    int count = 0;
    for (RZCOLOR color : _shown[endpoint])
        if (count < sizeMax)
            colors[count++] = color;

    return count;
}

FAKE_EXPORT int Fake_IsInitialized()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return _isInitialized ? 1 : 0;
}

// The number of effects created and not deleted
FAKE_EXPORT int Fake_GetEffectCount()
{
    std::lock_guard<std::recursive_mutex> lock(_lock);
    return static_cast<int>(_effects.size());
}
