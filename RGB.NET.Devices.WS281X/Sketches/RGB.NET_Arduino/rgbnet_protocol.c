#include "rgbnet_protocol.h"

#include <string.h>

//#### CRC ####

// the CRC of every nibble, so a byte takes two lookups and the table fits the RAM of small boards
static const uint8_t CRC_TABLE[16] = {0x00, 0x07, 0x0E, 0x09, 0x1C, 0x1B, 0x12, 0x15, 0x38, 0x3F, 0x36, 0x31, 0x24, 0x23, 0x2A, 0x2D};

uint8_t rgbnet_crc8(uint8_t crc, uint8_t data)
{
    crc ^= data;
    crc = (uint8_t)((crc << 4) ^ CRC_TABLE[crc >> 4]);
    return (uint8_t)((crc << 4) ^ CRC_TABLE[crc >> 4]);
}

//#### PARSER ####

enum
{
    STATE_SYNC,
    STATE_LENGTH_LOW,
    STATE_LENGTH_HIGH,
    STATE_TYPE,
    STATE_PAYLOAD,
    STATE_CRC
};

#define CONFIGURE_SIZE(channels) (1 + (3 * (uint16_t)(channels)))

// int is 16 bits on AVR, the shift has to be unsigned
static uint16_t read_u16(const uint8_t *data)
{
    return (uint16_t)(data[0] | ((uint16_t)data[1] << 8));
}

static void respond(const rgbnet_parser *parser, uint8_t status, const uint8_t *data, uint8_t length)
{
    uint8_t frame[RGBNET_MAX_RESPONSE_SIZE];
    uint16_t payload_length = (uint16_t)(1 + length);

    frame[0] = RGBNET_SYNC;
    frame[1] = (uint8_t)payload_length;
    frame[2] = (uint8_t)(payload_length >> 8);
    frame[3] = parser->type;
    frame[4] = status;
    if (length > 0)
        memcpy(frame + RGBNET_HEADER_SIZE + 1, data, length);

    uint8_t crc = 0;
    for (uint16_t i = 1; i < (RGBNET_HEADER_SIZE + payload_length); i++)
        crc = rgbnet_crc8(crc, frame[i]);
    frame[RGBNET_HEADER_SIZE + payload_length] = crc;

    parser->board->write(parser->board->context, frame, (uint16_t)(RGBNET_HEADER_SIZE + payload_length + RGBNET_CRC_SIZE));
}

// the length is checked as soon as the type is known, so a broken header never makes the parser wait for a payload that doesn't come
static uint8_t check_length(const rgbnet_parser *parser)
{
    const rgbnet_board *board = parser->board;
    uint16_t length = parser->length;

    switch (parser->type)
    {
    case RGBNET_TYPE_VERSION:
    case RGBNET_TYPE_IDENTIFY:
    case RGBNET_TYPE_SHOW:
    case RGBNET_TYPE_SAVE:
        return length == 0 ? RGBNET_STATUS_OK : RGBNET_STATUS_BAD_LENGTH;

    case RGBNET_TYPE_SET:
        if ((length < RGBNET_SET_HEADER_SIZE) || (((length - RGBNET_SET_HEADER_SIZE) % 3) != 0) || (((length - RGBNET_SET_HEADER_SIZE) / 3) > board->max_leds))
            return RGBNET_STATUS_BAD_LENGTH;
        return RGBNET_STATUS_OK;

    case RGBNET_TYPE_CONFIGURE:
        return length == CONFIGURE_SIZE(board->channel_count) ? RGBNET_STATUS_OK : RGBNET_STATUS_BAD_LENGTH;

    default:
        return RGBNET_STATUS_UNKNOWN_TYPE;
    }
}

