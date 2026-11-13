#ifndef FFTA_CONFIG_H
#define FFTA_CONFIG_H

#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    FFTA_WindowType type;
    float kaiserBeta;      /* Common values: 5..14 */
    float gaussianSigma;   /* Typical: 0.3..0.5 */

    /* v3 parametric windows. Zero-initialised configs keep working:
     * FFTA_DefaultConfig() fills the documented defaults, and a 0 value
     * is treated as "use the default" by FFTA_CreateWindowF32. */
    float tukeyAlpha;       /* FFTA_WINDOW_TUKEY        0..1, default 0.5  */
    float planckEpsilon;    /* FFTA_WINDOW_PLANCK_TAPER 0..0.5, def. 0.1   */
    float exponentialTau;   /* FFTA_WINDOW_EXPONENTIAL  decay in samples;
                             * default N/(2*8.69) = -60 dB at the edge     */
    float poissonAlpha;     /* FFTA_WINDOW_HANN_POISSON default 2.0        */
} FFTA_WindowConfig;

/* Published figures of merit for a window (Heinzel 2002 Table 2).
 * Returned by FFTA_WindowInfo() so a caller can pick a window from its
 * MEASUREMENT properties instead of its name. */
typedef struct {
    const char* name;        /* stable ASCII id, e.g. "HFT90D"            */
    float nenbw;             /* normalised equivalent noise bw   [bins]   */
    float bw3dB;             /* -3 dB main-lobe width            [bins]   */
    float sidelobeDb;        /* peak sidelobe level (positive dB down)    */
    float flatnessDb;        /* worst-case scalloping/amplitude error     */
    float overlapPct;        /* recommended (optimal) overlap    [%]      */
    bool  isFlatTop;         /* true: amplitude-accurate family           */
    bool  isParametric;      /* true: honours a FFTA_WindowConfig knob    */
} FFTA_WindowInfo;

typedef struct {
    uint32_t fftSize;
    float samplingFrequency;
    FFTA_Precision precision;
    FFTA_BackendKind backend;
    FFTA_WindowConfig window;

    bool enableDcRemoval;
    bool enableDetrend;
    bool enableWindow;
    bool enablePhase;
    /* Performance option: when enablePhase=true and phaseOnlyOnPeaks=true,
     * the phase array is NOT computed for every bin (2048+ atan2 calls on
     * N=4096). Instead phase is computed only at the detected peak bins and
     * found harmonic bins (Peaks[].phaseRad, Harmonics[].phaseRad and the
     * phase[] array at those bins). Other bins stay 0.
     * Use it when phase is only needed for markers/export.
     * Default false = full phase array. */
    bool phaseOnlyOnPeaks;
    bool enableCoherentGainCorrection;
    FFTA_AmplitudeUnit amplitudeUnit;

    bool enableNoiseFloor;
    bool enableAveraging;
    bool enablePeakDetection;
    bool enablePeakInterpolation;
    bool enableHarmonicExtraction;
    bool enableMetrics;

    FFTA_PeakConfig peak;
    FFTA_InterpolationConfig interpolation;
    FFTA_HarmonicConfig harmonic;
    FFTA_MetricsConfig metrics;
    FFTA_AveragingConfig averaging;
} FFTA_Config;

FFTA_Config FFTA_DefaultConfig(uint32_t fftSize, float samplingFrequency);
FFTA_Status FFTA_ValidateConfig(const FFTA_Config* cfg);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_CONFIG_H */
