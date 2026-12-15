using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    /// <summary>
    /// Read-only electrical input projection for the library's optional details.
    /// It never edits a parameter or substitutes fixture settings for a model.
    /// </summary>
    internal static class AnalogCatalogQuantities
    {
        internal static IReadOnlyList<AnalogCatalogQuantity> For(AssemblyComponent part)
        {
            return Array.AsReadOnly(Parameters(part)
                .Select(AnalogCatalogQuantity.FromParameter)
                .ToArray());
        }

        private static IEnumerable<ParameterSpec> Parameters(AssemblyComponent part)
        {
            if (part.Primitive.HasValue)
                return new[] { part.Value };
            if (part.Instrumented != null)
                return part.Instrumented.Model.Export();
            if (part.Coupled != null)
                return part.Coupled.ModelInputs;
            var model = part.Analog;
            if (model == null)
                return Array.Empty<ParameterSpec>();
            if (model.Amplifier != null)
                return AnalogCatalogLegacyQuantities.Amplifier(model.Amplifier);
            if (model.Lamp != null)
                return AnalogCatalogLegacyQuantities.Lamp(model.Lamp);
            if (model.Semiconductor != null)
                return model.Semiconductor.Model.Parameters;
            if (model.Transformer != null)
                return model.Transformer.Parameters;
            if (model.Potentiometer != null)
                return model.Potentiometer.Parameters;
            if (model.Instrumentation != null)
                return model.Instrumentation.Inputs.Export();
            if (model.Motor != null)
                return model.Motor.Model.Inputs.Export().Concat(model.Motor.Body.Inputs.Export());
            if (model.LinearPass != null)
                return model.LinearPass.Inputs.Export();
            if (model.GeneralIc != null)
                return model.GeneralIc.Inputs.Export();
            if (model.ChargePump != null)
                return model.ChargePump.Inputs.Export();
            if (model.OpticalCoupler != null)
                return model.OpticalCoupler.Inputs.Export();
            if (model.Multiplexer != null)
                return model.Multiplexer.Inputs.Export();
            if (model.TrackHold != null)
                return model.TrackHold.Inputs.Export();
            if (model.Thermoelectric != null)
                return model.Thermoelectric.Inputs.Export();
            if (model.MovingCoil != null)
                return model.MovingCoil.Inputs.Export();
            if (model.ShuntReference != null)
                return model.ShuntReference.Inputs.Export();
            if (model.Photovoltaic != null)
                return model.Photovoltaic.Inputs.Export();
            if (model.ElectrochemicalCell != null)
                return model.ElectrochemicalCell.Inputs.Export();
            if (model.Piezoelectric != null)
                return model.Piezoelectric.Inputs.Export();
            if (model.Electrostatic != null)
                return model.Electrostatic.Inputs.Export();
            // Older construction families expose their full retained record in
            // the existing editor rather than an InstrumentedInputs inventory.
            // An empty table is not a claim that their laws have no parameters.
            return Array.Empty<ParameterSpec>();
        }
    }
}