// the colors go straight into the channel, small boards don't have the RAM to keep them until the CRC is checked
static void start_set(rgbnet_parser *parser)
{
    const rgbnet_board *board = parser->board;
    uint8_t channel = parser->buffer[0];
    uint16_t offset = read_u16(parser->buffer + 1);
    uint16_t count = read_u16(parser->buffer + 3);

    if (((uint32_t)count * 3) != (uint32_t)(parser->length - RGBNET_SET_HEADER_SIZE))
        parser->status = RGBNET_STATUS_BAD_LENGTH;
    else if (channel >= board->channel_count)
        parser->status = RGBNET_STATUS_BAD_CHANNEL;
    else if (((uint32_t)offset + count) > board->channels[channel].led_count)
        parser->status = RGBNET_STATUS_OUT_OF_RANGE;
    // a channel without LEDs has no buffer to point into
    else if (count > 0)
        parser->target = board->channels[channel].leds + ((uint32_t)offset * 3);
}

static void identify(const rgbnet_parser *parser)
{
    const rgbnet_board *board = parser->board;
    uint8_t data[RGBNET_MAX_RESPONSE_SIZE];
    uint8_t length = 0;

    memcpy(data, RGBNET_MAGIC, RGBNET_MAGIC_LENGTH);
    length += RGBNET_MAGIC_LENGTH;
    data[length++] = RGBNET_PROTOCOL_VERSION;
    data[length++] = (uint8_t)board->firmware_version;
    data[length++] = (uint8_t)(board->firmware_version >> 8);
    data[length++] = board->id_length;
    if (board->id_length > 0)
    {
        memcpy(data + length, board->id, board->id_length);
        length += board->id_length;
    }
    data[length++] = (uint8_t)board->max_leds;
    data[length++] = (uint8_t)(board->max_leds >> 8);
    data[length++] = board->channel_count;
    for (uint8_t i = 0; i < board->channel_count; i++)
    {
        data[length++] = (uint8_t)board->channels[i].led_count;
        data[length++] = (uint8_t)(board->channels[i].led_count >> 8);
        data[length++] = board->channels[i].pin;
    }

    respond(parser, RGBNET_STATUS_OK, data, length);
}

static uint8_t configure(const rgbnet_parser *parser)
{
    const rgbnet_board *board = parser->board;
    if (board->configure == NULL) return RGBNET_STATUS_UNSUPPORTED;
    if (parser->buffer[0] != board->channel_count) return RGBNET_STATUS_BAD_CHANNEL;

    uint16_t led_counts[RGBNET_MAX_CHANNELS];
    uint8_t pins[RGBNET_MAX_CHANNELS];
    for (uint8_t i = 0; i < board->channel_count; i++)
    {
        const uint8_t *channel = parser->buffer + 1 + (3 * i);
        led_counts[i] = read_u16(channel);
        pins[i] = channel[2];

        if (led_counts[i] > board->max_leds) return RGBNET_STATUS_OUT_OF_RANGE;
        if (!board->is_valid_pin(board->context, pins[i])) return RGBNET_STATUS_BAD_PIN;

        // two channels on one pin would drive it twice
        for (uint8_t j = 0; j < i; j++)
            if (pins[j] == pins[i]) return RGBNET_STATUS_BAD_PIN;
    }

    return board->configure(board->context, led_counts, pins);
}

static void execute(const rgbnet_parser *parser)
{
    const rgbnet_board *board = parser->board;

    switch (parser->type)
    {
    case RGBNET_TYPE_VERSION:
    {
        uint8_t version = RGBNET_PROTOCOL_VERSION;
        respond(parser, RGBNET_STATUS_OK, &version, 1);
        break;
    }

    case RGBNET_TYPE_IDENTIFY:
        identify(parser);
        break;

    case RGBNET_TYPE_SET:
        respond(parser, RGBNET_STATUS_OK, NULL, 0);
        break;

    case RGBNET_TYPE_SHOW:
        respond(parser, board->show(board->context), NULL, 0);
        break;

    case RGBNET_TYPE_CONFIGURE:
        respond(parser, configure(parser), NULL, 0);
        break;

    case RGBNET_TYPE_SAVE:
        if (board->save == NULL)
            respond(parser, RGBNET_STATUS_UNSUPPORTED, NULL, 0);
        else
        {
            respond(parser, RGBNET_STATUS_OK, NULL, 0);
            board->save(board->context);
        }
        break;
    }
}

