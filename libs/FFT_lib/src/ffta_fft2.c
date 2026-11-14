/* =====================================================================
 * ffta_fft2.c - two-dimensional transforms by row-column decomposition.
 * See ffta_fft2.h, especially the memory table.
 * ===================================================================== */

#include "ffta_fft2.h"
#include "ffta_fft.h"
#include "ffta_ifft.h"
#include "ffta_math.h"
#include <math.h>
#include <string.h>

size_t FFTA_Fft2Bytes(uint32_t width, uint32_t height)
{
    if (width == 0u || height == 0u) return 0u;
    /* Overflow check before the multiply, not after. */
    if ((size_t)width > (size_t)-1 / (size_t)height) return 0u;
    const size_t cells = (size_t)width * (size_t)height;
    if (cells > (size_t)-1 / sizeof(FFTA_Complex32)) return 0u;
    return cells * sizeof(FFTA_Complex32);
}

static FFTA_Status check_dims(uint32_t width, uint32_t height)
{
    if (width < 2u || height < 2u) return FFTA_ERR_SIZE;
    if (!FFTA_IsPowerOfTwo(width) || !FFTA_IsPowerOfTwo(height))
        return FFTA_ERR_BAD_CONFIG;
    return FFTA_OK;
}

/* Transform every column via the scratch row. Copying the column
 * out, transforming it contiguously and writing it back beats
 * striding through the image: the stride access touches a different
 * cache line per sample. */
static FFTA_Status transform_columns(FFTA_Complex32* image,
                                     uint32_t width, uint32_t height,
                                     FFTA_Complex32* scratch,
                                     bool inverse)
{
    for (uint32_t c = 0; c < width; ++c) {
        for (uint32_t r = 0; r < height; ++r)
            scratch[r] = image[(size_t)r * width + c];

        const FFTA_Status st = inverse
            ? FFTA_InverseComplexF32(scratch, height)
            : FFTA_FftComplexF32(scratch, height);
        if (st != FFTA_OK) return st;

        for (uint32_t r = 0; r < height; ++r)
            image[(size_t)r * width + c] = scratch[r];
    }
    return FFTA_OK;
}

FFTA_Status FFTA_Fft2ForwardF32(FFTA_Complex32* image,
                                uint32_t width, uint32_t height,
                                FFTA_Complex32* scratch)
{
    if (!image || !scratch) return FFTA_ERR_NULL;
    FFTA_Status st = check_dims(width, height);
    if (st != FFTA_OK) return st;

    for (uint32_t r = 0; r < height; ++r) {
        st = FFTA_FftComplexF32(&image[(size_t)r * width], width);
        if (st != FFTA_OK) return st;
    }
    return transform_columns(image, width, height, scratch, false);
}

FFTA_Status FFTA_Fft2InverseF32(FFTA_Complex32* image,
                                uint32_t width, uint32_t height,
                                FFTA_Complex32* scratch)
{
    if (!image || !scratch) return FFTA_ERR_NULL;
    FFTA_Status st = check_dims(width, height);
    if (st != FFTA_OK) return st;

    /* The 1-D inverse already normalises by its own length, so the
     * row pass divides by width and the column pass by height.
     * Together that is exactly 1/(width*height) - applied once, not
     * twice, which is the error that makes a round trip come back
     * at 1/N of its true amplitude. */
    for (uint32_t r = 0; r < height; ++r) {
        st = FFTA_InverseComplexF32(&image[(size_t)r * width], width);
        if (st != FFTA_OK) return st;
    }
    return transform_columns(image, width, height, scratch, true);
}

