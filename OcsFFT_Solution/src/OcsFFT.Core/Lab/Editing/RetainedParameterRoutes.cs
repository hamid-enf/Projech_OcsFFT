using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    internal sealed class RetainedParameterRoute
    {
        internal RetainedParameterField Field;
        internal Action<AssemblyAnalogJson.Record, double, Provenance> Change;
    }

    /// <summary>
    /// Typed adapters to the existing independent model editors. The portable
    /// analog record is only a copying envelope: each submodel is read, changed
    /// through its own existing With method, and strictly reopened afterwards.
    /// </summary>
    internal static class RetainedParameterRoutes
    {
        internal static IReadOnlyList<RetainedParameterRoute> For(AssemblyAnalogConstruction model)
        {
            var result = new List<RetainedParameterRoute>();
            if (model == null)
                return result;
            if (!CircuitLabScope.Includes(model))
                throw new ArgumentException(CircuitLabScope.DeferredReason);
            if (model.LinearPass != null)
            {
                Inputs(result, "Regulator", model.LinearPass.Inputs,
                    (record, key, value, source) => record.LinearPass = LinearPassJson.Write(
                        LinearPassJson.Read(record.LinearPass).With(key, value, source)));
            }
            if (model.GeneralIc != null)
            {
                Inputs(result, "Analog IC", model.GeneralIc.Inputs,
                    (record, key, value, source) => record.GeneralIc = GeneralIcJson.Write(
                        GeneralIcJson.Read(record.GeneralIc).With(key, value, source)));
            }
            if (model.Instrumentation != null)
            {
                Inputs(result, "Instrumentation", model.Instrumentation.Inputs,
                    (record, key, value, source) => record.Instrumentation = ThreeStageInstrumentationJson.Write(
                        ThreeStageInstrumentationJson.Read(record.Instrumentation).With(key, value, source)));
            }
            if (model.ChargePump != null)
            {
                Inputs(result, "Charge pump", model.ChargePump.Inputs,
                    (record, key, value, source) => record.ChargePump = ChargePumpJson.Write(
                        ChargePumpJson.Read(record.ChargePump).With(key, value, source)));
            }
            if (model.OpticalCoupler != null)
            {
                Inputs(result, "Optical coupler", model.OpticalCoupler.Inputs,
                    (record, key, value, source) => record.OpticalCoupler = OpticalCouplerJson.Write(
                        OpticalCouplerJson.Read(record.OpticalCoupler).With(key, value, source)));
            }
            if (model.Multiplexer != null)
            {
                Inputs(result, "Analog multiplexer", model.Multiplexer.Inputs,
                    (record, key, value, source) => record.Multiplexer = MuxJson.Write(
                        MuxJson.Read(record.Multiplexer).With(key, value, source)));
            }
            if (model.TrackHold != null)
            {
                Inputs(result, "Track and hold", model.TrackHold.Inputs,
                    (record, key, value, source) => record.TrackHold = TrackHoldJson.Write(
                        TrackHoldJson.Read(record.TrackHold).With(key, value, source)));
            }
            if (model.Thermoelectric != null)
            {
                Inputs(result, "Thermoelectric", model.Thermoelectric.Inputs,
                    (record, key, value, source) => record.Thermoelectric = ThermoelectricJson.Write(
                        ThermoelectricJson.Read(record.Thermoelectric).With(key, value, source)));
            }
            if (model.MovingCoil != null)
            {
                Inputs(result, "Moving coil", model.MovingCoil.Inputs,
                    (record, key, value, source) => record.MovingCoil = MovingCoilJson.Write(
                        MovingCoilJson.Read(record.MovingCoil).With(key, value, source)));
            }
            if (model.ShuntReference != null)
            {
                Inputs(result, "Shunt reference", model.ShuntReference.Inputs,
                    (record, key, value, source) => record.ShuntReference = ShuntReferenceJson.Write(
                        ShuntReferenceJson.Read(record.ShuntReference).With(key, value, source)));
            }
            if (model.Photovoltaic != null)
            {
                Inputs(result, "Photovoltaic", model.Photovoltaic.Inputs,
                    (record, key, value, source) => record.Photovoltaic = PhotovoltaicJson.Write(
                        PhotovoltaicJson.Read(record.Photovoltaic).With(key, value, source)));
            }
            if (model.ElectrochemicalCell != null)
            {
                Inputs(result, "Cell", model.ElectrochemicalCell.Inputs,
                    (record, key, value, source) => record.ElectrochemicalCell = ElectrochemicalCellJson.Write(
                        ElectrochemicalCellJson.Read(record.ElectrochemicalCell).With(key, value, source)));
            }
            if (model.Piezoelectric != null)
            {
                Inputs(result, "Piezoelectric", model.Piezoelectric.Inputs,
                    (record, key, value, source) => record.Piezoelectric = PiezoelectricJson.Write(
                        PiezoelectricJson.Read(record.Piezoelectric).With(key, value, source)));
            }
            if (model.Electrostatic != null)
            {
                Inputs(result, "Electrostatic", model.Electrostatic.Inputs,
                    (record, key, value, source) => record.Electrostatic = ElectrostaticJson.Write(
                        ElectrostaticJson.Read(record.Electrostatic).With(key, value, source)));
            }
            if (model.Motor != null)
            {
                Inputs(result, "Motor", model.Motor.Model.Inputs,
                    (record, key, value, source) => {
                        var motor = BrushMotorJson.Read(record.Motor);
                        record.Motor = BrushMotorJson.Write(new BrushMotorConstruction(
                            motor.Model.With(key, value, source), motor.Body));
                    });
                Inputs(result, "Shaft load", model.Motor.Model.Load.Inputs,
                    (record, key, value, source) => {
                        var motor = BrushMotorJson.Read(record.Motor);
                        var load = motor.Model.Load.With(key, value, source);
                        record.Motor = BrushMotorJson.Write(new BrushMotorConstruction(
                            motor.Model.WithLoad(load), motor.Body));
                    });
            }
            if (model.Semiconductor != null)
                Semiconductor(result, model.Semiconductor);
            if (model.Transformer != null)
            {
                foreach (var rule in TransformerConstruction.Rules(model.Transformer.WindingCount))
                {
                    string key = rule.Key;
                    result.Add(new RetainedParameterRoute
                    {
                        Field = new RetainedParameterField("Transformer", model.Transformer.Parameter(key),
                            rule.Minimum, rule.Maximum, rule.Meaning),
                        Change = (record, value, source) => record.Transformer = TransformerConstructionJson.Write(
                            TransformerConstructionJson.Read(record.Transformer).With(key, value, source))
                    });
                }
            }
            if (model.Potentiometer != null)
            {
                foreach (var rule in PotentiometerModel.Rules)
                {
                    string key = rule.Key;
                    var field = new RetainedParameterField("Potentiometer", model.Potentiometer.Parameter(key),
                        rule.Minimum, rule.Maximum, rule.Meaning);
                    result.Add(new RetainedParameterRoute
                    {
                        Field = field,
                        Change = (record, value, source) => record.Potentiometer = PotentiometerJson.Write(
                            PotentiometerJson.Read(record.Potentiometer).With(key, value, source))
                    });
                }
            }
            if (model.Amplifier != null || model.Lamp != null)
                Legacy(result, model);
            return result.AsReadOnly();
        }

        private static void Inputs(
            List<RetainedParameterRoute> result,
            string group,
            InstrumentedInputs inputs,
            Action<AssemblyAnalogJson.Record, string, double, Provenance> edit)
        {
            var parameters = inputs.Export().ToDictionary(parameter => parameter.Name, StringComparer.Ordinal);
            foreach (var rule in inputs.Rules)
            {
                string key = rule.Key;
                var field = new RetainedParameterField(group, parameters[key], rule.Minimum, rule.Maximum, rule.Meaning);
                result.Add(new RetainedParameterRoute
                {
                    Field = field,
                    Change = (record, value, evidence) => edit(record, key, value, evidence)
                });
            }
        }

        private static void Semiconductor(List<RetainedParameterRoute> result, DeviceExperiment experiment)
        {
            foreach (var rule in DeviceParameterRules.For(experiment.Model.Family))
            {
                string key = rule.Key;
                var field = new RetainedParameterField("Transistor", experiment.Model.Parameter(key),
                    rule.Minimum, rule.Maximum, rule.Meaning);
                result.Add(new RetainedParameterRoute
                {
                    Field = field,
                    Change = (record, value, source) =>
                    {
                        var prior = DeviceExperimentJson.Read(record.Semiconductor);
                        var changed = new DeviceExperiment(prior.Model.With(key, value, source), prior.Package, prior.Fixture);
                        record.Semiconductor = DeviceExperimentJson.Write(changed);
                    }
                });
            }
        }

        private static void Legacy(List<RetainedParameterRoute> result, AssemblyAnalogConstruction model)
        {
            var record = JsonSerializer.Deserialize<AssemblyAnalogJson.Record>(AssemblyAnalogJson.Write(model));
            var values = model.Amplifier != null ? record.Amplifier : record.Lamp;
            string group = model.Amplifier != null ? "Amplifier" : "Lamp";
            foreach (var pair in values.Values)
            {
                string key = pair.Key;
                string unit = LegacyUnit(group, key);
                var basis = model.Amplifier?.Provenance ?? model.Lamp.Provenance;
                var parameter = ParameterSpec.Exact(key, unit, pair.Value, basis);
                result.Add(new RetainedParameterRoute
                {
                    Field = new RetainedParameterField(group, parameter, null, null,
                        "Existing " + group.ToLowerInvariant() + " input; complete model validation is applied on save."),
                    Change = (target, value, evidence) =>
                    {
                        var slot = group == "Amplifier" ? target.Amplifier : target.Lamp;
                        slot.Values[key] = value;
                        // These older laws carry one evidence record for the
                        // complete coefficient block, not individual inputs.
                        slot.Evidence = new AssemblyAnalogJson.EvidenceRecord
                        {
                            Kind = evidence.Source.ToString(),
                            Reference = evidence.Reference,
                            Page = evidence.PageOrFigure,
                            Revision = evidence.Revision,
                            Uncertainty = evidence.UncertaintyPct
                        };
                    }
                });
            }
        }

        private static string LegacyUnit(string group, string key)
        {
            if (group == "Amplifier")
            {
                switch (key)
                {
                    case "gain": return "1";
                    case "pole": return "Hz";
                    case "slew": return "V/s";
                    case "outputOhms":
                    case "inputOhms": return "ohm";
                    case "outputLimit":
                    case "quiescent": return "A";
                    default: return "V";
                }
            }
            switch (key)
            {
                case "referenceOhms": return "ohm";
                case "referenceKelvin":
                case "minimumKelvin":
                case "maximumKelvin": return "K";
                case "alpha": return "1/K";
                case "capacity": return "J/K";
                case "conduction": return "W/K";
                case "area": return "m2";
                case "maximumAmps": return "A";
                default: return "1";
            }
        }
    }
}
