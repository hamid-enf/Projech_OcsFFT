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
} FFTA_WindowConfig;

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
