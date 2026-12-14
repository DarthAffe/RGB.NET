#ifndef RGBNET_PROTOCOL_H
#define RGBNET_PROTOCOL_H

/*
 * The protocol RGB.NET talks to its firmware with, version 2.
 * The firmware (this sketch and the PicoPi firmware) compiles these two files, RGB.NET.Devices.WS281X and RGB.NET.Devices.PicoPi have the same in Protocol/FirmwareProtocol.cs.
 * A test compares the constants of both, so change them together.
 *
 * Frame: SYNC, LENGTH (2), TYPE, PAYLOAD (LENGTH bytes), CRC
 * - 16-bit values are little endian, in frames and in payloads.
 * - CRC is a CRC-8 (polynomial 0x07, initial value 0) over LENGTH, TYPE and PAYLOAD.
 * - Bytes between frames are skipped, a frame starts with the next SYNC.
 *   A broken frame is answered with its status, then the next SYNC is searched.
 *
 * Every request is answered with a frame of the same type, its payload starts with the status (RGBNET_STATUS_*).
 * The requests, and what follows the status in their answers:
 * - VERSION:   -> protocol version
 * - IDENTIFY:  -> "RGB.NET", protocol version, firmware version (2), id length, id, max LEDs per channel (2), channel count, per channel: LED count (2), pin
 * - SET:       channel, offset (2), count (2), count RGB colors ->
 *              The colors are written while they arrive, a broken SET can leave some of them in the channel.
 * - SHOW:      ->
 *              The LEDs show the colors set. On serial nothing may be sent until it is answered, some boards cannot receive while they show.
 * - CONFIGURE: channel count, per channel: LED count (2), pin ->
 *              It is kept until SAVE, the board keeps running with the configuration it started with.
 * - SAVE:      ->
 *              Stores the configuration and restarts the board after the answer.
 * Channels are numbered from 0.
 *
 * VERSION is 0x0F like the version command of v1, and its request contains no other v1 command.
 * So v1 firmware answers it its own way: the sketch with its prompt '>', the PicoPi firmware with a report starting with its version 1.
 *
 * Serial and bulk carry the frames as they are.
 * HID reports carry the stream in parts: the number of bytes (up to 63), then the bytes.
 * The host fills its reports up to at least 15 bytes with zeros, so the first byte of a VERSION request is the v1 version command.
 */

#include <stdbool.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

//#### PROTOCOL ####

#define RGBNET_PROTOCOL_VERSION 2

#define RGBNET_SYNC 0xA5
#define RGBNET_HEADER_SIZE 4
#define RGBNET_CRC_SIZE 1

#define RGBNET_TYPE_IDENTIFY 0x01
#define RGBNET_TYPE_SET 0x02
#define RGBNET_TYPE_SHOW 0x03
#define RGBNET_TYPE_CONFIGURE 0x04
#define RGBNET_TYPE_SAVE 0x05
#define RGBNET_TYPE_VERSION 0x0F

#define RGBNET_STATUS_OK 0x00
#define RGBNET_STATUS_BAD_CRC 0x01
#define RGBNET_STATUS_BAD_LENGTH 0x02
#define RGBNET_STATUS_UNKNOWN_TYPE 0x03
#define RGBNET_STATUS_BAD_CHANNEL 0x04
#define RGBNET_STATUS_OUT_OF_RANGE 0x05
#define RGBNET_STATUS_BAD_PIN 0x06
#define RGBNET_STATUS_UNSUPPORTED 0x07
#define RGBNET_STATUS_FAILED 0x08

#define RGBNET_MAGIC "RGB.NET"
#define RGBNET_MAGIC_LENGTH 7

#define RGBNET_MAX_CHANNELS 8
#define RGBNET_MAX_ID_LENGTH 8

// Channel, offset and count
#define RGBNET_SET_HEADER_SIZE 5

#define RGBNET_HID_CHUNK_SIZE 63
#define RGBNET_HID_MIN_REQUEST_CHUNK 15

// The longest answer is IDENTIFY with all channels and the longest id
#define RGBNET_MAX_RESPONSE_SIZE (RGBNET_HEADER_SIZE + 1 + RGBNET_MAGIC_LENGTH + 1 + 2 + 1 + RGBNET_MAX_ID_LENGTH + 2 + 1 + (3 * RGBNET_MAX_CHANNELS) + RGBNET_CRC_SIZE)

// The longest payload kept before it is handled is CONFIGURE with all channels
#define RGBNET_MAX_BUFFERED_PAYLOAD (1 + (3 * RGBNET_MAX_CHANNELS))

//#### BOARD ####

/*
 * A channel of the board.
 */
typedef struct rgbnet_channel
{
    uint8_t *leds;      // The colors as RGB, room for led_count LEDs
    uint16_t led_count;
    uint8_t pin;
} rgbnet_channel;

/*
 * What the protocol needs to know about the board and how it talks to it. It has to outlive the parser.
 */
typedef struct rgbnet_board
{
    const rgbnet_channel *channels;
    uint8_t channel_count;    // Up to RGBNET_MAX_CHANNELS
    uint16_t max_leds;        // Per channel, a CONFIGURE cannot go above it
    uint16_t firmware_version;
    const uint8_t *id;        // A unique id of the board, if it has one
    uint8_t id_length;        // Up to RGBNET_MAX_ID_LENGTH, 0 if there is no id

    void *context;            // Passed to the functions

    // Sends an answer, a whole frame at once
    void (*write)(void *context, const uint8_t *data, uint16_t length);

    // Shows the colors of all channels, returns the status
    uint8_t (*show)(void *context);

    // NULL if the board cannot be configured, the configuration is only checked if it is
    bool (*is_valid_pin)(void *context, uint8_t pin);
    uint8_t (*configure)(void *context, const uint16_t *led_counts, const uint8_t *pins);

    // NULL if the board cannot be configured. Called after the answer was written, it does not need to return.
    void (*save)(void *context);
} rgbnet_board;

//#### PARSER ####

/*
 * Reads the requests from the stream and answers them. The fields are private.
 */
typedef struct rgbnet_parser
{
    const rgbnet_board *board;
    uint8_t *target;
    uint16_t length;
    uint16_t position;
    uint8_t state;
    uint8_t type;
    uint8_t crc;
    uint8_t status;
    uint8_t buffer[RGBNET_MAX_BUFFERED_PAYLOAD];
} rgbnet_parser;

/*
 * Initializes the parser for the specified board.
 * Returns false if the board is not valid, the parser then ignores everything it is fed.
 */
bool rgbnet_init(rgbnet_parser *parser, const rgbnet_board *board);

/*
 * Feeds a received byte to the parser.
 */
void rgbnet_feed(rgbnet_parser *parser, uint8_t data);

/*
 * Feeds the bytes a received HID report carries to the parser.
 */
void rgbnet_feed_report(rgbnet_parser *parser, const uint8_t *report, uint16_t length);

/*
 * Puts the specified data into a HID report and fills the rest with zeros.
 * Returns the size of the report, 0 if the data does not fit into one.
 */
uint16_t rgbnet_to_report(const uint8_t *data, uint16_t length, uint8_t *report, uint16_t report_size);

/*
 * Adds a byte to the specified CRC.
 */
uint8_t rgbnet_crc8(uint8_t crc, uint8_t data);

#ifdef __cplusplus
}
#endif

#endif
