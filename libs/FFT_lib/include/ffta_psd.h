/* =====================================================================
 * ffta_psd.h - Welch power spectral DENSITY, and the band maths that
 *              every noise measurement needs.
 *
 * The distinction this file exists for: a SPECTRUM answers "how big is
 * the tone in bin k" and its value depends on the window and on N. A
 * DENSITY answers "how much noise power per hertz" and is independent
 * of both - which is the only way to compare two measurements taken
 * with different settings, or to quote a noise figure in V/sqrt(Hz).
 *
 * The conversion is the window's equivalent noise bandwidth:
 *      PSD = |X|^2 / (fs * sum(w^2))        [V^2/Hz]
 * and the noise bandwidth of one bin is ENBW * fs / N.
 *
 * Welch's method then averages the PSD of overlapping windowed
 * segments. Overlap matters: at the window's recommended overlap the
 * segments are nearly uncorrelated, so K segments cut the variance by
 * about K and the noise floor stops dancing. With N fixed at 4096 this
 * is THE way to buy dynamic range - you cannot buy it with length.
 * ===================================================================== */
#ifndef FFTA_PSD_H
#define FFTA_PSD_H

#include <stdint.h>
#include <stdbool.h>
#include "ffta_types.h"
#include "ffta_status.h"
#include "ffta_config.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef enum {
    FFTA_PSD_DENSITY = 0,   /* V^2/Hz  - noise, broadband             */
    FFTA_PSD_SPECTRUM,      /* V^2     - discrete tones               */
    FFTA_PSD_AMPLITUDE_RMS  /* V rms   - what a voltmeter would read  */
} FFTA_PsdScaling;

typedef struct {
    uint32_t        segmentLength;  /* FFT size per segment, <= 4096   */
    uint32_t        overlapPercent; /* 0..90; 50 or the window's ROV   */
    FFTA_WindowType window;
    FFTA_WindowConfig windowCfg;    /* parametric knobs; may be zeroed */
    float           sampleRate;
    FFTA_PsdScaling scaling;
    bool            removeMeanPerSegment; /* kill DC before windowing  */
} FFTA_PsdConfig;

typedef struct {
    uint32_t bins;            /* segmentLength/2 + 1                   */
    uint32_t segmentsUsed;
    float    binWidthHz;      /* fs / segmentLength                    */
    float    enbwBins;        /* window's normalised ENBW              */
    float    noiseBandwidthHz;/* enbwBins * binWidthHz - the real RBW  */
    float    equivalentDof;   /* ~2 * segments, for confidence bounds  */
} FFTA_PsdResult;

/* Welch estimate over one record.
 *   input/inputLength : the whole capture (may be longer than a segment)
 *   psd               : bins floats, caller-owned
 *   scratchTime       : segmentLength floats
 *   scratchWindow     : segmentLength floats
 *   scratchSpectrum   : segmentLength complex entries
 * Returns FFTA_ERR_SIZE if the record is shorter than one segment. */
FFTA_Status FFTA_WelchPsdF32(const float* input, uint32_t inputLength,
                             const FFTA_PsdConfig* cfg,
                             float* psd,
                             FFTA_PsdResult* result,
                             float* scratchTime,
                             float* scratchWindow,
                             FFTA_Complex32* scratchSpectrum);

/* Integrate a PSD over [lowHz, highHz] -> total power in the band.
 * The honest way to answer "how much noise is in my control loop's
 * bandwidth". Partial bins at the edges are weighted proportionally. */
float FFTA_BandPowerF32(const float* psd, uint32_t bins, float binWidthHz,
                        float lowHz, float highHz, FFTA_PsdScaling scaling);

/* RMS in a band (sqrt of the band power), in the input's own units. */
float FFTA_BandRmsF32(const float* psd, uint32_t bins, float binWidthHz,
                      float lowHz, float highHz, FFTA_PsdScaling scaling);

/* Occupied bandwidth: the narrowest span holding `fraction` (e.g. 0.99)
 * of the total power. The classic emission-mask measurement. */
FFTA_Status FFTA_OccupiedBandwidthF32(const float* psd, uint32_t bins,
                                      float binWidthHz, float fraction,
                                      float* lowHz, float* highHz);

/* Adjacent channel power ratio, in dB: power in the offset channel
 * relative to the main channel. Negative is good. */
float FFTA_AcprF32(const float* psd, uint32_t bins, float binWidthHz,
                   float centerHz, float channelWidthHz, float offsetHz);

/* Convert a V^2/Hz density to dBm/Hz in a given impedance (50 ohm
 * typical for RF, 600 for audio lines). */
float FFTA_DensityToDbmPerHz(float v2PerHz, float impedanceOhms);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_PSD_H */