static bool is_valid_board(const rgbnet_board *board)
{
    if ((board == NULL) || (board->write == NULL) || (board->show == NULL)) return false;
    if (board->channel_count > RGBNET_MAX_CHANNELS) return false;
    if ((board->channel_count > 0) && (board->channels == NULL)) return false;
    if ((board->id_length > RGBNET_MAX_ID_LENGTH) || ((board->id_length > 0) && (board->id == NULL))) return false;
    if ((board->configure != NULL) && (board->is_valid_pin == NULL)) return false;

    for (uint8_t i = 0; i < board->channel_count; i++)
    {
        const rgbnet_channel *channel = &board->channels[i];
        if ((channel->led_count > board->max_leds) || ((channel->led_count > 0) && (channel->leds == NULL))) return false;
    }

    return true;
}

bool rgbnet_init(rgbnet_parser *parser, const rgbnet_board *board)
{
    memset(parser, 0, sizeof(*parser));
    parser->state = STATE_SYNC;

    if (!is_valid_board(board)) return false;

    parser->board = board;
    return true;
}

void rgbnet_feed(rgbnet_parser *parser, uint8_t data)
{
    if (parser->board == NULL) return;

    switch (parser->state)
    {
    case STATE_SYNC:
        if (data == RGBNET_SYNC)
        {
            parser->crc = 0;
            parser->state = STATE_LENGTH_LOW;
        }
        break;

    case STATE_LENGTH_LOW:
        parser->crc = rgbnet_crc8(parser->crc, data);
        parser->length = data;
        parser->state = STATE_LENGTH_HIGH;
        break;

    case STATE_LENGTH_HIGH:
        parser->crc = rgbnet_crc8(parser->crc, data);
        parser->length |= (uint16_t)((uint16_t)data << 8);
        parser->state = STATE_TYPE;
        break;

    case STATE_TYPE:
        parser->crc = rgbnet_crc8(parser->crc, data);
        parser->type = data;
        parser->status = check_length(parser);
        if (parser->status != RGBNET_STATUS_OK)
        {
            respond(parser, parser->status, NULL, 0);
            parser->state = STATE_SYNC;
            break;
        }

        parser->position = 0;
        parser->target = NULL;
        parser->state = parser->length > 0 ? STATE_PAYLOAD : STATE_CRC;
        break;

    case STATE_PAYLOAD:
        parser->crc = rgbnet_crc8(parser->crc, data);
        if ((parser->type == RGBNET_TYPE_SET) && (parser->position >= RGBNET_SET_HEADER_SIZE))
        {
            if (parser->target != NULL)
                parser->target[parser->position - RGBNET_SET_HEADER_SIZE] = data;
        }
        else if (parser->position < sizeof(parser->buffer))
            parser->buffer[parser->position] = data;

        parser->position++;
        if ((parser->type == RGBNET_TYPE_SET) && (parser->position == RGBNET_SET_HEADER_SIZE))
            start_set(parser);

        if (parser->position == parser->length)
            parser->state = STATE_CRC;
        break;

    case STATE_CRC:
        parser->state = STATE_SYNC;
        if (data != parser->crc)
            respond(parser, RGBNET_STATUS_BAD_CRC, NULL, 0);
        else if (parser->status != RGBNET_STATUS_OK)
            respond(parser, parser->status, NULL, 0);
        else
            execute(parser);
        break;

    default:
        parser->state = STATE_SYNC;
        break;
    }
}

void rgbnet_feed_report(rgbnet_parser *parser, const uint8_t *report, uint16_t length)
{
    if (length == 0) return;

    uint16_t count = report[0];
    if (count > (length - 1))
        count = (uint16_t)(length - 1);

    for (uint16_t i = 0; i < count; i++)
        rgbnet_feed(parser, report[1 + i]);
}

uint16_t rgbnet_to_report(const uint8_t *data, uint16_t length, uint8_t *report, uint16_t report_size)
{
    if ((report_size == 0) || (length > RGBNET_HID_CHUNK_SIZE) || (length > (report_size - 1))) return 0;

    report[0] = (uint8_t)length;
    if (length > 0)
        memcpy(report + 1, data, length);
    memset(report + 1 + length, 0, (size_t)(report_size - 1 - length));

    return report_size;
}
