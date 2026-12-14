using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerThermalRow
    {
        public double Start { get; }
        public double End { get; }
        public double LedKelvin { get; }
        public double DetectorKelvin { get; }
        public double AmbientKelvin { get; }
        public double LedHeatJoules { get; }
        public double DetectorHeatJoules { get; }
        public double AbsorbedOpticalJoules { get; }
        public double BarrierHeatJoules { get; }
        public double InterdieJoules { get; }
        public double ThermalIncrement { get; }
        public double AmbientExport { get; }
        public double EntropyIncrement { get; }
        public double AmbientEntropyExport { get; }
        public double HeatEntropyInput { get; }
        public double AmbientConductionEntropy { get; }
        public double InterdieConductionEntropy { get; }
        public double MethodEntropy { get; }
        public double EnergyClosure => LedHeatJoules+DetectorHeatJoules+AbsorbedOpticalJoules+BarrierHeatJoules-ThermalIncrement-AmbientExport;
        public double EntropyClosure => EntropyIncrement+AmbientEntropyExport-HeatEntropyInput-AmbientConductionEntropy-InterdieConductionEntropy-MethodEntropy;
        internal OpticalCouplerThermalRow(PhysicalAssemblyRun run,string component,int index)
        {
            var p=new OpticalCouplerInterval(run,component,index);
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog.OpticalCoupler;
            double oldLed=run.Samples[index-1].State(run.Layout,part,OpticalCouplerModel.LedKelvin),oldDetector=run.Samples[index-1].State(run.Layout,part,OpticalCouplerModel.DetectorKelvin);
            Start=p.Start;
            End=p.End;
            LedKelvin=p.LedKelvin;
            DetectorKelvin=p.DetectorKelvin;
            AmbientKelvin=p.Ambient;
            LedHeatJoules=p.Step*p.LedHeat;
            DetectorHeatJoules=p.Step*p.OutputHeat;
            AbsorbedOpticalJoules=p.Step*p.Absorbed;
            BarrierHeatJoules=p.Step*p.BarrierHeat;
            InterdieJoules=p.Step*p.InterdieWatts;
            ThermalIncrement=p.ThermalIncrement;
            AmbientExport=p.AmbientWork;
            EntropyIncrement=m.V("ledThermalCapacity")*Math.Log(LedKelvin/oldLed)+m.V("detectorThermalCapacity")*Math.Log(DetectorKelvin/oldDetector);
            AmbientEntropyExport=AmbientExport/AmbientKelvin;
            HeatEntropyInput=(LedHeatJoules+.5*BarrierHeatJoules)/LedKelvin+(DetectorHeatJoules+AbsorbedOpticalJoules+.5*BarrierHeatJoules)/DetectorKelvin;
            AmbientConductionEntropy=p.LedAmbientWork*(1/AmbientKelvin-1/LedKelvin)+p.DetectorAmbientWork*(1/AmbientKelvin-1/DetectorKelvin);
            InterdieConductionEntropy=InterdieJoules*(1/DetectorKelvin-1/LedKelvin);
            MethodEntropy=EntropyIncrement-p.LedThermalIncrement/LedKelvin-p.DetectorThermalIncrement/DetectorKelvin;
        }
    }
    public sealed class OpticalCouplerThermalReview
    {
        public IReadOnlyList<OpticalCouplerThermalRow> Rows { get; }
        public double EnergyClosure => Rows.Sum(p=>p.EnergyClosure);
        public double EntropyClosure => Rows.Sum(p=>p.EntropyClosure);
        public OpticalCouplerThermalReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty two-die thermal window required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new OpticalCouplerThermalRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independently stored LED / detector thermal energy\n");
            text.AppendLine("LED/output/barrier heat work "+N(Rows.Sum(p=>p.LedHeatJoules))+" / "+N(Rows.Sum(p=>p.DetectorHeatJoules))+" / "+N(Rows.Sum(p=>p.BarrierHeatJoules))+" J");
            text.AppendLine("Detector absorbed optical work "+N(Rows.Sum(p=>p.AbsorbedOpticalJoules))+" J; signed internal LED-to-detector heat "+N(Rows.Sum(p=>p.InterdieJoules))+" J");
            text.AppendLine("Die energy increment "+N(Rows.Sum(p=>p.ThermalIncrement))+" J; signed chamber export "+N(Rows.Sum(p=>p.AmbientExport))+" J; energy closure "+N(EnergyClosure)+" J");
            text.AppendLine("Sensible entropy increment "+N(Rows.Sum(p=>p.EntropyIncrement))+" J/K; chamber entropy export "+N(Rows.Sum(p=>p.AmbientEntropyExport))+" J/K; heat-at-die entropy input "+N(Rows.Sum(p=>p.HeatEntropyInput))+" J/K");
            text.AppendLine("Ambient/interdie conduction production "+N(Rows.Sum(p=>p.AmbientConductionEntropy))+" / "+N(Rows.Sum(p=>p.InterdieConductionEntropy))+" J/K; thermal BE remainder "+N(Rows.Sum(p=>p.MethodEntropy))+" J/K; thermal entropy identity closure "+N(EntropyClosure)+" J/K");
            text.AppendLine("Interdie transfer cancels from total energy, not from entropy production. Each barrier-resistor heat contribution is explicitly split half to each die. Optical absorption is treated as heat deposited at the detector; this report does NOT assign radiation entropy, photon statistics, spectral temperature or total radiative entropy balance. Constant positive heat capacities justify sensible C*ln(Tnew/Told). The BE entropy remainder is numerical, not added physical heat. No hotspot/damage/insulation-temperature qualification is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,led_K,detector_K,ambient_K,led_heat_J,output_heat_J,absorbed_optical_J,barrier_heat_J,interdie_J,thermal_increment_J,ambient_J,energy_closure_J,entropy_increment_J_per_K,ambient_entropy_J_per_K,heat_entropy_J_per_K,ambient_production_J_per_K,interdie_production_J_per_K,method_entropy_J_per_K,entropy_closure_J_per_K\n");
            foreach(var p in Rows)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.LedKelvin),N(p.DetectorKelvin),N(p.AmbientKelvin),N(p.LedHeatJoules),N(p.DetectorHeatJoules),N(p.AbsorbedOpticalJoules),N(p.BarrierHeatJoules),N(p.InterdieJoules),N(p.ThermalIncrement),N(p.AmbientExport),N(p.EnergyClosure),N(p.EntropyIncrement),N(p.AmbientEntropyExport),N(p.HeatEntropyInput),N(p.AmbientConductionEntropy),N(p.InterdieConductionEntropy),N(p.MethodEntropy),N(p.EntropyClosure)));
            return text.ToString();
        }
    }
}
