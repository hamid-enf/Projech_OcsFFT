/* =====================================================================
 * ffta_machine.h - rotating machinery condition monitoring.
 *
 * This is where FFT actually earns its keep in industry. Across pumps,
 * motors, fans, compressors, gearboxes and turbines, the dominant
 * commercial use of a spectrum is not "show me the frequencies" - it
 * is "is this bearing failing, and how long have I got". That workflow
 * has a fixed shape, and the library had none of it:
 *
 *   1. compute the bearing's characteristic defect frequencies from
 *      its GEOMETRY and the shaft speed (they are not harmonics of
 *      running speed - that is exactly what identifies them),
 *   2. judge overall severity as band-limited RMS VELOCITY against
 *      the ISO 20816 / ISO 10816 zones,
 *   3. watch the impulsiveness indicators - crest factor and kurtosis
 *      - because they rise before the spectrum does,
 *   4. decide which fault it is from where the energy sits: 1x is
 *      imbalance, 2x is misalignment, a long harmonic series is
 *      looseness, and non-synchronous lines are the bearing.
 *
 * Everything here is pure arithmetic over a spectrum the caller
 * already owns. No heap, no state, no transform - the same law the
 * rest of the analysis layer follows.
 *
 * SCOPE WARNING, stated plainly: these functions compute the
 * indicators that standards and field practice are built on. They do
 * not certify a machine, they do not know its history, and a severity
 * zone is meaningless without a baseline. Trend them; do not treat a
 * single number as a verdict.
 * ===================================================================== */
#ifndef FFTA_MACHINE_H
#define FFTA_MACHINE_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "ffta_types.h"
#include "ffta_status.h"

