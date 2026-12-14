using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerFixtureRun
    {
        public TransformerFixture Fixture { get; }
        public IReadOnlyList<TransformerFixtureSample> Samples { get; }
        public TransientResult FinalPublication { get; }
        public double PeakAbsCoreTesla { get; }
        public double MaximumFluxEquationResidual { get; }
        public double MaximumDefectIdentityResidual { get; }
        internal TransformerFixtureRun(TransformerFixture fixture,List<TransformerFixtureSample> samples,TransientResult final)
        {
            if(fixture==null||samples==null||samples.Count<2||samples[0].Seconds!=0||samples.Last().Seconds!=fixture.Settings.DurationSeconds)
                throw new ArgumentException("Full transformer accepted fixture history required.");
            for(int i=1;i<samples.Count;i++)
                if(samples[i].Seconds<=samples[i-1].Seconds) throw new ArgumentException("Transformer accepted sample times must strictly increase.");
            Fixture=fixture;
            Samples=samples.AsReadOnly();
            FinalPublication=final;
            PeakAbsCoreTesla=samples.Max(s=>Math.Abs(s.CoreFluxDensityTesla));
            MaximumFluxEquationResidual=samples.Skip(1).Max(s=>s.MaximumFluxEquationResidual.Value);
            MaximumDefectIdentityResidual=samples.Skip(1).Max(s=>Math.Abs(s.MagneticDefectIdentityResidual.Value));
        }
        public TransformerFixtureSample AtOrBefore(double seconds)
        {
            if(!double.IsFinite(seconds)||seconds<0||seconds>Fixture.Settings.DurationSeconds) throw new ArgumentException("Fixture cursor must lie inside the actual accepted history.");
            int low=0,high=Samples.Count-1;
            while(low<high)
            {
                int middle=(low+high+1)/2;
                if(Samples[middle].Seconds<=seconds) low=middle; else high=middle-1;
            }
            return Samples[low];
        }
        public string Report()
        {
            var text=new StringBuilder(Fixture.Value.Magnetic.Transformer.Describe());
            text.AppendLine("CONNECTED TRANSFORMER FIXTURE USING THE PROJECT COMPILER AND EXISTING TRANSIENT SESSION");
            text.AppendLine("Every winding return is explicitly grounded in THIS fixture. This does not modify the selected project, prove isolation or imply that a transformer's windings share a return internally.");
            text.Append("Driven winding ").Append(Fixture.Settings.DrivenWinding+1).Append("; source RMS ").Append(N(Fixture.Settings.SourceVoltsRms)).Append(" V; frequency ")
                .Append(N(Fixture.Settings.FrequencyHz)).Append(" Hz; source offset ").Append(N(Fixture.Settings.OffsetVolts)).AppendLine(" V");
            text.Append("Accepted samples ").Append(Samples.Count).Append("; peak sampled |B| ").Append(N(PeakAbsCoreTesla)).Append(" T; declared linear boundary ")
                .Append(N(Fixture.Value.Magnetic.Transformer.Value("maximumAbsFluxDensity"))).AppendLine(" T");
            text.Append("Maximum coupled flux-equation residual ").Append(N(MaximumFluxEquationResidual)).Append(" V*s; maximum magnetic method-defect identity residual ")
                .Append(N(MaximumDefectIdentityResidual)).AppendLine(" J");
            text.Append("Final solver magnetic plus capacitive storage ").Append(N(FinalPublication.EnergyStored)).Append(" J; initial ").Append(N(FinalPublication.InitialEnergyStored))
                .Append(" J; source energy ").Append(N(FinalPublication.EnergySupplied)).Append(" J; total resistor dissipation ").Append(N(FinalPublication.EnergyDissipated))
                .Append(" J; solver energy imbalance ").Append(N(FinalPublication.EnergyImbalance)).AppendLine(" J");
            text.AppendLine("Shared magnetic field is counted once. Winding evidence reports copper resistor power separately; terminal core-loss shunt power is an empirical equivalent, not measured material hysteresis or core temperature. Electric field energy belongs to actual terminal capacitor branches, including explicit interwinding paths.");
            var endpoint=Samples.Last();
            for(int i=0;i<endpoint.Windings.Count;i++)
            {
                var winding=endpoint.Windings[i];
                text.Append("Winding ").Append(i+1).Append(": endpoint ").Append(N(winding.TerminalVolts)).Append(" V, ").Append(N(winding.CurrentAmps))
                    .Append(" A; sampled peak |V| ").Append(N(Samples.Max(s=>Math.Abs(s.Windings[i].TerminalVolts)))).Append(" V; sampled peak |I| ")
                    .Append(N(Samples.Max(s=>Math.Abs(s.Windings[i].CurrentAmps)))).AppendLine(" A");
            }
            if(Fixture.Rectifier!=null)
            {
                var r=Samples.Last().Rectifier;
                text.Append("Full-bridge endpoint output ").Append(N(r.OutputVolts)).Append(" V; load ").Append(N(r.LoadWatts)).Append(" W; reservoir ").Append(N(r.ReservoirJoules)).AppendLine(" J");
                text.AppendLine("The selected non-driven winding feeds four actual nonlinear Shockley diode branches, an actual reservoir C and load R. Bridge negative has an explicit high-value reference resistor, not a hidden short to a grounded AC terminal. Diode conduction is isothermal and has no recovery, avalanche or surge qualification.");
            }
            text.AppendLine("Startup is solved DC equilibrium, not periodic steady state. Finite duration, sample peaks, small residuals and the energy ledger do not establish temporal convergence or a manufacturer operating rating. Change the driven winding to examine step-up/down connection dependence.");
            return text.ToString();
        }
        public string WindingCsv()
        {
            var text=new StringBuilder("# Actual accepted winding branches; positive current enters the declared dot. Terminal V includes explicit copper drop.\ntime_s,winding,current_A,inductive_V,copper_V,terminal_V,flux_linkage_Wb_turn,copper_W\n");
            foreach(var sample in Samples)
                foreach(var winding in sample.Windings)
                    text.Append(N(sample.Seconds)).Append(',').Append(winding.Winding).Append(',').Append(N(winding.CurrentAmps)).Append(',').Append(N(winding.InductiveVoltage))
                        .Append(',').Append(N(winding.CopperDropVolts)).Append(',').Append(N(winding.TerminalVolts)).Append(',').Append(N(winding.FluxLinkage)).Append(',').Append(N(winding.CopperPowerWatts)).AppendLine();
            return text.ToString();
        }
        public string FieldCsv()
        {
            var text=new StringBuilder("# Model field/loss equivalents, not measured B-H or temperature. Empty initial witness fields are unavailable, not zero.\ntime_s,core_B_T,shared_magnetic_J,terminal_electric_J,copper_W,terminal_core_shunt_W,flux_equation_residual_Vs,magnetic_method_defect_J,defect_identity_residual_J\n");
            foreach(var sample in Samples)
                text.Append(N(sample.Seconds)).Append(',').Append(N(sample.CoreFluxDensityTesla)).Append(',').Append(N(sample.SharedMagneticJoules)).Append(',')
                    .Append(N(sample.ElectricFieldJoules)).Append(',').Append(N(sample.CopperWatts)).Append(',').Append(N(sample.TerminalCoreLossWatts)).Append(',')
                    .Append(Optional(sample.MaximumFluxEquationResidual)).Append(',').Append(Optional(sample.MagneticMethodDefectJoules)).Append(',').Append(Optional(sample.MagneticDefectIdentityResidual)).AppendLine();
            return text.ToString();
        }
        private static string Optional(double? value) => value.HasValue?N(value.Value):"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class TransformerRefinement
    {
        public double EndpointBdifference { get; }
        public IReadOnlyList<double> EndpointCurrentDifferences { get; }
        public IReadOnlyList<double> SampledPeakCurrentDifferences { get; }
        public TransformerRefinement(TransformerFixtureRun coarse,TransformerFixtureRun fine)
        {
            if(coarse==null||fine==null||!ReferenceEquals(coarse.Fixture.Value,fine.Fixture.Value))
                throw new ArgumentException("Transformer refinement requires the exact same retained configured value.");
            if(!ReferenceEquals(coarse.Fixture.Rectifier?.Settings,fine.Fixture.Rectifier?.Settings))
                throw new ArgumentException("Refinement must retain the exact same optional rectifier settings.");
            var a=coarse.Fixture.Settings;
            var b=fine.Fixture.Settings;
            if(a.DrivenWinding!=b.DrivenWinding||a.SourceVoltsRms!=b.SourceVoltsRms||a.SourceResistanceOhms!=b.SourceResistanceOhms||a.FrequencyHz!=b.FrequencyHz
                ||a.OffsetVolts!=b.OffsetVolts||a.DurationSeconds!=b.DurationSeconds||a.Method!=b.Method||!a.LoadOhms.SequenceEqual(b.LoadOhms)||b.MaximumStepSeconds>=a.MaximumStepSeconds)
                throw new ArgumentException("Only maximum step may change in a transformer temporal-refinement comparison.");
            EndpointBdifference=fine.Samples.Last().CoreFluxDensityTesla-coarse.Samples.Last().CoreFluxDensityTesla;
            var endpoint=new List<double>();
            var peaks=new List<double>();
            for(int i=0;i<a.LoadOhms.Count;i++)
            {
                endpoint.Add(fine.Samples.Last().Windings[i].CurrentAmps-coarse.Samples.Last().Windings[i].CurrentAmps);
                peaks.Add(fine.Samples.Max(s=>Math.Abs(s.Windings[i].CurrentAmps))-coarse.Samples.Max(s=>Math.Abs(s.Windings[i].CurrentAmps)));
            }
            EndpointCurrentDifferences=endpoint.AsReadOnly();
            SampledPeakCurrentDifferences=peaks.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("TRANSFORMER EXPLICIT HALF-STEP DIFFERENCES (fine minus coarse, not a pass/fail certificate)\n");
            text.Append("Endpoint B delta ").Append(EndpointBdifference.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" T");
            for(int i=0;i<EndpointCurrentDifferences.Count;i++)
                text.Append("Winding ").Append(i+1).Append(": endpoint I delta ").Append(EndpointCurrentDifferences[i].ToString("G17",CultureInfo.InvariantCulture))
                    .Append(" A; sampled |I| peak delta ").Append(SampledPeakCurrentDifferences[i].ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" A");
            return text.ToString();
        }
    }
}
