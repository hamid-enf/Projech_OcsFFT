/* =====================================================================
 * ffta_detect.h - CFAR detection and FMCW radar geometry.
 *
 * Finding a target in a spectrum is not peak-picking. The noise and
 * clutter floor is unknown, varies across the band, and varies over
 * time; a FIXED threshold either drowns in false alarms when the
 * floor rises or goes blind when it falls. CONSTANT FALSE ALARM RATE
 * detection solves this by estimating the local floor from the cells
 * around the one under test and setting the threshold relative to
 * that estimate - so the false-alarm probability stays put no matter
 * what the floor does.
 *
 * It is a radar algorithm by origin and it is not only used in
 * radar:
 *
 *   - FMCW and pulsed radar: automotive, level gauging, presence
 *     and occupancy sensing, drone and perimeter detection
 *   - sonar and ultrasonic ranging, flow and thickness measurement
 *   - lidar return processing
 *   - spectrum monitoring and interference hunting, where the
 *     question "is there a signal at this frequency?" has exactly
 *     the same shape
 *   - any peak detection over a non-flat, drifting noise floor -
 *     which includes most of the condition-monitoring work
 *     elsewhere in this library
 *
 * Two CFAR variants are provided because they fail differently:
 *
 *   CA-CFAR (cell averaging) uses the mean of the reference cells.
 *   It is optimal for homogeneous noise and it is the baseline. Its
 *   weakness is MASKING: a second target sitting in the reference
 *   window inflates the estimated floor and can hide the first.
 *
 *   OS-CFAR (ordered statistic) uses the k-th smallest reference
 *   cell instead of the mean. A few interfering cells no longer
 *   drag the estimate up, so it survives multiple targets and
 *   clutter edges, at the cost of a small loss in homogeneous noise.
 *
 * Also here: the FMCW geometry that turns bins into metres and
 * metres per second, with the ambiguity limits stated rather than
 * assumed.
 *
 * No heap. OS-CFAR needs no scratch: it finds its order statistic by
 * value bisection rather than sorting a copy, the same technique the
 * machine module uses for its median.
 *
 * WHAT THIS IS NOT: there is no angle estimation, no tracking, no
 * clustering. One detection map in, a list of cells out.
 * ===================================================================== */
#ifndef FFTA_DETECT_H
#define FFTA_DETECT_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. CFAR ------------------------------------------------------ */

typedef enum {
    FFTA_CFAR_CA = 0,   /* cell averaging                              */
    FFTA_CFAR_OS        /* ordered statistic                           */
} FFTA_CfarKind;

typedef struct {
    FFTA_CfarKind kind;
    uint32_t guardCells;     /* each side; excluded from the estimate  */
    uint32_t trainingCells;  /* each side; these form the estimate     */
    float    falseAlarmRate; /* Pfa, e.g. 1e-4                         */
    /* OS-CFAR only: which order statistic to take, as a fraction of
     * the training population. 0.75 is the usual choice - high
     * enough to sit above the noise, low enough to ignore a few
     * interfering targets. Ignored for CA-CFAR. */
    float    osRank;
} FFTA_CfarConfig;

/* Sensible defaults: CA-CFAR, 2 guard, 16 training, Pfa 1e-4. */
FFTA_CfarConfig FFTA_CfarDefaults(void);

/* Why guard cells exist, because leaving them at zero is the most
 * common CFAR mistake: a real target spreads over several bins
 * (window main lobe, range straddling). Without a guard band, the
 * target's own skirts land in the training cells, inflate the
 * estimated floor, and the target suppresses itself. Two to four
 * guard cells each side is normal. */

/* The CA-CFAR threshold multiplier for N reference cells and a
 * target Pfa:  alpha = N * (Pfa^(-1/N) - 1).
 *
 * This is the whole reason CFAR is "constant" false alarm: alpha is
 * derived from the desired Pfa and the window size, not tuned by
 * hand. Returns a negative value on bad arguments. */
float FFTA_CfarAlpha(uint32_t referenceCells, float falseAlarmRate);

