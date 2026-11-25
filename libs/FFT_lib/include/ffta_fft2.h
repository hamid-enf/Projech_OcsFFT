/* =====================================================================
 * ffta_fft2.h - two-dimensional transforms.
 *
 * Everything else in this library treats data as a line of samples.
 * A great deal of real FFT work is on a GRID:
 *
 *   - MRI reconstruction: the scanner measures k-space, and the
 *     image IS the inverse 2-D transform of it. This is not an
 *     analysis step bolted on afterwards; it is how the picture
 *     comes to exist.
 *   - Synthetic aperture radar and ultrasound image formation.
 *   - Image filtering: blur, sharpen, and especially periodic-noise
 *     removal - scanner banding, sensor pattern noise, halftone
 *     screens - which is near-impossible spatially and trivial as a
 *     notch in the 2-D spectrum.
 *   - Fast 2-D convolution and correlation: template matching,
 *     registration, particle image velocimetry.
 *   - Texture and surface metrology: machined-surface lay, fabric
 *     weave, grating pitch, wafer inspection.
 *   - Optics and diffraction, where the far field literally is the
 *     Fourier transform of the aperture.
 *
 * The implementation is the row-column decomposition: transform
 * every row, then every column. It is exact - a separable transform
 * factors this way with no approximation - and it reuses the same
 * 1-D complex FFT the rest of the library is built on, so a CMSIS
 * fast path underneath benefits the 2-D case for free.
 *
 * No heap. The caller owns the image buffer and the one-row scratch.
 *
 * ---------------------------------------------------------------------
 * MEMORY. 2-D is where embedded targets run out of room, quietly and
 * fast. A complex float image is 8 bytes per pixel:
 *
 *     256 x 256   =   512 KiB      already past most Cortex-M4 parts
 *     512 x 512   =  2048 KiB
 *    1024 x 1024  =  8192 KiB
 *
 * FFTA_Fft2Bytes() returns the bill. Call it and check before
 * assuming a 2-D pipeline fits, the way the CWT module's example
 * does.
 * ---------------------------------------------------------------------
 *
 * WHAT THIS IS NOT: no real-input optimisation (a real 2-D FFT can
 * save about half, at a large cost in interface complexity), and no
 * non-power-of-two sizes.
 * ===================================================================== */
#ifndef FFTA_FFT2_H
#define FFTA_FFT2_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* Bytes needed for a width x height complex image. Returns 0 if the
 * product would overflow. */
size_t FFTA_Fft2Bytes(uint32_t width, uint32_t height);

/* Forward 2-D transform, in place.
 *
 * `image` is row-major, `height` rows of `width` complex samples.
 * Both dimensions must be powers of two and at least 2; they need
 * NOT be equal.
 *
 * `scratch` is caller-owned and must hold max(width, height) complex
 * entries - it carries a column out into contiguous memory and back,
 * because transforming a column in place would stride through the
 * image and defeat every cache between here and the data. */
FFTA_Status FFTA_Fft2ForwardF32(FFTA_Complex32* image,
                                uint32_t width, uint32_t height,
                                FFTA_Complex32* scratch);

/* Inverse 2-D transform, in place. Applies the 1/(width*height)
 * normalisation exactly once, so forward followed by inverse
 * returns the original image. */
FFTA_Status FFTA_Fft2InverseF32(FFTA_Complex32* image,
                                uint32_t width, uint32_t height,
                                FFTA_Complex32* scratch);

/* Load a real image into a complex buffer (imaginary parts zeroed).
 * `real` holds width*height floats. */
FFTA_Status FFTA_Fft2LoadRealF32(const float* real, FFTA_Complex32* image,
                                 uint32_t width, uint32_t height);

/* Magnitude of every bin into a real array of width*height floats. */
FFTA_Status FFTA_Fft2MagnitudeF32(const FFTA_Complex32* image,
                                  uint32_t width, uint32_t height,
                                  float* magnitude);

/* Move DC from the corner to the centre, in place, by swapping
 * diagonal quadrants.
 *
 * An unshifted 2-D spectrum has DC at [0][0] and the four lowest
 * frequency quadrants in the four CORNERS, which is why a raw
 * magnitude image looks like bright blobs in the corners and is
 * almost unreadable. Shifting is a display and analysis convention,
 * not part of the transform - and it is its own inverse for even
 * dimensions, so calling it twice restores the original. */
FFTA_Status FFTA_Fft2ShiftF32(FFTA_Complex32* image,
                              uint32_t width, uint32_t height);

/* The same quadrant swap on a real array, for a magnitude image. */
FFTA_Status FFTA_Fft2ShiftRealF32(float* data,
                                  uint32_t width, uint32_t height);

/* Spatial frequency of a bin, in cycles per unit length, given the
 * sample pitch. Bins above half the dimension are NEGATIVE
 * frequencies - the same wrap as a 1-D spectrum, and the same place
 * people go wrong. */
float FFTA_Fft2FrequencyU(uint32_t bin, uint32_t size, float samplePitch);

/* ---- convolution --------------------------------------------------- */

/* Multiply two spectra element-wise - the frequency-domain half of
 * fast 2-D convolution. `a` is overwritten with a * b.
 *
 * The usual pipeline: zero-pad both image and kernel to a common
 * power-of-two size at least (imageDim + kernelDim - 1), transform
 * both, call this, inverse-transform.
 *
 * Skipping the padding gives CIRCULAR convolution, where the kernel
 * wraps around the edges and smears the right side of the image
 * onto the left. The 1-D correlation routine in ffta_xspectrum
 * refuses to let that happen; here it cannot be enforced, because
 * the function cannot see the original sizes - so it is the
 * caller's job, and this is the warning. */
FFTA_Status FFTA_Fft2MultiplyF32(FFTA_Complex32* a,
                                 const FFTA_Complex32* b,
                                 uint32_t width, uint32_t height);

/* ---- radial analysis ----------------------------------------------- */

/* Radially averaged power spectrum: the mean power at each distance
 * from DC, which collapses a 2-D spectrum into a 1-D profile.
 *
 * This is the standard texture and surface-metrology measurement -
 * it answers "what feature SIZES are present?" without caring about
 * direction, and a peak in the profile is a periodic structure at
 * that spatial frequency.
 *
 * `profile` receives `bands` values, band 0 being DC. The input must
 * be UNSHIFTED (DC at the corner), which is what the forward
 * transform produces. */
FFTA_Status FFTA_Fft2RadialProfileF32(const FFTA_Complex32* image,
                                      uint32_t width, uint32_t height,
                                      float* profile, uint32_t bands);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FFT2_H */
