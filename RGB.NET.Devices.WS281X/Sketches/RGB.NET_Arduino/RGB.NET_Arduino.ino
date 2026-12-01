#include <FastLED.h>
#include "rgbnet_protocol.h"

// This sketch lets an Arduino drive WS2812 stripes for RGB.NET.Devices.WS281X.
// It speaks protocol v2 (see rgbnet_protocol.h), RGB.NET tells you to flash it again if it finds an older version.
// Use ArduinoWS281XDeviceDefinition with the port of the Arduino and the baud rate set below.

//#### CONFIGURATION ####

// The LEDs and the pin of every channel. Set a channel to 0 LEDs to disable it, every LED takes 3 bytes of RAM.
#define LEDS_CHANNEL_1 32
#define LEDS_CHANNEL_2 0
#define LEDS_CHANNEL_3 0
#define LEDS_CHANNEL_4 0

#define PIN_CHANNEL_1 6
#define PIN_CHANNEL_2 7
#define PIN_CHANNEL_3 8
#define PIN_CHANNEL_4 9

// Boards with native USB (Leonardo, Pro Micro) ignore it.
// Boards with a USB-serial chip (Uno, Nano) need the same rate in RGB.NET, faster ones drop bytes there.
#define BAUD_RATE 500000

//#######################

#define CHANNELS 4
#define FIRMWARE_VERSION 0x0200

#define LARGER(a, b) ((a) > (b) ? (a) : (b))

// all channels in one buffer, a channel without LEDs takes no room
CRGB leds[(LEDS_CHANNEL_1 + LEDS_CHANNEL_2 + LEDS_CHANNEL_3 + LEDS_CHANNEL_4) > 0 ? (LEDS_CHANNEL_1 + LEDS_CHANNEL_2 + LEDS_CHANNEL_3 + LEDS_CHANNEL_4) : 1];

// CRGB is red, green and blue in this order, like the colors of the protocol
const rgbnet_channel channels[CHANNELS] = {
    {(uint8_t *)leds, LEDS_CHANNEL_1, PIN_CHANNEL_1},
    {(uint8_t *)(leds + LEDS_CHANNEL_1), LEDS_CHANNEL_2, PIN_CHANNEL_2},
    {(uint8_t *)(leds + LEDS_CHANNEL_1 + LEDS_CHANNEL_2), LEDS_CHANNEL_3, PIN_CHANNEL_3},
    {(uint8_t *)(leds + LEDS_CHANNEL_1 + LEDS_CHANNEL_2 + LEDS_CHANNEL_3), LEDS_CHANNEL_4, PIN_CHANNEL_4}};

rgbnet_parser parser;

//-----------------------

void write_answer(void *context, const uint8_t *data, uint16_t length)
{
  (void)context;
  Serial.write(data, length);
}

// the answer is sent after the show, RGB.NET doesn't send anything until it has it, so no byte arrives while the interrupts are off
uint8_t show_leds(void *context)
{
  (void)context;
  FastLED.show();
  return RGBNET_STATUS_OK;
}

const rgbnet_board board = {channels, CHANNELS, LARGER(LARGER(LEDS_CHANNEL_1, LEDS_CHANNEL_2), LARGER(LEDS_CHANNEL_3, LEDS_CHANNEL_4)), FIRMWARE_VERSION,
                            NULL, 0, NULL, write_answer, show_leds, NULL, NULL, NULL};

// the pin is a template argument of FastLED, so it's the only thing written once per channel
template <uint8_t PIN>
void add_channel(uint8_t channel)
{
  if (channels[channel].led_count > 0)
    FastLED.addLeds<NEOPIXEL, PIN>((CRGB *)channels[channel].leds, channels[channel].led_count);
}

void setup()
{
  add_channel<PIN_CHANNEL_1>(0);
  add_channel<PIN_CHANNEL_2>(1);
  add_channel<PIN_CHANNEL_3>(2);
  add_channel<PIN_CHANNEL_4>(3);

  rgbnet_init(&parser, &board);
  Serial.begin(BAUD_RATE);
}

// read in the loop, serialEvent() isn't called on boards with native USB
void loop()
{
  while (Serial.available() > 0)
    rgbnet_feed(&parser, (uint8_t)Serial.read());
}
