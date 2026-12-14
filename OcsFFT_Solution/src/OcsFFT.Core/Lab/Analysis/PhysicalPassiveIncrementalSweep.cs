using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalPassiveIncrementalSweep
    {
        public ComponentInstanceId Owner { get; }
        public int AcceptedIndex { get; }
        public double BiasSeconds { get; }
        public bool ThermalFeedback { get; }
        public IReadOnlyList<PhysicalPassiveIncrementalNetwork> Points { get; }
        public string MainFingerprint { get; }
        private PhysicalPassiveIncrementalSweep(ProjectPhysicalRun run,ComponentInstanceId owner,int acceptedIndex,double firstHertz,double lastHertz,int intervals,bool thermalFeedback,CancellationToken cancellation)
        {
            if(run==null||acceptedIndex<1||acceptedIndex>=run.Samples.Count||!double.IsFinite(firstHertz)||!double.IsFinite(lastHertz)||firstHertz<=0||lastHertz<=firstHertz||lastHertz>1e9||intervals<2||intervals>256)
                throw new ArgumentException("Actual accepted bias, positive increasing frequency window <=1 GHz and 2..256 logarithmic intervals required.");
            Owner=owner;
            AcceptedIndex=acceptedIndex;
            BiasSeconds=run.Samples[acceptedIndex].Seconds;
            ThermalFeedback=thermalFeedback;
            MainFingerprint=run.DocumentFingerprint;
            var points=new List<PhysicalPassiveIncrementalNetwork>();
            double logarithm=Math.Log(lastHertz/firstHertz);
            if(!double.IsFinite(logarithm)) throw new ArgumentException("Frequency ratio exceeds finite logarithmic support.");
            for(int index=0;index<=intervals;index++)
            {
                cancellation.ThrowIfCancellationRequested();
                double hertz=index==intervals?lastHertz:firstHertz*Math.Exp(logarithm*index/intervals);
                points.Add(PhysicalPassiveIncrementalNetwork.At(run,owner,acceptedIndex,hertz,thermalFeedback));
            }
            Points=points.AsReadOnly();
        }
        public static PhysicalPassiveIncrementalSweep Evaluate(ProjectPhysicalRun run,ComponentInstanceId owner,int acceptedIndex,double firstHertz,double lastHertz,int intervals=64,bool thermalFeedback=false,CancellationToken cancellation=default)
        {
            return new PhysicalPassiveIncrementalSweep(run,owner,acceptedIndex,firstHertz,lastHertz,intervals,thermalFeedback,cancellation);
        }
        public string Describe()
        {
            var text=new StringBuilder("Frozen accepted-bias local terminal sweep\n");
            text.Append(Owner).Append(" | sample ").Append(AcceptedIndex).Append(" | t=").Append(N(BiasSeconds)).AppendLine(" s");
            text.Append(Points.Count).Append(" logarithmic points; ").Append(N(Points[0].Hertz)).Append("..").Append(N(Points.Last().Hertz)).AppendLine(" Hz");
            text.Append("Retained electrothermal tangent feedback requested: ").Append(ThermalFeedback).AppendLine();
            text.Append("Frequency points using numerical junction continuation: ").Append(Points.Count(p=>p.UsesJunctionContinuation)).AppendLine();
            text.Append("Frequency points with nonpositive local thermal damping: ").Append(Points.Count(p=>p.HasNonpositiveThermalTangentDamping)).AppendLine();
            text.Append("Worst independently reconstructed scaled KCL residual: ").Append(N(Points.Max(p=>p.MaximumScaledKclResidual))).AppendLine();
            text.Append("Worst mean-power split residual: ").Append(N(Points.Max(p=>Math.Abs(p.PowerSplitResidual)))).AppendLine(" W");
            foreach(var point in Points)
                text.Append(N(point.Hertz)).Append(" Hz | |Y| ").Append(N(point.Admittance.Magnitude)).Append(" S | |Z| ").Append(point.Impedance.HasValue?N(point.Impedance.Value.Magnitude):"open").Append(" ohm | phase(Y) ").Append(N(point.Admittance.Phase*180/Math.PI)).AppendLine(" deg");
            text.AppendLine("All points use the same immutable accepted endpoint and continuous constitutive derivatives. This is not an adaptive-frequency transient, full-main AC solve, manufacturer impedance trace, a proof of equilibrium or stable LTI operation around a changing trajectory. No branch or thermal feedback is silently removed on a singular point; evaluation refuses the sweep rather than publishing an incomplete curve as complete.");
            text.Append("MAIN SHA-256: ").AppendLine(MainFingerprint);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Frozen accepted-bias local derivative response; not hardware/manufacturer qualification\n");
            text.Append("# MAIN SHA-256: ").AppendLine(MainFingerprint);
            text.AppendLine("frequency_Hz,Y_real_S,Y_imag_S,Y_magnitude_S,Y_phase_deg,Z_real_ohm,Z_imag_ohm,Z_magnitude_ohm,Z_phase_deg,max_internal_KCL_A,max_scaled_KCL,power_split_W,thermal_feedback,junction_continuation,nonpositive_thermal_damping");
            foreach(var p in Points)
            {
                text.Append(N(p.Hertz)).Append(',').Append(N(p.Admittance.Real)).Append(',').Append(N(p.Admittance.Imaginary)).Append(',').Append(N(p.Admittance.Magnitude)).Append(',').Append(N(p.Admittance.Phase*180/Math.PI)).Append(',');
                if(p.Impedance.HasValue)
                {
                    var z=p.Impedance.Value;
                    text.Append(N(z.Real)).Append(',').Append(N(z.Imaginary)).Append(',').Append(N(z.Magnitude)).Append(',').Append(N(z.Phase*180/Math.PI));
                }
                else text.Append(",,,");
                text.Append(',').Append(N(p.MaximumKclResidual)).Append(',').Append(N(p.MaximumScaledKclResidual)).Append(',').Append(N(p.PowerSplitResidual)).Append(',').Append(p.IncludesThermalFeedback).Append(',').Append(p.UsesJunctionContinuation).Append(',').Append(p.HasNonpositiveThermalTangentDamping).AppendLine();
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