FFTA_Status FFTA_Fft2LoadRealF32(const float* real, FFTA_Complex32* image,
                                 uint32_t width, uint32_t height)
{
    if (!real || !image) return FFTA_ERR_NULL;
    if (width == 0u || height == 0u) return FFTA_ERR_SIZE;
    const size_t n = (size_t)width * (size_t)height;
    for (size_t i = 0; i < n; ++i) {
        image[i].re = real[i];
        image[i].im = 0.0f;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_Fft2MagnitudeF32(const FFTA_Complex32* image,
                                  uint32_t width, uint32_t height,
                                  float* magnitude)
{
    if (!image || !magnitude) return FFTA_ERR_NULL;
    if (width == 0u || height == 0u) return FFTA_ERR_SIZE;
    const size_t n = (size_t)width * (size_t)height;
    for (size_t i = 0; i < n; ++i) {
        const double re = (double)image[i].re;
        const double im = (double)image[i].im;
        magnitude[i] = (float)sqrt(re * re + im * im);
    }
    return FFTA_OK;
}

FFTA_Status FFTA_Fft2ShiftF32(FFTA_Complex32* image,
                              uint32_t width, uint32_t height)
{
    if (!image) return FFTA_ERR_NULL;
    if (width < 2u || height < 2u) return FFTA_ERR_SIZE;
    if ((width & 1u) != 0u || (height & 1u) != 0u)
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t hw = width / 2u, hh = height / 2u;
    for (uint32_t r = 0; r < hh; ++r) {
        for (uint32_t c = 0; c < hw; ++c) {
            const size_t tl = (size_t)r * width + c;
            const size_t tr = (size_t)r * width + (c + hw);
            const size_t bl = (size_t)(r + hh) * width + c;
            const size_t br = (size_t)(r + hh) * width + (c + hw);
            FFTA_Complex32 t;
            t = image[tl]; image[tl] = image[br]; image[br] = t;
            t = image[tr]; image[tr] = image[bl]; image[bl] = t;
        }
    }
    return FFTA_OK;
}

FFTA_Status FFTA_Fft2ShiftRealF32(float* data,
                                  uint32_t width, uint32_t height)
{
    if (!data) return FFTA_ERR_NULL;
    if (width < 2u || height < 2u) return FFTA_ERR_SIZE;
    if ((width & 1u) != 0u || (height & 1u) != 0u)
        return FFTA_ERR_BAD_CONFIG;

    const uint32_t hw = width / 2u, hh = height / 2u;
    for (uint32_t r = 0; r < hh; ++r) {
        for (uint32_t c = 0; c < hw; ++c) {
            const size_t tl = (size_t)r * width + c;
            const size_t tr = (size_t)r * width + (c + hw);
            const size_t bl = (size_t)(r + hh) * width + c;
            const size_t br = (size_t)(r + hh) * width + (c + hw);
            float t;
            t = data[tl]; data[tl] = data[br]; data[br] = t;
            t = data[tr]; data[tr] = data[bl]; data[bl] = t;
        }
    }
    return FFTA_OK;
}

float FFTA_Fft2FrequencyU(uint32_t bin, uint32_t size, float samplePitch)
{
    if (size < 2u || bin >= size) return 0.0f;
    if (!(samplePitch > 0.0f)) return 0.0f;
    /* Bins past the halfway point are negative spatial frequencies. */
    const double k = (bin < size / 2u)
        ? (double)bin
        : (double)bin - (double)size;
    return (float)(k / ((double)size * (double)samplePitch));
}

FFTA_Status FFTA_Fft2MultiplyF32(FFTA_Complex32* a,
                                 const FFTA_Complex32* b,
                                 uint32_t width, uint32_t height)
{
    if (!a || !b) return FFTA_ERR_NULL;
    if (width == 0u || height == 0u) return FFTA_ERR_SIZE;
    const size_t n = (size_t)width * (size_t)height;
    for (size_t i = 0; i < n; ++i) {
        const float ar = a[i].re, ai = a[i].im;
        const float br = b[i].re, bi = b[i].im;
        a[i].re = ar * br - ai * bi;
        a[i].im = ar * bi + ai * br;
    }
    return FFTA_OK;
}

FFTA_Status FFTA_Fft2RadialProfileF32(const FFTA_Complex32* image,
                                      uint32_t width, uint32_t height,
                                      float* profile, uint32_t bands)
{
    if (!image || !profile) return FFTA_ERR_NULL;
    if (width < 2u || height < 2u) return FFTA_ERR_SIZE;
    if (bands < 2u) return FFTA_ERR_SIZE;

    /* The profile is a MEAN, not a sum: outer rings contain far more
     * bins than inner ones, and summing would report a rising
     * profile for a perfectly flat spectrum. */
    for (uint32_t i = 0; i < bands; ++i) profile[i] = 0.0f;

    /* Counts live in the output array's shadow; with no heap and no
     * scratch argument, accumulate in two passes instead. */
    const uint32_t hw = width / 2u, hh = height / 2u;
    const double maxR = sqrt((double)hw * hw + (double)hh * hh);
    if (!(maxR > 0.0)) return FFTA_ERR_NUMERIC;

    for (uint32_t band = 0; band < bands; ++band) {
        const double rLo = (double)band * maxR / (double)bands;
        const double rHi = (double)(band + 1u) * maxR / (double)bands;
        double sum = 0.0;
        uint32_t n = 0u;

        for (uint32_t r = 0; r < height; ++r) {
            /* Fold to signed frequency indices: the spectrum is
             * unshifted, so row height-1 is frequency -1, not
             * +(height-1). */
            const double fy = (r < hh) ? (double)r
                                       : (double)r - (double)height;
            for (uint32_t c = 0; c < width; ++c) {
                const double fx = (c < hw) ? (double)c
                                           : (double)c - (double)width;
                const double rad = sqrt(fx * fx + fy * fy);
                if (rad < rLo) continue;
                if (rad >= rHi && !(band == bands - 1u && rad <= maxR))
                    continue;
                const size_t i = (size_t)r * width + c;
                const double re = (double)image[i].re;
                const double im = (double)image[i].im;
                sum += re * re + im * im;
                ++n;
            }
        }
        profile[band] = (n > 0u) ? (float)(sum / (double)n) : 0.0f;
    }
    return FFTA_OK;
}
