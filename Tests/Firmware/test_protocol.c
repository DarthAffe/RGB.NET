// The tests of the protocol core the firmware shares. They run on the host under the sanitizers, see CMakeLists.txt.

#include <stdio.h>
#include <string.h>

#include "rgbnet_protocol.h"

#define RGBNET_VECTOR(name, ...) static const uint8_t name[] = {__VA_ARGS__};
#include "rgbnet_vectors.h"
#undef RGBNET_VECTOR

//#### TEST BOARD ####

#define MAX_LEDS 8

static uint8_t _leds[3 * 3];
static const rgbnet_channel CHANNELS[] = {{_leds, 3, 6}, {NULL, 0, 7}};
static const uint8_t ID[] = {0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08};

static uint8_t _written[1024];
static size_t _writtenLength;
static int _showCount;
static int _configureCount;
static uint16_t _configuredLedCounts[RGBNET_MAX_CHANNELS];
static uint8_t _configuredPins[RGBNET_MAX_CHANNELS];
static int _saveCount;
static size_t _writtenBeforeSave;

static void board_write(void *context, const uint8_t *data, uint16_t length)
{
    (void)context;

    // Only the latest answers are kept
    if ((_writtenLength + length) > sizeof(_written))
        _writtenLength = 0;

    memcpy(_written + _writtenLength, data, length);
    _writtenLength += length;
}

static uint8_t board_show(void *context)
{
    (void)context;
    _showCount++;
    return RGBNET_STATUS_OK;
}

static bool board_is_valid_pin(void *context, uint8_t pin)
{
    (void)context;
    return pin <= 29;
}

static uint8_t board_configure(void *context, const uint16_t *ledCounts, const uint8_t *pins)
{
    (void)context;
    _configureCount++;
    memcpy(_configuredLedCounts, ledCounts, 2 * sizeof(uint16_t));
    memcpy(_configuredPins, pins, 2);
    return RGBNET_STATUS_OK;
}

static void board_save(void *context)
{
    (void)context;
    _saveCount++;
    _writtenBeforeSave = _writtenLength;
}

static const rgbnet_board BOARD = {CHANNELS, 2, MAX_LEDS, 0x0201, ID, sizeof(ID), NULL, board_write, board_show, board_is_valid_pin, board_configure, board_save};
static const rgbnet_board FIXED_BOARD = {CHANNELS, 2, MAX_LEDS, 0x0201, NULL, 0, NULL, board_write, board_show, NULL, NULL, NULL};

//#### HELPERS ####

static int _failures;

