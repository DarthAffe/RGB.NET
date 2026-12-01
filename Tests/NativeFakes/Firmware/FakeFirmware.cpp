// The firmware of the Arduino sketch as a library: its protocol core with a board like the one of the sketch.
// The tests run it behind a fake serial port, so the provider talks to the parser the Arduinos run.
// Every fake Arduino has its own instance, it's created when its port is opened, like the Arduino restarts then.

#include <algorithm>
#include <cstring>
#include <vector>

#include "../FakeExport.h"
#include "rgbnet_protocol.h"

namespace
{
    struct Firmware
    {
        std::vector<uint8_t> leds;
        rgbnet_channel channels[RGBNET_MAX_CHANNELS] = {};
        rgbnet_board board = {};
        rgbnet_parser parser = {};
        std::vector<uint8_t> output;
        std::vector<std::vector<uint8_t>> shows;
    };

    void WriteAnswer(void *context, const uint8_t *data, uint16_t length)
    {
        Firmware *firmware = static_cast<Firmware *>(context);
        firmware->output.insert(firmware->output.end(), data, data + length);
    }

    uint8_t Show(void *context)
    {
        Firmware *firmware = static_cast<Firmware *>(context);
        firmware->shows.push_back(firmware->leds);
        return RGBNET_STATUS_OK;
    }
}

// all channels in one buffer like the sketch, returns nullptr if the board isn't valid
FAKE_EXPORT void *Fake_Create(int channelCount, const uint16_t *ledCounts, const uint8_t *pins, uint16_t firmwareVersion)
{
    if ((channelCount < 0) || (channelCount > RGBNET_MAX_CHANNELS)) return nullptr;

    Firmware *firmware = new Firmware();

    size_t total = 0;
    uint16_t maxLeds = 0;
    for (int i = 0; i < channelCount; i++)
    {
        total += ledCounts[i];
        maxLeds = std::max(maxLeds, ledCounts[i]);
    }

    firmware->leds.resize(std::max<size_t>(total * 3, 1));

    size_t offset = 0;
    for (int i = 0; i < channelCount; i++)
    {
        firmware->channels[i] = {firmware->leds.data() + (offset * 3), ledCounts[i], pins[i]};
        offset += ledCounts[i];
    }

    firmware->board = {firmware->channels, static_cast<uint8_t>(channelCount), maxLeds, firmwareVersion, nullptr, 0, firmware, WriteAnswer, Show, nullptr, nullptr, nullptr};
    if (!rgbnet_init(&firmware->parser, &firmware->board))
    {
        delete firmware;
        return nullptr;
    }

    return firmware;
}

FAKE_EXPORT void Fake_Destroy(void *firmware)
{
    delete static_cast<Firmware *>(firmware);
}

FAKE_EXPORT void Fake_Feed(void *firmware, const uint8_t *data, int length)
{
    Firmware *instance = static_cast<Firmware *>(firmware);
    for (int i = 0; i < length; i++)
        rgbnet_feed(&instance->parser, data[i]);
}

// takes the answers written so far
FAKE_EXPORT int Fake_Read(void *firmware, uint8_t *buffer, int length)
{
    Firmware *instance = static_cast<Firmware *>(firmware);
    int count = static_cast<int>(std::min<size_t>(static_cast<size_t>(length), instance->output.size()));
    if (count > 0)
    {
        std::memcpy(buffer, instance->output.data(), static_cast<size_t>(count));
        instance->output.erase(instance->output.begin(), instance->output.begin() + count);
    }

    return count;
}

FAKE_EXPORT int Fake_GetShowCount(void *firmware)
{
    return static_cast<int>(static_cast<Firmware *>(firmware)->shows.size());
}

// the colors of all channels at the specified show, returns their length
FAKE_EXPORT int Fake_GetShow(void *firmware, int show, uint8_t *buffer, int length)
{
    const std::vector<uint8_t> &colors = static_cast<Firmware *>(firmware)->shows[static_cast<size_t>(show)];
    int count = static_cast<int>(std::min<size_t>(static_cast<size_t>(length), colors.size()));
    std::memcpy(buffer, colors.data(), static_cast<size_t>(count));
    return static_cast<int>(colors.size());
}
