/* Experimental portable SPI word decoder, sample-indexed reference only.
 * Not compiled, advertised, negotiated, or used by the shipping firmware.
 * No ABI below is a wire layout; serialize fields explicitly in a future design.
 */
#ifndef ENF_SPI_REFERENCE_H
#define ENF_SPI_REFERENCE_H
#include <stddef.h>
#include <stdint.h>

#define SPI_REFERENCE_SCHEMA 1u
#define SPI_PIN_UNUSED 255u
#define SPI_FRAME_UNKNOWN UINT64_MAX
#define SPI_WORD_DATA_UNCERTAIN 1u
#define SPI_WORD_ALIGNMENT_UNCERTAIN 2u
#define SPI_WORD_NONBYTE 4u

typedef enum {
    SPI_REF_OK = 0,
    SPI_REF_INVALID = 1,
    SPI_REF_GAP_REQUIRED = 2,
    SPI_REF_BACKPRESSURE = 3,
    SPI_REF_INDEX_OVERFLOW = 4
} spi_ref_status;

typedef struct {
    uint8_t clock, mosi, miso, cs; /* lane numbers 0..15, or SPI_PIN_UNUSED */
    uint8_t cpol, cpha, cs_active, lsb_first, word_bits;
} spi_ref_config;

typedef struct {
    uint64_t first_sample, last_sample, cs_assert_sample;
    uint32_t value;
    uint8_t lane, word_bits, flags;
} spi_ref_word;

typedef struct {
    uint64_t first;
    uint32_t value;
    uint8_t count, data_uncertain, alignment_uncertain;
} spi_ref_lane;

typedef struct {
    spi_ref_config config;
    uint64_t next_index, cs_assert_sample;
    uint16_t previous;
    uint8_t configured, initialized, alignment_uncertain, wait_for_idle, blocked_without_cs;
    spi_ref_lane lanes[2];
} spi_ref_stream;

/* Invalid config leaves *stream unchanged. */
spi_ref_status spi_ref_init(spi_ref_stream *stream, const spi_ref_config *config);

/*
 * Input is borrowed and never modified; raw input, output, state, and the two
 * count locations must not overlap. Invalid pointers or lengths are always a
 * caller error and cannot be validated completely. For invalid arguments,
 * count outputs are unspecified. start_index names the first supplied
 * sample; indices are coordinates, not proof of elapsed time or continuity.
 * A declared gap consumes its first sample as a new observation, never an
 * edge. Without CS, post-gap alignment is unknowable and decoding stops.
 * For active CS after a gap, wait for observed idle and a new assertion.
 * A noncontiguous index without explicit_gap is refused without consuming.
 *
 * At output pressure, no part of the current sample is consumed: returned
 * 'consumed' marks the precise input suffix to retry. If two lanes finish on
 * that sample, capacity for both records is required. One must drain outputs
 * and retry; repeated zero-capacity calls cannot make progress. No raw data
 * are discarded by this reference; its caller must retain the unconsumed tail.
 */
spi_ref_status spi_ref_feed(spi_ref_stream *stream, const uint16_t *samples, size_t count,
                            uint64_t start_index, int explicit_gap,
                            spi_ref_word *out, size_t capacity,
                            size_t *consumed, size_t *written);
#endif