#define CHECK(condition)                                                \
    do                                                                  \
    {                                                                   \
        if (!(condition))                                               \
        {                                                               \
            printf("%s:%d: %s\n", __FILE__, __LINE__, #condition);      \
            _failures++;                                                \
        }                                                               \
    } while (0)

#define FEED(parser, vector) feed(parser, vector, sizeof(vector))
#define WRITTEN(vector) written(vector, sizeof(vector))

static void start(rgbnet_parser *parser, const rgbnet_board *board)
{
    memset(_leds, 0, sizeof(_leds));
    _writtenLength = 0;
    _showCount = 0;
    _configureCount = 0;
    _saveCount = 0;
    _writtenBeforeSave = 0;

    CHECK(rgbnet_init(parser, board));
}

static void feed(rgbnet_parser *parser, const uint8_t *data, size_t length)
{
    for (size_t i = 0; i < length; i++)
        rgbnet_feed(parser, data[i]);
}

// Checks the answers written since the last check
static bool written(const uint8_t *expected, size_t length)
{
    bool equals = (_writtenLength == length) && (memcmp(_written, expected, length) == 0);
    _writtenLength = 0;
    return equals;
}

static size_t frame(uint8_t *destination, uint8_t type, const uint8_t *payload, uint16_t length)
{
    destination[0] = RGBNET_SYNC;
    destination[1] = (uint8_t)length;
    destination[2] = (uint8_t)(length >> 8);
    destination[3] = type;
    if (length > 0)
        memcpy(destination + RGBNET_HEADER_SIZE, payload, length);

    uint8_t crc = 0;
    for (size_t i = 1; i < (size_t)(RGBNET_HEADER_SIZE + length); i++)
        crc = rgbnet_crc8(crc, destination[i]);
    destination[RGBNET_HEADER_SIZE + length] = crc;

    return (size_t)(RGBNET_HEADER_SIZE + length + RGBNET_CRC_SIZE);
}

static uint8_t answered_status(void)
{
    uint8_t status = _writtenLength > RGBNET_HEADER_SIZE ? _written[RGBNET_HEADER_SIZE] : 0xFF;
    _writtenLength = 0;
    return status;
}

//#### TESTS ####

static void the_crc_is_crc8_smbus(void)
{
    uint8_t crc = 0;
    for (const char *c = "123456789"; *c != '\0'; c++)
        crc = rgbnet_crc8(crc, (uint8_t)*c);

    CHECK(crc == 0xF4);
}

static void requests_are_answered(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    FEED(&parser, VERSION_REQUEST);
    CHECK(WRITTEN(VERSION_RESPONSE));

    FEED(&parser, IDENTIFY_REQUEST);
    CHECK(WRITTEN(IDENTIFY_RESPONSE));

    FEED(&parser, SHOW_REQUEST);
    CHECK(WRITTEN(SHOW_RESPONSE));
    CHECK(_showCount == 1);
}

static void set_writes_the_colors(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    FEED(&parser, SET_REQUEST);

    CHECK(WRITTEN(SET_RESPONSE));
    const uint8_t expected[] = {0, 0, 0, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00};
    CHECK(memcmp(_leds, expected, sizeof(expected)) == 0);
}

static void configure_passes_the_configuration(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    FEED(&parser, CONFIGURE_REQUEST);

    CHECK(WRITTEN(CONFIGURE_RESPONSE));
    CHECK(_configureCount == 1);
    CHECK((_configuredLedCounts[0] == 5) && (_configuredLedCounts[1] == 2));
    CHECK((_configuredPins[0] == 6) && (_configuredPins[1] == 9));
}

static void save_answers_before_it_saves(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    FEED(&parser, SAVE_REQUEST);

    CHECK(_saveCount == 1);
    CHECK(_writtenBeforeSave == sizeof(SAVE_RESPONSE));
    CHECK(WRITTEN(SAVE_RESPONSE));
}

static void a_board_without_configuration_says_so(void)
{
    rgbnet_parser parser;
    start(&parser, &FIXED_BOARD);

    FEED(&parser, CONFIGURE_REQUEST);
    CHECK(WRITTEN(CONFIGURE_RESPONSE_UNSUPPORTED));

    FEED(&parser, SAVE_REQUEST);
    CHECK(WRITTEN(SAVE_RESPONSE_UNSUPPORTED));
}

static void broken_requests_are_answered_with_their_status(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    FEED(&parser, SET_REQUEST_BAD_CRC);
    CHECK(WRITTEN(SET_RESPONSE_BAD_CRC));

    FEED(&parser, SET_REQUEST_OUT_OF_RANGE);
    CHECK(WRITTEN(SET_RESPONSE_OUT_OF_RANGE));

    FEED(&parser, SET_REQUEST_BAD_CHANNEL);
    CHECK(WRITTEN(SET_RESPONSE_BAD_CHANNEL));

    FEED(&parser, CONFIGURE_REQUEST_BAD_PIN);
    CHECK(WRITTEN(CONFIGURE_RESPONSE_BAD_PIN));
    CHECK(_configureCount == 0);

    // A SET out of range does not touch the colors, the one with the bad CRC wrote them already
    const uint8_t expected[] = {0, 0, 0, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00};
    CHECK(memcmp(_leds, expected, sizeof(expected)) == 0);
}

static void a_broken_header_is_answered_at_once(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    FEED(&parser, UNKNOWN_REQUEST);
    CHECK(WRITTEN(UNKNOWN_RESPONSE));

    FEED(&parser, SHOW_REQUEST_BAD_LENGTH);
    CHECK(WRITTEN(SHOW_RESPONSE_BAD_LENGTH));
    CHECK(_showCount == 0);

    // The rest of them is skipped
    FEED(&parser, VERSION_REQUEST);
    CHECK(WRITTEN(VERSION_RESPONSE));
}

static void the_ranges_of_set_are_checked(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);
    uint8_t request[64];

    // The offset does not wrap around
    const uint8_t wrapping[] = {0, 0xFF, 0xFF, 1, 0, 1, 2, 3};
    feed(&parser, request, frame(request, RGBNET_TYPE_SET, wrapping, sizeof(wrapping)));
    CHECK(answered_status() == RGBNET_STATUS_OUT_OF_RANGE);

    // The count has to match the length
    const uint8_t mismatched[] = {0, 0, 0, 2, 0, 1, 2, 3};
    feed(&parser, request, frame(request, RGBNET_TYPE_SET, mismatched, sizeof(mismatched)));
    CHECK(answered_status() == RGBNET_STATUS_BAD_LENGTH);

    // More LEDs than any channel can have are refused with the header
    uint8_t tooMany[RGBNET_SET_HEADER_SIZE + (3 * (MAX_LEDS + 1))] = {0, 0, 0, MAX_LEDS + 1, 0};
    feed(&parser, request, frame(request, RGBNET_TYPE_SET, tooMany, sizeof(tooMany)));
    CHECK(answered_status() == RGBNET_STATUS_BAD_LENGTH);

    // Nothing to write on a channel without LEDs
    const uint8_t empty[] = {1, 0, 0, 0, 0};
    feed(&parser, request, frame(request, RGBNET_TYPE_SET, empty, sizeof(empty)));
    CHECK(answered_status() == RGBNET_STATUS_OK);

    const uint8_t untouched[sizeof(_leds)] = {0};
    CHECK(memcmp(_leds, untouched, sizeof(_leds)) == 0);
}

