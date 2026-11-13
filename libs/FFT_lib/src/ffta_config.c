#include "ffta_config.h"
#include "ffta_math.h"

FFTA_Config FFTA_DefaultConfig(uint32_t fftSize, float samplingFrequency)
{
    FFTA_Config cfg;
    cfg.fftSize = fftSize;
    cfg.samplingFrequency = samplingFrequency;
    cfg.precision = FFTA_PREC_F32;
    cfg.backend = FFTA_BACKEND_PORTABLE_REFERENCE;
    cfg.window.type = FFTA_WINDOW_HANN;
    cfg.window.kaiserBeta = 8.6f;
    cfg.window.gaussianSigma = 0.4f;
    /* v3 parametric windows. These MUST be initialised here: the
     * struct is returned by value from an uninitialised local, so a
     * missing field would be stack garbage the first time someone
     * selects a Tukey or Planck window. */
    cfg.window.tukeyAlpha = 0.5f;
    cfg.window.planckEpsilon = 0.1f;
    cfg.window.exponentialTau = 0.0f;   /* 0 = derive from N */
    cfg.window.poissonAlpha = 2.0f;
    cfg.enableDcRemoval = true;
    cfg.enableDetrend = false;
    cfg.enableWindow = true;
    cfg.enablePhase = true;
    cfg.phaseOnlyOnPeaks = false;
    cfg.enableCoherentGainCorrection = true;
    cfg.amplitudeUnit = FFTA_AMPLITUDE_PEAK;

    cfg.enableNoiseFloor = true;
    cfg.enableAveraging = false;
    cfg.enablePeakDetection = true;
    cfg.enablePeakInterpolation = true;
    cfg.enableHarmonicExtraction = true;
    cfg.enableMetrics = true;

    cfg.peak.method = FFTA_PEAK_LOCAL_MAXIMUM;
    cfg.peak.threshold = 0.0f;
    cfg.peak.thresholdRelativeToMax = 0.0f;
    cfg.peak.adaptiveMultiplier = 6.0f;
    cfg.peak.minDistanceBins = 1u;
    cfg.peak.excludeDc = true;
    cfg.peak.maxPeaks = FFTA_MAX_PEAKS;

    cfg.interpolation.method = FFTA_INTERP_PARABOLIC;
    cfg.interpolation.clampDelta = true;

    cfg.harmonic.maxHarmonics = 10u;
    cfg.harmonic.searchWidthBins = 1u;
    cfg.harmonic.enableAliasing = true;

    cfg.metrics.harmonicCount = 10u;
    cfg.metrics.exclusionBins = 1u;

    cfg.averaging.method = FFTA_AVERAGING_NONE;
    cfg.averaging.count = 8u;
    cfg.averaging.alpha = 0.2f;
    return cfg;
}

FFTA_Status FFTA_ValidateConfig(const FFTA_Config* cfg)
{
    if (!cfg) return FFTA_ERR_NULL;
    if (cfg->fftSize < 8u) return FFTA_ERR_BAD_CONFIG;
    if (!FFTA_IsPowerOfTwo(cfg->fftSize)) return FFTA_ERR_BAD_CONFIG;
    if (cfg->samplingFrequency <= 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (cfg->precision != FFTA_PREC_F32) return FFTA_ERR_UNSUPPORTED; /* Phase-2 implementation path */
    if ((uint32_t)cfg->window.type >= (uint32_t)FFTA_WINDOW__COUNT) return FFTA_ERR_BAD_CONFIG;
    if (cfg->window.type == FFTA_WINDOW_KAISER && cfg->window.kaiserBeta < 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (cfg->window.type == FFTA_WINDOW_TUKEY &&
        (cfg->window.tukeyAlpha < 0.0f || cfg->window.tukeyAlpha > 1.0f)) return FFTA_ERR_BAD_CONFIG;
    if (cfg->window.type == FFTA_WINDOW_PLANCK_TAPER &&
        (cfg->window.planckEpsilon < 0.0f || cfg->window.planckEpsilon > 0.5f)) return FFTA_ERR_BAD_CONFIG;
    if (cfg->window.type == FFTA_WINDOW_GAUSSIAN &&
        (cfg->window.gaussianSigma <= 0.0f || cfg->window.gaussianSigma > 1.0f)) return FFTA_ERR_BAD_CONFIG;
    if (cfg->peak.maxPeaks == 0u || cfg->peak.maxPeaks > FFTA_MAX_PEAKS) return FFTA_ERR_BAD_CONFIG;
    if (cfg->peak.thresholdRelativeToMax < 0.0f) return FFTA_ERR_BAD_CONFIG;
    if (cfg->harmonic.maxHarmonics > FFTA_MAX_HARMONICS) return FFTA_ERR_BAD_CONFIG;
    if (cfg->averaging.alpha <= 0.0f || cfg->averaging.alpha > 1.0f) return FFTA_ERR_BAD_CONFIG;
    return FFTA_OK;
}
