using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Adapts older scalar-property laws to the same read-only default table.
    /// These are exact values of an educational law, not newly inferred device
    /// tolerances, manufacturer minima/maxima or component safety ratings.
    /// </summary>
    internal static class AnalogCatalogLegacyQuantities
    {
        internal static IEnumerable<ParameterSpec> Amplifier(OperationalAmplifierModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));
            yield return Scalar(
                nameof(model.DcOpenLoopGain),
                "1",
                model.DcOpenLoopGain,
                model.Provenance);
            yield return Scalar(
                nameof(model.DominantPoleHz),
                "Hz",
                model.DominantPoleHz,
                model.Provenance);
            yield return Scalar(
                nameof(model.SlewVoltsPerSecond),
                "V/s",
                model.SlewVoltsPerSecond,
                model.Provenance);
            yield return Scalar(
                nameof(model.OutputOhms),
                "ohm",
                model.OutputOhms,
                model.Provenance);
            yield return Scalar(
                nameof(model.OutputLimitAmps),
                "A",
                model.OutputLimitAmps,
                model.Provenance);
            yield return Scalar(
                nameof(model.InputDifferentialOhms),
                "ohm",
                model.InputDifferentialOhms,
                model.Provenance);
            yield return Scalar(
                nameof(model.InputOffsetVolts),
                "V",
                model.InputOffsetVolts,
                model.Provenance);
            yield return Scalar(
                nameof(model.QuiescentAmps),
                "A",
                model.QuiescentAmps,
                model.Provenance);
            yield return Scalar(
                nameof(model.MinimumSupplyVolts),
                "V",
                model.MinimumSupplyVolts,
                model.Provenance);
            yield return Scalar(
                nameof(model.MaximumSupplyVolts),
                "V",
                model.MaximumSupplyVolts,
                model.Provenance);
            yield return Scalar(
                nameof(model.OutputHeadroomVolts),
                "V",
                model.OutputHeadroomVolts,
                model.Provenance);
            yield return Scalar(
                nameof(model.InputHeadroomVolts),
                "V",
                model.InputHeadroomVolts,
                model.Provenance);
        }

        internal static IEnumerable<ParameterSpec> Lamp(IncandescentLampModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));
            yield return Scalar(
                nameof(model.ReferenceOhms),
                "ohm",
                model.ReferenceOhms,
                model.Provenance);
            yield return Scalar(
                nameof(model.ReferenceKelvin),
                "K",
                model.ReferenceKelvin,
                model.Provenance);
            yield return Scalar(
                nameof(model.AlphaPerKelvin),
                "1/K",
                model.AlphaPerKelvin,
                model.Provenance);
            yield return Scalar(
                nameof(model.HeatCapacityJoulesPerKelvin),
                "J/K",
                model.HeatCapacityJoulesPerKelvin,
                model.Provenance);
            yield return Scalar(
                nameof(model.ConductionWattsPerKelvin),
                "W/K",
                model.ConductionWattsPerKelvin,
                model.Provenance);
            yield return Scalar(
                nameof(model.FilamentAreaSquareMetres),
                "m2",
                model.FilamentAreaSquareMetres,
                model.Provenance);
            yield return Scalar(
                nameof(model.Emissivity),
                "1",
                model.Emissivity,
                model.Provenance);
            yield return Scalar(
                nameof(model.MinimumKelvin),
                "K",
                model.MinimumKelvin,
                model.Provenance);
            yield return Scalar(
                nameof(model.MaximumKelvin),
                "K",
                model.MaximumKelvin,
                model.Provenance);
            yield return Scalar(
                nameof(model.MaximumAbsAmps),
                "A",
                model.MaximumAbsAmps,
                model.Provenance);
            yield return Scalar(
                nameof(model.EnvelopeTransmission),
                "1",
                model.EnvelopeTransmission,
                model.Provenance);
        }

        private static ParameterSpec Scalar(string name, string unit, double value, Provenance basis)
        {
            return ParameterSpec.Exact(name, unit, value, basis);
        }
    }
}