static void the_configuration_is_checked(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);
    uint8_t request[64];

    const uint8_t tooManyLeds[] = {2, MAX_LEDS + 1, 0, 6, 0, 0, 7};
    feed(&parser, request, frame(request, RGBNET_TYPE_CONFIGURE, tooManyLeds, sizeof(tooManyLeds)));
    CHECK(answered_status() == RGBNET_STATUS_OUT_OF_RANGE);

    const uint8_t invalidPin[] = {2, 1, 0, 30, 0, 0, 7};
    feed(&parser, request, frame(request, RGBNET_TYPE_CONFIGURE, invalidPin, sizeof(invalidPin)));
    CHECK(answered_status() == RGBNET_STATUS_BAD_PIN);

    const uint8_t otherChannelCount[] = {3, 1, 0, 6, 0, 0, 7};
    feed(&parser, request, frame(request, RGBNET_TYPE_CONFIGURE, otherChannelCount, sizeof(otherChannelCount)));
    CHECK(answered_status() == RGBNET_STATUS_BAD_CHANNEL);

    const uint8_t oneChannel[] = {1, 1, 0, 6};
    feed(&parser, request, frame(request, RGBNET_TYPE_CONFIGURE, oneChannel, sizeof(oneChannel)));
    CHECK(answered_status() == RGBNET_STATUS_BAD_LENGTH);

    CHECK(_configureCount == 0);
}

static void bytes_between_frames_are_skipped(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    const uint8_t noise[] = {0x00, '>', 0x0F, 0x12, 0xFF};
    FEED(&parser, noise);
    FEED(&parser, VERSION_REQUEST);
    FEED(&parser, noise);
    FEED(&parser, SHOW_REQUEST);

    uint8_t expected[sizeof(VERSION_RESPONSE) + sizeof(SHOW_RESPONSE)];
    memcpy(expected, VERSION_RESPONSE, sizeof(VERSION_RESPONSE));
    memcpy(expected + sizeof(VERSION_RESPONSE), SHOW_RESPONSE, sizeof(SHOW_RESPONSE));
    CHECK(WRITTEN(expected));
}