#ifdef __cplusplus
extern "C" {
#endif

/* ---- 1. bearing defect frequencies -------------------------------- */

/* Rolling-element bearing geometry. Every manufacturer publishes
 * these four numbers for every part number.
 *
 * `ballDiameter` and `pitchDiameter` only ever appear as a RATIO, so
 * their unit does not matter as long as both use the same one. */
typedef struct {
    uint32_t ballCount;       /* N, rolling elements                  */
    float    ballDiameter;    /* Bd                                   */
    float    pitchDiameter;   /* Pd (bore+outer)/2 is a fair estimate */
    float    contactAngleDeg; /* theta; 0 for a deep-groove ball brg  */
} FFTA_BearingGeometry;

/* The four characteristic frequencies, reported BOTH as orders of
 * running speed and in Hz. Orders are the speed-independent form and
 * are what you store in an asset database; Hz is what you look for in
 * this particular spectrum.
 *
 * None of these are integer orders. That is the whole diagnostic
 * point: a line at 3.585x running speed cannot be imbalance,
 * misalignment or looseness, because those only live on integers. */
typedef struct {
    float shaftHz;      /* running speed, = rpm/60                    */
    float ftfOrder;     /* cage        - fundamental train frequency  */
    float bpfoOrder;    /* outer race  - ball pass frequency, outer   */
    float bpfiOrder;    /* inner race  - ball pass frequency, inner   */
    float bsfOrder;     /* rolling element spin frequency             */
    float ftfHz;
    float bpfoHz;
    float bpfiHz;
    float bsfHz;
} FFTA_BearingFrequencies;

/* FFTA_ERR_NULL for a missing pointer, FFTA_ERR_BAD_CONFIG for a
 * geometry that cannot exist (no balls, non-positive diameters, a
 * ball wider than the pitch circle, |angle| >= 90 deg, rpm <= 0). */
FFTA_Status FFTA_BearingFrequenciesF32(const FFTA_BearingGeometry* geom,
                                       float shaftRpm,
                                       FFTA_BearingFrequencies* out);

/* ---- 2. ISO 20816 severity ---------------------------------------- */

/* ISO 20816-3 machine groups. */
typedef enum {
    FFTA_ISO_GROUP1 = 0,  /* large machines, 300 kW .. 50 MW          */
    FFTA_ISO_GROUP2       /* medium machines, 15 kW .. 300 kW         */
} FFTA_IsoMachineGroup;

typedef enum {
    FFTA_ISO_RIGID = 0,
    FFTA_ISO_FLEXIBLE
} FFTA_IsoMounting;

/* The four evaluation zones. */
typedef enum {
    FFTA_ISO_ZONE_A = 0,  /* newly commissioned                       */
    FFTA_ISO_ZONE_B,      /* unrestricted long-term operation         */
    FFTA_ISO_ZONE_C,      /* unsatisfactory - plan remedial action    */
    FFTA_ISO_ZONE_D       /* unacceptable - damage is possible        */
} FFTA_IsoZone;

/* Band-limited RMS velocity in mm/s from an ACCELERATION amplitude
 * spectrum, which is what an accelerometer and an FFT give you.
 *
 * Integration happens in the frequency domain - velocity amplitude is
 * acceleration amplitude divided by 2*pi*f - because integrating in
 * the time domain amplifies the DC offset and low-frequency drift
 * that every real accelerometer has into a ramp that swamps the
 * answer. Dividing by f does the same thing to the lowest bins, which
 * is precisely why the standard puts a 10 Hz floor on the band.
 *
 * `accelAmplitude` holds PEAK amplitudes in m/s^2 (the library's
 * FFTA_AMPLITUDE_PEAK convention), one per bin, `bins` of them.
 * The default ISO band is 10 Hz .. 1000 Hz; pass 0 for either edge
 * to take the default. Returns FFTA_ERR_SIZE if no bin lands inside
 * the band - better than quietly reporting 0 mm/s on a machine. */
FFTA_Status FFTA_VelocityRmsMmPerSec(const float* accelAmplitude,
                                     uint32_t bins, uint32_t fftSize,
                                     float sampleRate,
                                     float bandLowHz, float bandHighHz,
                                     float* outMmPerSec);

/* Classify an RMS velocity into its zone. The boundaries come from
 * ISO 20816-3; they depend on both the machine group and whether the
 * foundation is rigid or flexible, which is why both are arguments
 * and not assumed. */
FFTA_IsoZone FFTA_Iso20816Zone(float velocityRmsMmPerSec,
                               FFTA_IsoMachineGroup group,
                               FFTA_IsoMounting mounting);

/* "A", "B", "C", "D" - for report lines. Never NULL. */
const char* FFTA_IsoZoneName(FFTA_IsoZone zone);

/* The upper boundary of a zone in mm/s, so a caller can show how much
 * margin is left. Zone D has no upper bound and returns infinity. */
float FFTA_Iso20816ZoneLimit(FFTA_IsoZone zone,
                             FFTA_IsoMachineGroup group,
                             FFTA_IsoMounting mounting);

/* ---- 3. impulsiveness indicators ---------------------------------- */

/* Time-domain severity. These are cheap, they need no spectrum, and
 * they move EARLIER than the spectrum does for an incipient spall:
 * a new pit produces a sharp, rare impact, which lifts kurtosis and
 * crest factor long before it lifts broadband RMS.
 *
 * Read them as a pair and read them as a trend. Crest factor is a
 * known trap on its own - as a bearing degrades from one pit to many,
 * RMS rises faster than peak and the crest factor falls back toward
 * normal while the bearing is getting worse. Kurtosis does the same
 * thing. A falling crest factor on a machine whose RMS is climbing is
 * a late-stage bearing, not a recovering one. */
typedef struct {
    float mean;
    float rms;            /* about the mean                           */
    float peak;           /* max |x - mean|                           */
    float crestFactor;    /* peak / rms; ~1.414 for a pure sine       */
    float kurtosis;       /* 3.0 for Gaussian noise; >4 is impulsive  */
    float skewness;
} FFTA_TimeIndicators;

FFTA_Status FFTA_TimeIndicatorsF32(const float* samples, uint32_t n,
                                   FFTA_TimeIndicators* out);

/* ---- 4. fault attribution ----------------------------------------- */

typedef enum {
    FFTA_MACHINE_OK = 0,
    FFTA_MACHINE_IMBALANCE,      /* 1x dominant, little else          */
    FFTA_MACHINE_MISALIGNMENT,   /* 2x comparable to or above 1x      */
    FFTA_MACHINE_LOOSENESS,      /* a long run of harmonics           */
    FFTA_MACHINE_BEARING         /* energy off the integer orders     */
} FFTA_MachineFault;

typedef struct {
    FFTA_MachineFault fault;
    float    confidence;         /* 0..1, not a probability           */
    float    order1Amplitude;    /* 1x running speed                  */
    float    order2Amplitude;
    float    order3Amplitude;
    uint32_t harmonicCount;      /* harmonics clearly above the floor */
    float    nonSynchronousRatio;/* off-integer energy / total        */
    float    noiseFloor;         /* median bin amplitude              */
} FFTA_MachineReport;

/* Attribute a fault from an amplitude spectrum and a known shaft
 * speed. `amplitude` is `bins` peak amplitudes.
 *
 * `confidence` is a separation margin, not a probability, and it is
 * deliberately not dressed up as one. Treat a low value as "the
 * spectrum does not clearly say", not as "probably fine". */
FFTA_Status FFTA_MachineDiagnoseF32(const float* amplitude, uint32_t bins,
                                    uint32_t fftSize, float sampleRate,
                                    float shaftRpm,
                                    FFTA_MachineReport* out);

const char* FFTA_MachineFaultName(FFTA_MachineFault fault);

#ifdef __cplusplus
}
#endif

#endif /* FFTA_MACHINE_H */
