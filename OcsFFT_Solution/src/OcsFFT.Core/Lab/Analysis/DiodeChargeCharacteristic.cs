using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeChargeCharacteristicPoint
    {
        public double JunctionVolts { get; internal set; }
        public double DepletionCoulombs { get; internal set; }
        public double DiffusionCoulombs { get; internal set; }
        public double TotalCoulombs { get; internal set; }
        public double DepletionFarads { get; internal set; }
        public double DiffusionFarads { get; internal set; }
        public double TotalFarads { get; internal set; }
        public double DepletionSlopeFaradsPerVolt { get; internal set; }
        public bool ForwardContinuationUsed { get; internal set; }
        public double DerivativeRelativeDisagreement { get; internal set; }
        public bool DerivativeAgreementMet { get; internal set; }
        public string DerivativeScheme { get; internal set; }
    }
    public sealed class DiodeChargeCharacteristic
    {
        public DiodeChargeSpecification Specification { get; private set; }
        public double SaturationAmperes { get; private set; }
        public double Nvt { get; private set; }
        public double MinimumVolts { get; private set; }
        public double MaximumVolts { get; private set; }
        public double DerivativeStepVolts { get; private set; }
        public IReadOnlyList<DiodeChargeCharacteristicPoint> Points { get; private set; }
        public bool AllDerivativeAuditsMet { get; private set; }
        public int ForwardContinuationSamples { get; private set; }
        private DiodeChargeCharacteristic()
        {
        }
        public static DiodeChargeCharacteristic Sample(DiodeChargeSpecification specification, double saturation,
            double nvt, double minimum, double maximum, int count, double derivativeStep,
            CancellationToken cancellation = default(CancellationToken))
        {
            if (specification == null || !double.IsFinite(saturation) || saturation <= 0 || !double.IsFinite(nvt) || nvt <= 0 ||
                !double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum >= maximum ||
                minimum < specification.MinimumJunctionVolts || maximum > specification.MaximumJunctionVolts ||
                count < 3 || count > 1025 || !double.IsFinite(derivativeStep) || derivativeStep < 1e-9 || derivativeStep > .1)
                throw new ArgumentException("Charge characteristic requires 3..1025 samples inside declared voltage interval and finite explicit derivative step.");
            var rows = new List<DiodeChargeCharacteristicPoint>();
            bool agreement = true;
            int continuation = 0;
            double previous = double.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                double voltage = i == count - 1 ? maximum : minimum + (maximum - minimum) * i / (count - 1);
                if (voltage <= previous)
                    throw new ArgumentException("Voltage sampling is numerically indistinct.");
                var value = specification.AtJunction(voltage, saturation, nvt);
                var audit = DiodeChargeAudit.Run(specification, voltage, saturation, nvt, derivativeStep);
                rows.Add(new DiodeChargeCharacteristicPoint
                {
                    JunctionVolts = voltage,
                    DepletionCoulombs = value.DepletionCoulombs,
                    DiffusionCoulombs = value.DiffusionCoulombs,
                    TotalCoulombs = value.TotalCoulombs,
                    DepletionFarads = value.DepletionFarads,
                    DiffusionFarads = value.DiffusionFarads,
                    TotalFarads = value.TotalFarads,
                    DepletionSlopeFaradsPerVolt = value.DepletionSlopeFaradsPerVolt,
                    ForwardContinuationUsed = value.ForwardContinuationUsed,
                    DerivativeRelativeDisagreement = audit.MaximumRelativeDisagreement,
                    DerivativeAgreementMet = audit.AgreementMet,
                    DerivativeScheme = audit.Scheme
                });
                agreement &= audit.AgreementMet;
                if (value.ForwardContinuationUsed)
                    continuation++;
                previous = voltage;
            }
            return new DiodeChargeCharacteristic
            {
                Specification = specification,
                SaturationAmperes = saturation,
                Nvt = nvt,
                MinimumVolts = minimum,
                MaximumVolts = maximum,
                DerivativeStepVolts = derivativeStep,
                Points = rows.AsReadOnly(),
                AllDerivativeAuditsMet = agreement,
                ForwardContinuationSamples = continuation
            };
        }
        private static void Same(double actual, double expected)
        {
            if (!double.IsFinite(actual) || !double.IsFinite(expected) || actual != expected)
                throw new InvalidOperationException("Retained constitutive charge characteristic changed or is nonfinite.");
        }
        public void Validate(CancellationToken cancellation = default(CancellationToken))
        {
            if (Points == null || Points.Count < 3 || Points.Count > 1025 || Specification == null)
                throw new InvalidOperationException("Incomplete charge characteristic.");
            var replay = Sample(Specification, SaturationAmperes, Nvt, MinimumVolts, MaximumVolts,
                Points.Count, DerivativeStepVolts, cancellation);
            if (replay.AllDerivativeAuditsMet != AllDerivativeAuditsMet || replay.ForwardContinuationSamples != ForwardContinuationSamples)
                throw new InvalidOperationException("Charge characteristic audit summary changed.");
            for (int i = 0; i < Points.Count; i++)
            {
                var actual = Points[i];
                var expected = replay.Points[i];
                Same(actual.JunctionVolts, expected.JunctionVolts);
                Same(actual.DepletionCoulombs, expected.DepletionCoulombs);
                Same(actual.DiffusionCoulombs, expected.DiffusionCoulombs);
                Same(actual.TotalCoulombs, expected.TotalCoulombs);
                Same(actual.DepletionFarads, expected.DepletionFarads);
                Same(actual.DiffusionFarads, expected.DiffusionFarads);
                Same(actual.TotalFarads, expected.TotalFarads);
                Same(actual.DepletionSlopeFaradsPerVolt, expected.DepletionSlopeFaradsPerVolt);
                Same(actual.DerivativeRelativeDisagreement, expected.DerivativeRelativeDisagreement);
                if (actual.DerivativeScheme != expected.DerivativeScheme || actual.DerivativeAgreementMet != expected.DerivativeAgreementMet ||
                    actual.ForwardContinuationUsed != expected.ForwardContinuationUsed)
                    throw new InvalidOperationException("Charge characteristic branch or derivative audit changed.");
            }
        }
        private static string N(double value)
        {
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }
        public string ToCsv(CancellationToken cancellation = default(CancellationToken))
        {
            Validate(cancellation);
            var csv = new StringBuilder("# Constitutive junction Q/C only; not an accepted circuit DC operating range, transient recovery, or stored-energy model\n");
            csv.AppendLine("Is_T_A,nVt_V,minimum_V,maximum_V,step_V,all_derivative_audits_met,forward_continuation_samples");
            csv.Append(N(SaturationAmperes)).Append(',').Append(N(Nvt)).Append(',').Append(N(MinimumVolts)).Append(',')
                .Append(N(MaximumVolts)).Append(',').Append(N(DerivativeStepVolts)).Append(',').Append(AllDerivativeAuditsMet ? 1 : 0).Append(',')
                .Append(ForwardContinuationSamples).AppendLine();
            csv.AppendLine("junction_V,Qdep_C,Qdiff_C,Qtotal_C,Cdep_F,Cdiff_F,Ctotal_F,dCdep_dV_F_per_V,forward_continuation,derivative_relative_disagreement,derivative_agreement,derivative_scheme");
            foreach (var point in Points)
            {
                cancellation.ThrowIfCancellationRequested();
                csv.Append(N(point.JunctionVolts)).Append(',').Append(N(point.DepletionCoulombs)).Append(',')
                    .Append(N(point.DiffusionCoulombs)).Append(',').Append(N(point.TotalCoulombs)).Append(',')
                    .Append(N(point.DepletionFarads)).Append(',').Append(N(point.DiffusionFarads)).Append(',')
                    .Append(N(point.TotalFarads)).Append(',').Append(N(point.DepletionSlopeFaradsPerVolt)).Append(',')
                    .Append(point.ForwardContinuationUsed ? 1 : 0).Append(',').Append(N(point.DerivativeRelativeDisagreement)).Append(',')
                    .Append(point.DerivativeAgreementMet ? 1 : 0).Append(',').Append(point.DerivativeScheme).AppendLine();
            }
            return csv.ToString();
        }
    }
}
