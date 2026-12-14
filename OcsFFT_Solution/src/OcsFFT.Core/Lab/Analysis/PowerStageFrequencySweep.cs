using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageFrequencySample
    {
        public double Hertz { get; }
        public Complex OutputVolts { get; }
        public Complex DrivenSourceAmps { get; }
        public Complex? VoltageRatio { get; }
        public double? Decibels => VoltageRatio.HasValue&&VoltageRatio.Value.Magnitude>0?20*Math.Log10(VoltageRatio.Value.Magnitude):null;
        public double? PhaseDegrees => VoltageRatio.HasValue?VoltageRatio.Value.Phase*180/Math.PI:null;
        public double ElectricalResidual { get; }
        public double ThermalResidual { get; }
        public double WindingResidual { get; }
        internal PowerStageFrequencySample(PowerStageFrozenResponse response,string positive,string negative,string driver,Complex source)
        {
            Hertz=response.Hertz;
            OutputVolts=response.Output(positive,negative);
            DrivenSourceAmps=response.SourceIntoDeviceAmps[driver];
            VoltageRatio=source==Complex.Zero?null:OutputVolts/source;
            ElectricalResidual=response.MaximumKclResidual;
            ThermalResidual=response.MaximumThermalResidual;
            WindingResidual=response.MaximumWindingResidual;
        }
    }
    public sealed class PowerStageFrequencySweep
    {
        public IReadOnlyList<PowerStageFrequencySample> Samples { get; }
        public double ActualSeconds { get; }
        public string OutputPositive { get; }
        public string OutputNegative { get; }
        public string Driver { get; }
        public bool ThermalFeedback { get; }
        public PowerStageFrequencySweep(PhysicalAssemblyRun run,int index,double first,double last,int count,string positive,string negative,string driver,
            IReadOnlyDictionary<string,Complex> sources,IReadOnlyDictionary<string,Complex> ambient,bool thermalFeedback)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted stage endpoint required.");
            if(!double.IsFinite(first)||!double.IsFinite(last)||first<=0||last<=first||last>1e8||count<2||count>101)
                throw new ArgumentException("Two through 101 explicit increasing positive logarithmic frequency samples required.");
            if(sources==null||!sources.ContainsKey(driver)) throw new ArgumentException("Explicit actual driven source selection required.");
            var samples=new List<PowerStageFrequencySample>();
            for(int ordinal=0;ordinal<count;ordinal++)
            {
                double fraction=ordinal/(double)(count-1);
                double hertz=Math.Exp(Math.Log(first)+fraction*(Math.Log(last)-Math.Log(first)));
                if(ordinal==0) hertz=first;
                if(ordinal==count-1) hertz=last;
                var response=new PowerStageFrozenResponse(run,index,hertz,sources,ambient,thermalFeedback);
                samples.Add(new PowerStageFrequencySample(response,positive,negative,driver,sources[driver]));
            }
            Samples=samples.AsReadOnly();
            ActualSeconds=run.Samples[index].Seconds;
            OutputPositive=positive;
            OutputNegative=negative;
            Driver=driver;
            ThermalFeedback=thermalFeedback;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate LOCAL frozen-topology stage frequency samples\n");
            text.AppendLine("Actual endpoint = "+N(ActualSeconds)+" s; output = "+OutputPositive+" minus "+OutputNegative+"; normalization source = "+Driver+"; thermal feedback = "+ThermalFeedback);
            foreach(var p in Samples)
                text.AppendLine(N(p.Hertz)+" Hz: actual local output = "+InstrumentationComplexSystem.Format(p.OutputVolts)+" V; ratio = "+(p.VoltageRatio.HasValue?InstrumentationComplexSystem.Format(p.VoltageRatio.Value):"unavailable (zero normalizing EMF)"));
            text.AppendLine("The normalization is not a single-input transfer function if other independent source or ambient phasors are also nonzero. Phase is principal phase, not unwrapped. No -3 dB crossing, phase margin, averaged converter stability or PWM/charge-pump switching transfer is inferred from sparse frozen-state samples.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("actual_s,hertz,thermal_feedback,output_real_V,output_imag_V,source_current_real_A,source_current_imag_A,ratio_real,ratio_imag,ratio_dB,principal_phase_deg,kcl_residual_A,thermal_residual_W,winding_residual_V\n");
            foreach(var p in Samples)
                text.AppendLine(string.Join(",",N(ActualSeconds),N(p.Hertz),ThermalFeedback?"true":"false",N(p.OutputVolts.Real),N(p.OutputVolts.Imaginary),N(p.DrivenSourceAmps.Real),N(p.DrivenSourceAmps.Imaginary),p.VoltageRatio.HasValue?N(p.VoltageRatio.Value.Real):"",p.VoltageRatio.HasValue?N(p.VoltageRatio.Value.Imaginary):"",p.Decibels.HasValue?N(p.Decibels.Value):"",p.PhaseDegrees.HasValue?N(p.PhaseDegrees.Value):"",N(p.ElectricalResidual),N(p.ThermalResidual),N(p.WindingResidual)));
            return text.ToString();
        }
    }
}