static void hid_reports_carry_the_stream(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    uint8_t report[64] = {0};
    memcpy(report, VERSION_REQUEST_REPORT, sizeof(VERSION_REQUEST_REPORT));
    rgbnet_feed_report(&parser, report, sizeof(report));
    CHECK(WRITTEN(VERSION_RESPONSE));

    // A count longer than the report is cut to it
    uint8_t shortReport[1 + sizeof(SHOW_REQUEST)];
    shortReport[0] = 0xFF;
    memcpy(shortReport + 1, SHOW_REQUEST, sizeof(SHOW_REQUEST));
    rgbnet_feed_report(&parser, shortReport, sizeof(shortReport));
    CHECK(WRITTEN(SHOW_RESPONSE));

    rgbnet_feed_report(&parser, report, 0);
    CHECK(_writtenLength == 0);

    CHECK(rgbnet_to_report(VERSION_RESPONSE, sizeof(VERSION_RESPONSE), report, sizeof(report)) == sizeof(report));
    CHECK(report[0] == sizeof(VERSION_RESPONSE));
    CHECK(memcmp(report + 1, VERSION_RESPONSE, sizeof(VERSION_RESPONSE)) == 0);
    CHECK((report[1 + sizeof(VERSION_RESPONSE)] == 0) && (report[sizeof(report) - 1] == 0));

    uint8_t tooLong[RGBNET_HID_CHUNK_SIZE + 1] = {0};
    CHECK(rgbnet_to_report(tooLong, sizeof(tooLong), report, sizeof(report)) == 0);
    CHECK(rgbnet_to_report(VERSION_RESPONSE, sizeof(VERSION_RESPONSE), report, sizeof(VERSION_RESPONSE)) == 0);
}

static void invalid_boards_are_refused(void)
{
    rgbnet_parser parser;
    rgbnet_board board;

    CHECK(!rgbnet_init(&parser, NULL));

    board = BOARD;
    board.write = NULL;
    CHECK(!rgbnet_init(&parser, &board));

    board = BOARD;
    board.channel_count = RGBNET_MAX_CHANNELS + 1;
    CHECK(!rgbnet_init(&parser, &board));

    board = BOARD;
    board.max_leds = 2;
    CHECK(!rgbnet_init(&parser, &board));

    board = BOARD;
    board.id_length = RGBNET_MAX_ID_LENGTH + 1;
    CHECK(!rgbnet_init(&parser, &board));

    board = BOARD;
    board.is_valid_pin = NULL;
    CHECK(!rgbnet_init(&parser, &board));

    // A parser that was not initialized does not answer
    _writtenLength = 0;
    FEED(&parser, VERSION_REQUEST);
    CHECK(_writtenLength == 0);
}

// Random bytes do not make the parser write out of bounds (the sanitizers would stop the test), and it answers again after a frame's length of silence
static void random_bytes_are_survived(void)
{
    rgbnet_parser parser;
    start(&parser, &BOARD);

    uint32_t state = 0x2812;
    for (int i = 0; i < 100000; i++)
    {
        state = (state * 1664525u) + 1013904223u;
        uint8_t data = (uint8_t)(state >> 24);

        // SYNC often enough to start frames
        rgbnet_feed(&parser, (data & 0x07) == 0 ? RGBNET_SYNC : data);
    }

    uint8_t silence[RGBNET_HEADER_SIZE + RGBNET_SET_HEADER_SIZE + (3 * MAX_LEDS) + RGBNET_CRC_SIZE] = {0};
    FEED(&parser, silence);
    _writtenLength = 0;

    FEED(&parser, VERSION_REQUEST);
    CHECK(WRITTEN(VERSION_RESPONSE));
}

int main(void)
{
    the_crc_is_crc8_smbus();
    requests_are_answered();
    set_writes_the_colors();
    configure_passes_the_configuration();
    save_answers_before_it_saves();
    a_board_without_configuration_says_so();
    broken_requests_are_answered_with_their_status();
    a_broken_header_is_answered_at_once();
    the_ranges_of_set_are_checked();
    the_configuration_is_checked();
    bytes_between_frames_are_skipped();
    hid_reports_carry_the_stream();
    invalid_boards_are_refused();
    random_bytes_are_survived();

    if (_failures > 0)
    {
        printf("%d checks failed\n", _failures);
        return 1;
    }

    printf("All checks passed\n");
    return 0;
}
