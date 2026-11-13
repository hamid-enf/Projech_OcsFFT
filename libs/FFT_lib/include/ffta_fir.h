/* =====================================================================
 * ffta_fir.h - FIR design + running, Hilbert/envelope demodulation,
 *              decimation, and fast FFT convolution (overlap-add).
 *
 * The three jobs this covers that an IIR cannot:
 *
 *  1. EXACTLY LINEAR PHASE. A symmetric FIR delays every frequency by
 *     the same (taps-1)/2 samples, so a filtered switching edge keeps
 *     its shape. Anti-alias filters ahead of decimation need this.
 *
 *  2. ENVELOPE DEMODULATION - the standard bearing/gear diagnostic and
 *     the same maths that extracts a switching converter's ripple
 *     envelope. Band-pass around the resonance, take the analytic
 *     magnitude via a Hilbert FIR, then FFT the envelope: the defect
 *     rate appears as a clean low-frequency line that is invisible in
 *     the raw spectrum. (BPFO/BPFI/BSF/FTF live here.)
 *
 *  3. BLOCK-STREAMED CONVOLUTION. FFTA_OverlapAdd carries the filter
 *     tail across block boundaries, so a record filtered in chunks is
 *     bit-identical to the same record filtered in one pass - which is
 *     exactly what plain bin-zeroing could never do.
 *
 *     HONEST COST: this is DIRECT convolution, taps*N multiplies, NOT
 *     the O(N log N) FFT overlap-add. The name is the classic one for
 *     the tail-carry structure and the SEAM behaviour is identical;
 *     only the arithmetic cost differs. An earlier revision of this
 *     header advertised O(N log N) - it was never implemented and the
 *     claim is withdrawn rather than left to mislead a caller sizing a
 *     real-time budget. For long filters, decimate first (see
 *     FFTA_Decimate) or mask in the frequency domain.
 *
 * NO HEAP: all state and coefficient storage is caller-owned.
 * ===================================================================== */
#ifndef FFTA_FIR_H
#define FFTA_FIR_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_status.h"
#include "ffta_types.h"
#include "ffta_config.h"

#ifdef __cplusplus
extern "C" {
#endif

#ifndef FFTA_MAX_FIR_TAPS
#define FFTA_MAX_FIR_TAPS 512u
#endif

typedef struct {
    float*   coeff;        /* caller-owned, >= taps                    */
    float*   history;      /* caller-owned, >= taps (circular)         */
    uint32_t taps;
    uint32_t pos;
    float    sampleRate;
    float    groupDelaySamples;  /* (taps-1)/2 for the symmetric types */
} FFTA_Fir;

typedef enum {
    FFTA_FIR_LOWPASS = 0,
    FFTA_FIR_HIGHPASS,
    FFTA_FIR_BANDPASS,
    FFTA_FIR_BANDSTOP,
    FFTA_FIR_HILBERT,      /* 90-degree shifter, for the analytic signal */
    FFTA_FIR_DIFFERENTIATOR
} FFTA_FirKind;

/* Windowed-sinc design. `window` picks the taper - the whole v3 window
 * catalogue is available, so a Kaiser or Blackman-Harris FIR costs
 * nothing extra. taps should be ODD for types 1/2 symmetry. */
FFTA_Status FFTA_FirDesign(FFTA_Fir* fir,
                           FFTA_FirKind kind,
                           float sampleRate,
                           float cutoff1Hz,
                           float cutoff2Hz,
                           FFTA_WindowType window,
                           const FFTA_WindowConfig* windowCfg);

/* Minimum taps for a transition band and stopband attenuation
 * (Kaiser's estimate: taps ~ (A-8)/(2.285 dw)). Lets a caller size the
 * buffer BEFORE designing. */
uint32_t FFTA_FirEstimateTaps(float sampleRate, float transitionHz, float stopbandDb);

void  FFTA_FirReset(FFTA_Fir* fir);
float FFTA_FirProcessSample(FFTA_Fir* fir, float x);
FFTA_Status FFTA_FirProcessBlock(FFTA_Fir* fir, const float* in, float* out,
                                 uint32_t length);
float FFTA_FirMagnitudeDb(const FFTA_Fir* fir, float freqHz);

/* ---- envelope / demodulation ------------------------------------- */

/* Analytic magnitude (envelope) of a real block, via the FFT: zero the
 * negative-frequency half, inverse-transform, take |.|. Cleaner and
 * cheaper than a Hilbert FIR for a whole block, and it is exact at the
 * block centre. `scratchSpectrum` needs fftSize/2+1 complex entries.
 *
 * This is the front half of envelope analysis: band-pass the signal
 * around the resonance FIRST (FFTA_BiquadBandPass or an FIR), then
 * call this, then FFT the envelope. */
FFTA_Status FFTA_EnvelopeF32(const float* in, float* envelope,
                             uint32_t length,
                             FFTA_Complex32* scratchSpectrum,
                             float* scratchTime);

/* The whole bearing-style chain in one call: band-pass -> envelope ->
 * remove the envelope's DC. Leaves `envelope` ready to be fed to the
 * normal FFTA_ProcessF32 so the defect rate shows up as a line.
 *   bandLowHz/bandHighHz : the resonance band to demodulate
 *   envelope, scratch*   : caller-owned, `length` long
 * Returns FFTA_ERR_BAD_CONFIG if the band is not inside (0, fs/2). */
FFTA_Status FFTA_EnvelopeDemodulateF32(const float* in, float* envelope,
                                       uint32_t length, float sampleRate,
                                       float bandLowHz, float bandHighHz,
                                       FFTA_Complex32* scratchSpectrum,
                                       float* scratchTime);

/* ---- rate change -------------------------------------------------- */

/* Decimate by an integer factor with an anti-alias FIR in front.
 * Halving the rate doubles the resolution of a 4096-point transform on
 * the band that is left - the correct way to "zoom" without growing N.
 * outLength receives length/factor. */
FFTA_Status FFTA_Decimate(const float* in, uint32_t length,
                          uint32_t factor,
                          float* out, uint32_t* outLength,
                          FFTA_Fir* antiAlias);

/* ---- fast convolution --------------------------------------------- */

/* Overlap-add state. blockSize is the FFT length (<= 4096), and the
 * usable hop is blockSize - taps + 1. */
typedef struct {
    const float* coeff;
    uint32_t     taps;
    uint32_t     blockSize;
    float*       overlap;      /* taps-1 floats, caller-owned */
    uint32_t     overlapLen;
} FFTA_OverlapAdd;

FFTA_Status FFTA_OverlapAddInit(FFTA_OverlapAdd* ola, const float* coeff,
                                uint32_t taps, uint32_t blockSize,
                                float* overlapBuffer);
/* Filters `length` samples (length <= blockSize-taps+1) continuously:
 * consecutive calls join seamlessly, with no block-edge step. */
FFTA_Status FFTA_OverlapAddProcess(FFTA_OverlapAdd* ola,
                                   const float* in, float* out,
                                   uint32_t length);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_FIR_H */