typedef struct {
    uint32_t index;
    float    value;
    float    threshold;
    float    snrDb;       /* cell over the estimated local floor       */
} FFTA_Detection;

typedef struct {
    uint32_t count;           /* detections written                    */
    uint32_t totalDetections; /* found, even if `out` was too small    */
    uint32_t cellsTested;
    uint32_t edgeCellsSkipped;
    float    alpha;
    float    meanNoiseFloor;
} FFTA_DetectionReport;

/* Run 1-D CFAR over a power or magnitude array.
 *
 * `cells` holds `count` non-negative values. Feed POWER for the
 * published Pfa maths to hold; magnitude works and detects fine, but
 * the realised false-alarm rate will not be the one requested.
 *
 * Cells within guard+training of either end cannot be tested - there
 * is no window for them - and are reported as `edgeCellsSkipped`
 * rather than being silently treated as non-detections. With 2 guard
 * and 16 training that is 18 cells blind at each end, which on a
 * short range profile is most of it; the count makes that visible.
 *
 * `out` may be NULL with maxDetections 0 for a count-only pass. */
FFTA_Status FFTA_CfarDetect1dF32(const float* cells, uint32_t count,
                                 const FFTA_CfarConfig* cfg,
                                 FFTA_Detection* out,
                                 uint32_t maxDetections,
                                 FFTA_DetectionReport* report);

typedef struct {
    uint32_t row, col;
    float    value;
    float    threshold;
    float    snrDb;
} FFTA_Detection2d;

/* Run 2-D CFAR over a range-Doppler map (or any image).
 *
 * `map` is row-major, `rows` x `cols`. The guard and training counts
 * apply in BOTH axes, so the reference region is a square annulus:
 * a (2*(g+t)+1)^2 block minus the (2*g+1)^2 guard core. */
FFTA_Status FFTA_CfarDetect2dF32(const float* map,
                                 uint32_t rows, uint32_t cols,
                                 const FFTA_CfarConfig* cfg,
                                 FFTA_Detection2d* out,
                                 uint32_t maxDetections,
                                 FFTA_DetectionReport* report);

/* ---- 2. FMCW geometry --------------------------------------------- */

typedef struct {
    float sweepBandwidthHz;  /* B                                      */
    float sweepTimeSeconds;  /* T_chirp                                */
    float centerFrequencyHz; /* f_c, for the Doppler wavelength        */
    float sampleRate;        /* ADC rate on the beat signal            */
    uint32_t samplesPerChirp;/* fast-time FFT length                   */
    uint32_t chirpsPerFrame; /* slow-time FFT length                   */
} FFTA_FmcwConfig;

typedef struct {
    float rangeResolutionM;     /* c / (2B) - set by BANDWIDTH alone   */
    float maxRangeM;            /* from the ADC rate                   */
    float velocityResolutionMs;
    float maxVelocityMs;        /* +/- this, before it wraps           */
    float chirpSlopeHzPerS;
    float wavelengthM;
} FFTA_FmcwGeometry;

/* Derive the geometry. Worth internalising one line of it: range
 * resolution depends ONLY on sweep bandwidth. Not on sweep time, not
 * on sample rate, not on FFT length. Zero-padding the range FFT adds
 * bins and no resolution - the same distinction the zoom transform
 * in ffta_tone makes explicit. */
FFTA_Status FFTA_FmcwGeometryOf(const FFTA_FmcwConfig* cfg,
                                FFTA_FmcwGeometry* out);

/* Range in metres for a fast-time bin: R = c * f_beat / (2 * slope). */
float FFTA_FmcwRangeOfBin(const FFTA_FmcwConfig* cfg, uint32_t rangeBin);

/* Radial velocity for a slow-time bin. Bins above half the Doppler
 * FFT length are NEGATIVE velocities (receding), which is why this
 * takes the FFT length: reading the top half as high positive speeds
 * is a classic sign error that makes approaching traffic look like
 * it is fleeing at the maximum unambiguous velocity. */
float FFTA_FmcwVelocityOfBin(const FFTA_FmcwConfig* cfg,
                             uint32_t dopplerBin);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_DETECT_H */
