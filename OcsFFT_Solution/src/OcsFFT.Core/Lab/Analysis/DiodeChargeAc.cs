using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public static class DiodeChargeAc
    {
        internal static Complex Admittance(DiodeChargeBias bias, double frequency)
        {
            var junction = new Complex(bias.JunctionConductanceSiemens, 2 * Math.PI * frequency * bias.Charge.TotalFarads);
            return ThermalComplexSystem.Finite(junction / (1 + bias.SeriesOhms * junction));
        }
        internal static double Relative(Complex error, double scale)
        {
            double relative = scale == 0 ? error.Magnitude : error.Magnitude / scale;
            if (!double.IsFinite(scale) || !double.IsFinite(relative) || relative > 1e-8)
                throw new ArgumentException("Diode charge AC branch current/power ledger failed complex closure.");
            return relative;
        }
        internal static DiodeChargeAcDiodePoint DiodePoint(DiodeChargeBias bias, DiodeChargeSpecification specification,
            double frequency, Complex terminalVoltage, Complex junctionVoltage, double peakBudget)
        {
            double omegaC = 2 * Math.PI * frequency * bias.Charge.TotalFarads;
            var conduction = ThermalComplexSystem.Finite(bias.JunctionConductanceSiemens * junctionVoltage);
            var displacement = ThermalComplexSystem.Finite(Complex.ImaginaryOne * omegaC * junctionVoltage);
            var current = ThermalComplexSystem.Finite(conduction + displacement);
            var admittance = Admittance(bias, frequency);
            var expected = admittance * terminalVoltage;
            double relative = Relative(current - expected, current.Magnitude + expected.Magnitude);
            var voltageResidual = terminalVoltage - junctionVoltage - bias.SeriesOhms * current;
            Relative(voltageResidual, terminalVoltage.Magnitude + junctionVoltage.Magnitude + (bias.SeriesOhms * current).Magnitude);
            double seriesPower = .5 * bias.SeriesOhms * current.Magnitude * current.Magnitude;
            double junctionPower = .5 * bias.JunctionConductanceSiemens * junctionVoltage.Magnitude * junctionVoltage.Magnitude;
            double reactive = -.5 * omegaC * junctionVoltage.Magnitude * junctionVoltage.Magnitude;
            var terminalPower = ThermalComplexSystem.Finite(.5 * terminalVoltage * Complex.Conjugate(current));
            var allocated = ThermalComplexSystem.Finite(new Complex(seriesPower + junctionPower, reactive));
            double powerResidual = Relative(terminalPower - allocated, terminalPower.Magnitude + allocated.Magnitude);
            if (seriesPower < 0 || junctionPower < 0 || admittance.Real < 0)
                throw new ArgumentException("Passive junction charge network produced active small-signal dissipation.");
            double peak = junctionVoltage.Magnitude;
            return new DiodeChargeAcDiodePoint
            {
                Owner = bias.Owner,
                TerminalVoltagePeak = terminalVoltage,
                JunctionVoltagePeak = junctionVoltage,
                TerminalCurrentPeak = current,
                JunctionConductionCurrentPeak = conduction,
                JunctionChargeCurrentPeak = displacement,
                ChargePeakCoulombs = ThermalComplexSystem.Finite(bias.Charge.TotalFarads * junctionVoltage),
                TerminalAdmittanceSiemens = admittance,
                SeriesAverageWatts = ElectrothermalMapCircuit.Finite(seriesPower, "charge AC internal Rs power"),
                JunctionAverageWatts = ElectrothermalMapCircuit.Finite(junctionPower, "charge AC junction power"),
                CapacitiveReactiveVars = ElectrothermalMapCircuit.Finite(reactive, "charge AC reactive power"),
                AverageSmallSignalWatts = terminalPower.Real,
                RelativeCurrentClosure = relative,
                RelativePowerClosure = powerResidual,
                WithinPeakBudget = peak <= peakBudget,
                WithinDeclaredBiasWindow = bias.JunctionVolts - peak >= specification.MinimumJunctionVolts &&
                    bias.JunctionVolts + peak <= specification.MaximumJunctionVolts,
                WithinConductionBiasWindow = bias.JunctionVolts - peak > -5 * bias.Nvt && bias.JunctionVolts + peak <= bias.CriticalVoltage
            };
        }
        internal static IReadOnlyList<DiodeChargeAdmittanceExtremum> Extrema(IReadOnlyList<DiodeChargeAcPoint> points,
            IReadOnlyList<DiodeChargeBias> biases)
        {
            var result = new List<DiodeChargeAdmittanceExtremum>();
            for (int i = 0; i < biases.Count; i++)
            {
                var maximum = new DiodeChargeAdmittanceExtremum { Owner = biases[i].Owner, MinimumRealSiemens = double.PositiveInfinity };
                bool first = true;
                foreach (var point in points)
                {
                    var response = point.Diodes[i];
                    double magnitude = response.TerminalAdmittanceSiemens.Magnitude;
                    if (first || magnitude > maximum.MaximumMagnitudeSiemens)
                    {
                        maximum.MaximumMagnitudeSiemens = magnitude;
                        maximum.FrequencyHz = point.FrequencyHz;
                    }
                    maximum.MinimumRealSiemens = Math.Min(maximum.MinimumRealSiemens, response.TerminalAdmittanceSiemens.Real);
                    maximum.MaximumJunctionPeakVolts = Math.Max(maximum.MaximumJunctionPeakVolts, response.JunctionVoltagePeak.Magnitude);
                    first = false;
                }
                result.Add(maximum);
            }
            return result.AsReadOnly();
        }
        public static DiodeChargeAcReport Run(CircuitGraph graph, IList<LabElement> primitives, ValueMap values,
            IList<DiodeElement> diodes, DiodeChargeAcRequest request, double ambient, NetId measured, NetId reference,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (graph == null || primitives == null || values == null || diodes == null || request == null ||
                diodes.Count != request.Specifications.Count || diodes.Count == 0 ||
                measured.IsEmpty || reference.IsEmpty || measured == reference || graph.Net(measured) == null || graph.Net(reference) == null)
                throw new ArgumentException("Charge AC requires one explicit charge model per diode and distinct declared output/reference nets.");
            foreach(var diode in diodes) if(diode.Model.Extension!=null)
                throw new ArgumentException("Charge AC cannot silently reuse a forward-only charge law for an extended avalanche/optical junction.");
            cancellation.ThrowIfCancellationRequested();
            var graphCopy = new CircuitGraph();
            foreach (var net in graph.Nets)
                graphCopy.AddNet(net.Id, net.IsGround);
            var elements = new List<LabElement>(primitives);
            var diodeCopy = new List<DiodeElement>(diodes);
            var valueCopy = new ValueMap();
            foreach (var id in values.Ids)
            {
                PartValue value;
                if (values.TryGet(id, out value))
                    valueCopy.Set(id, new PartValue(value.Primary, value.Source, value.SeriesResistance, value.Passive, value.SourceDefinition, value.Junction, value.Magnetic, value.Potentiometer));
            }
            var physical = PassiveNetwork.Compile(graphCopy, elements, valueCopy, ambient);
            if (physical.ThermalBindings.Count > 0 && !request.AcceptFrozenThermalModels)
                throw new ArgumentException("Charge AC has configured thermal feedback; explicitly choose frozen thermal policy or use separate electrothermal workflow.");
            int found = 0;
            string driveUnit = null;
            foreach (var element in physical.Elements)
                if (element.Owner == request.DrivenSource)
                {
                    if (element.Kind != ElementKind.VoltageSource && element.Kind != ElementKind.CurrentSource)
                        throw new ArgumentException("Charge AC driven owner is not an independent source.");
                    driveUnit = element.Kind == ElementKind.VoltageSource ? "V" : "A";
                    found++;
                }
            if (found != 1)
                throw new ArgumentException("Charge AC requires exactly one declared independent driven source.");
            int branches = 0;
            foreach (var element in physical.Elements)
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches + 2 * diodes.Count);
            double work = 100 * Math.Pow(2 * order, 3) + 2 * request.Band.Points * Math.Pow(2 * order, 3);
            if (!double.IsFinite(work) || work > 2e8 || (long)request.Band.Points * diodes.Count > 16384)
                throw new ArgumentException("Charge AC complete bias/paired sweep/retained branch schedule exceeds shared work limits.");
            var biased = BiasedAcCircuit.Create(physical.Graph, physical.Elements, diodeCopy, physical.StorageBindings, true);
            var diodeMap = new Dictionary<ComponentInstanceId, DiodeElement>();
            foreach (var diode in diodeCopy)
                diodeMap.Add(diode.Owner, diode);
            var biasByOwner = new Dictionary<ComponentInstanceId, DiodeBiasReadback>(biased.Diodes.Count);
            foreach (var row in biased.Diodes)
                biasByOwner[row.Component] = row;
            var biases = new List<DiodeChargeBias>(request.Specifications.Count);
            foreach (var specification in request.Specifications)
            {
                DiodeElement diode;
                if (!diodeMap.TryGetValue(specification.Owner, out diode))
                    throw new ArgumentException("Charge model names an absent diode.");
                DiodeBiasReadback readback;
                biasByOwner.TryGetValue(diode.Owner, out readback);
                biases.Add(DiodeChargeAudit.Bias(diode, readback, specification, request.DerivativeStepVolts));
            }
            var charged = new DiodeChargeNetwork(physical.Graph, biased, diodeCopy, request.Specifications, biases);
            var drive = new Dictionary<ComponentInstanceId, AcExcitation> { { request.DrivenSource, request.Drive } };
            var conductionElements = new List<LabElement>(biased.Elements);
            var points = new List<DiodeChargeAcPoint>(request.Band.Points);
            bool excursions = true;
            foreach (double frequency in request.Band.Frequencies())
            {
                cancellation.ThrowIfCancellationRequested();
                var baseline = new DiodeChargeAcSolution(physical.Graph, conductionElements, frequency, drive);
                var solved = new DiodeChargeAcSolution(charged.Graph, charged.Elements, frequency, drive);
                var coldOutput = baseline.Voltage(measured) - baseline.Voltage(reference);
                var hotOutput = solved.Voltage(measured) - solved.Voltage(reference);
                double change = (hotOutput - coldOutput).Magnitude;
                double? relative = coldOutput.Magnitude > request.Band.PhaseFloorVolts ? (double?)(100 * change / coldOutput.Magnitude) : null;
                if (relative.HasValue)
                    ElectrothermalMapCircuit.Finite(relative.Value, "relative charge AC response change");
                double? phase = null;
                if (coldOutput.Magnitude > request.Band.PhaseFloorVolts && hotOutput.Magnitude > request.Band.PhaseFloorVolts)
                {
                    double angle = Math.Atan2(hotOutput.Imaginary, hotOutput.Real) - Math.Atan2(coldOutput.Imaginary, coldOutput.Real);
                    if (angle > Math.PI) angle -= 2 * Math.PI;
                    if (angle <= -Math.PI) angle += 2 * Math.PI;
                    phase = angle * 180 / Math.PI;
                }
                var observations = new List<DiodeChargeAcDiodePoint>();
                bool met = true;
                for (int i = 0; i < biases.Count; i++)
                {
                    var diode = diodeMap[biases[i].Owner];
                    var terminal = solved.Voltage(diode.Anode) - solved.Voltage(diode.Cathode);
                    var junction = solved.Voltage(charged.Junctions[diode.Owner]) - solved.Voltage(diode.Cathode);
                    var observation = DiodePoint(biases[i], request.Specifications[i], frequency, terminal, junction, request.MaximumJunctionPeakVolts);
                    met &= observation.WithinPeakBudget && observation.WithinDeclaredBiasWindow && observation.WithinConductionBiasWindow;
                    observations.Add(observation);
                }
                excursions &= met;
                points.Add(new DiodeChargeAcPoint
                {
                    FrequencyHz = frequency,
                    ConductionOnlyOutput = ThermalComplexSystem.Finite(coldOutput),
                    ChargeEnabledOutput = ThermalComplexSystem.Finite(hotOutput),
                    ComplexChangeVolts = ElectrothermalMapCircuit.Finite(change, "charge transfer change"),
                    RelativeComplexChangePercent = relative,
                    PrincipalPhaseChangeDegrees = phase,
                    MaximumRelativeMnaResidual = Math.Max(baseline.MaximumRelativeResidual, solved.MaximumRelativeResidual),
                    Diodes = observations.AsReadOnly(),
                    AllExcursionChecksMet = met
                });
            }
            var report = new DiodeChargeAcReport
            {
                Request = request,
                Measured = measured,
                Reference = reference,
                AmbientCelsius = ambient,
                DriveUnit = driveUnit,
                BiasResidual = biased.BiasResidual,
                Biases = biases.AsReadOnly(),
                Points = points.AsReadOnly(),
                PlannedDenseWork = work,
                Extrema = Extrema(points, biases),
                AllExcursionChecksMet = excursions
            };
            report.Validate(cancellation);
            cancellation.ThrowIfCancellationRequested();
            return report;
        }
    }
}
