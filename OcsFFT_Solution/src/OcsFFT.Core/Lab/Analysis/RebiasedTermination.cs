using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class RebiasedTerminationPoint
    {
        public double FrequencyHz { get; internal set; }
        public string Failure { get; internal set; }
        public Complex InputVoltage { get; internal set; }
        public Complex LoadVoltage { get; internal set; }
        public Complex InputCurrent { get; internal set; }
        public Complex LoadCurrent { get; internal set; }
        public double LoadWatts { get; internal set; }
        public double InputWatts { get; internal set; }
        public double NetworkAbsorbedWatts { get; internal set; }
        public double SourceResistanceWatts { get; internal set; }
        public double TransducerGain { get; internal set; }
        public double? TransducerGainDb { get; internal set; }
        public double MaximumTerminationResidual { get; internal set; }
        public double RelativePowerClosure { get; internal set; }
    }
    public sealed partial class RebiasedTerminationReport
    {
        public AcPort Input { get; internal set; }
        public AcPort Output { get; internal set; }
        public TwoPortTermination Source { get; internal set; }
        public TwoPortTermination Load { get; internal set; }
        public double SourceDcVolts { get; internal set; }
        public double InputDcVolts { get; internal set; }
        public double OutputDcVolts { get; internal set; }
        public double InputDcAmperes { get; internal set; }
        public double LoadDcAmperes { get; internal set; }
        public double BiasResidual { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public IReadOnlyList<DiodeBiasReadback> Diodes { get; internal set; }
        public IReadOnlyList<RebiasedTerminationPoint> Points { get; internal set; }
        public int Refused { get; internal set; }
    }
    public static class RebiasedTermination
    {
        private static double Finite(double value)
        {
            if (!double.IsFinite(value))
                throw new ArgumentException("Rebiased termination arithmetic exceeds finite support.");
            return value;
        }
        private static Complex Checked(Complex value)
        {
            Finite(value.Real);
            Finite(value.Imaginary);
            Finite(value.Magnitude);
            return value;
        }
        private static double Watts(Complex voltage, Complex current)
        {
            return Checked(voltage * Complex.Conjugate(current)).Real;
        }
        private static double Residual(Complex left, Complex right)
        {
            double scale = Finite(left.Magnitude + right.Magnitude);
            return scale > 0 ? Checked(left - right).Magnitude / scale : 0;
        }
        private static double DcVoltage(OperatingPointResult bias, CircuitGraph graph, NetId net)
        {
            var declared = graph.Net(net);
            if (declared == null)
                throw new ArgumentException("DC readback net is not declared: " + net);
            if (declared.IsGround)
                return 0;
            for (int i = 0; i < bias.System.NodeRows; i++)
                if (bias.System.RowNet[i] == net)
                    return Finite(bias.X[i]);
            throw new ArgumentException("DC readback has no solved row; missing nodes are not silently ground: " + net);
        }
        private static Complex Read(List<LabElement> elements, CircuitGraph graph, double frequency,
            NetId a, NetId b, IReadOnlyDictionary<ComponentInstanceId, AcExcitation> drives)
        {
            AssemblyFailure failure;
            string detail;
            var response = AcAnalysis.AtFrequency(elements, graph, frequency, a, b, out failure, out detail, drives);
            if (!response.HasValue)
                throw new ArgumentException("Rebiased transfer refused: " + detail);
            return Checked(new Complex(response.Value.Real, response.Value.Imaginary));
        }
        public static RebiasedTerminationReport Run(CircuitGraph graph, IList<LabElement> primitives,
            ValueMap values, IList<DiodeElement> diodes, AcPort input, AcPort output,
            TwoPortTermination source, TwoPortTermination load, double sourceDc,
            double start, double stop, int points, double ambient,
            CancellationToken cancellation = default(CancellationToken))
        {
            cancellation.ThrowIfCancellationRequested();
            var grid = AcBandMask.Grid(start, stop, points);
            var captured = RebiasedTerminationNetwork.Capture(graph, primitives, values, diodes,
                input, output, source, load, sourceDc);
            var physical = PassiveNetwork.Compile(captured.Graph, captured.Elements, values, ambient);
            int branches = 0;
            foreach (var element in physical.Elements)
                if (element.Kind == ElementKind.VoltageSource || element.Kind == ElementKind.Inductor)
                    branches++;
            double order = Math.Max(1, physical.Graph.Nets.Count + branches);
            double work = (100.0 + 4 * grid.Count) * order * order * order;
            if (!double.IsFinite(work) || work > 2e8)
                throw new ArgumentException("Whole-band rebiased termination bias/four-readout work budget exceeded.");
            cancellation.ThrowIfCancellationRequested();
            var bias = BiasedAcCircuit.Create(physical.Graph, physical.Elements,
                diodes == null ? null : new List<DiodeElement>(diodes), physical.StorageBindings, true);
            var op = bias.OperatingPoint;
            if (op == null || !op.Ok)
                throw new ArgumentException("Rebiased termination requires an actual accepted DC operating point.");
            var report = new RebiasedTerminationReport
            {
                Input = input, Output = output, Source = source, Load = load,
                SourceDcVolts = sourceDc, AmbientCelsius = ambient, BiasResidual = bias.BiasResidual,
                InputDcVolts = Finite(DcVoltage(op, physical.Graph, input.Positive) - DcVoltage(op, physical.Graph, input.Negative)),
                OutputDcVolts = Finite(DcVoltage(op, physical.Graph, output.Positive) - DcVoltage(op, physical.Graph, output.Negative)),
                InputDcAmperes = Finite((DcVoltage(op, physical.Graph, captured.SourceResistorStart) - DcVoltage(op, physical.Graph, captured.SourceResistorStop)) / source.ResistanceOhms),
                LoadDcAmperes = Finite((DcVoltage(op, physical.Graph, captured.LoadResistorStart) - DcVoltage(op, physical.Graph, captured.LoadResistorStop)) / load.ResistanceOhms),
                Diodes = bias.Diodes
            };
            var elements = new List<LabElement>(bias.Elements);
            var drives = new Dictionary<ComponentInstanceId, AcExcitation> { { captured.Drive, new AcExcitation(1, 0) } };
            var rows = new List<RebiasedTerminationPoint>();
            foreach (double frequency in grid)
            {
                cancellation.ThrowIfCancellationRequested();
                RebiasedTerminationPoint row;
                try
                {
                    var v1 = Read(elements, physical.Graph, frequency, input.Positive, input.Negative, drives);
                    cancellation.ThrowIfCancellationRequested();
                    var v2 = Read(elements, physical.Graph, frequency, output.Positive, output.Negative, drives);
                    var i1 = Read(elements, physical.Graph, frequency, captured.SourceResistorStart, captured.SourceResistorStop, drives) / source.ResistanceOhms;
                    cancellation.ThrowIfCancellationRequested();
                    var il = Read(elements, physical.Graph, frequency, captured.LoadResistorStart, captured.LoadResistorStop, drives) / load.ResistanceOhms;
                    var zs = source.AtFrequency(frequency);
                    var zl = load.AtFrequency(frequency);
                    double residual = Math.Max(Residual(Complex.One, Checked(v1 + zs * i1)), Residual(v2, Checked(zl * il)));
                    if (residual > 1e-8)
                        throw new ArgumentException("Rebiased source/load equation residual exceeds 1e-8.");
                    double pin = Watts(v1, i1);
                    double pload = Finite(il.Magnitude * il.Magnitude * load.ResistanceOhms);
                    double sourceLoss = Finite(i1.Magnitude * i1.Magnitude * source.ResistanceOhms);
                    double network = Finite(pin - Watts(v2, il));
                    double closure = Finite(i1.Real - sourceLoss - network - pload);
                    double scale = Finite(Math.Abs(i1.Real) + sourceLoss + Math.Abs(network) + pload);
                    double powerResidual = scale > 0 ? Math.Abs(closure) / scale : 0;
                    if (powerResidual > 1e-8)
                        throw new ArgumentException("Rebiased power closure exceeds 1e-8.");
                    double gain = Finite(4 * source.ResistanceOhms * pload);
                    row = new RebiasedTerminationPoint
                    {
                        FrequencyHz = frequency, InputVoltage = v1, LoadVoltage = v2,
                        InputCurrent = Checked(i1), LoadCurrent = Checked(il), InputWatts = pin,
                        LoadWatts = pload, NetworkAbsorbedWatts = network, SourceResistanceWatts = sourceLoss,
                        TransducerGain = gain, TransducerGainDb = gain > 0 ? 10 * Math.Log10(gain) : (double?)null,
                        MaximumTerminationResidual = residual, RelativePowerClosure = powerResidual
                    };
                }
                catch (ArgumentException ex)
                {
                    row = new RebiasedTerminationPoint { FrequencyHz = frequency, Failure = ex.Message };
                    report.Refused++;
                }
                rows.Add(row);
            }
            cancellation.ThrowIfCancellationRequested();
            report.Points = rows.AsReadOnly();
            return report;
        }
    }
}
