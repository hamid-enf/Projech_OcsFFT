#ifndef ADC_PACK_EXPERIMENTAL_H
#define ADC_PACK_EXPERIMENTAL_H

#include <stddef.h>
#include <stdint.h>

/* EXPERIMENTAL REFERENCE ONLY — NOT USED BY THE FIRMWARE WIRE PROTOCOL.
 * Samples are normalized signed 16-bit values on the existing ADC grid.
 * For bits < 16, low (16 - bits) bits must be zero: no rounding/truncation.
 * Samples are converted to unsigned N-bit ADC codes (offset-binary),
 * least-significant bit first, contiguous within a packet, as proposed in
 * the v0.11 report E.4. Unused high bits of the final byte are zero.
 * Every packet must carry its EXACT sample count separately; the codec never
 * carries bit state across packets. Input/output buffers must not overlap.
 *
 * Both functions return 0 on success, -1 on failure. The output parameter
 * and output bytes are unchanged on error. Empty input is valid; null buffers
 * are permitted only when their corresponding length is zero.
 */
int adc_pack_size(unsigned bits, size_t count, size_t *bytes);
int adc_pack_encode(unsigned bits, const int16_t *samples, size_t count,
                    uint8_t *out, size_t capacity, size_t *written);

#endif
