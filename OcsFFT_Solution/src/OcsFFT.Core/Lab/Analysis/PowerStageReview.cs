using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStagePoint
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double OutputVolts { get; }
        public double LoadAmps { get; }
        public double LoadWatts { get; }
        public double SourceTerminalWatts { get; }
        public double SourceEmfWatts { get; }
        public double SourceResistanceWatts { get; }
        public double WholeTerminalResidualWatts { get; }
        public double MaximumNodeResidualAmps { get; }
        public double PhaseAVolts { get; }
        public double PhaseBVolts { get; }
        public double MaximumJunctionKelvin { get; }
        public double MaximumPowerPinAmps { get; }
        public double ExternalCapacitorEnergy { get; }
        public double ExternalInductorEnergy { get; }
        internal PowerStagePoint(PhysicalAssemblyRun run,PowerStagePorts ports,int index)
        {
            var sample=run.Samples[index];
            Start=run.Samples[index-1].Seconds;
            End=sample.Seconds;
            OutputVolts=sample.NodeVolts[ports.OutputPositive]-sample.NodeVolts[ports.OutputNegative];
            var load=run.Document.Components.Single(p=>p.Id==ports.LoadComponent);
            LoadAmps=OutputVolts/load.Value.Typ;
            LoadWatts=OutputVolts*LoadAmps;
            double sourceTerminal=0,emfWork=0,resistance=0,totalPower=0,maxCurrent=0,maxTemperature=0;
            double capacitorEnergy=0,inductorEnergy=0;
            var kcl=run.Document.Nodes.ToDictionary(n=>n.Id,n=>0.0,StringComparer.Ordinal);
            foreach(var part in run.Document.Components)
            {
                double power=0;
                foreach(string pin in part.PinIds)
                {
                    double amps=sample.TerminalCurrents[part.Id+":"+pin];
                    double volts=sample.NodeVolts[part.Node(pin)];
                    kcl[part.Node(pin)]+=amps;
                    power+=volts*amps;
                    if(part.Analog?.GeneralIc!=null) maxCurrent=Math.Max(maxCurrent,Math.Abs(amps));
                }
                totalPower+=power;
                if(ports.SourceComponents.Contains(part.Id))
                {
                    double amps=sample.TerminalCurrents[part.Id+":P"];
                    sourceTerminal-=power;
                    emfWork-=part.Drive.At((Start+End)*.5)*amps;
                    resistance+=part.SeriesOhms*amps*amps;
                }
                if(part.Analog?.GeneralIc!=null)
                    maxTemperature=Math.Max(maxTemperature,sample.State(run.Layout,part,Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcModel.Junction));
                if(part.Primitive==AssemblyPrimitive.Capacitor)
                {
                    double v=sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
                    capacitorEnergy+=.5*part.Value.Typ*v*v;
                }
                if(part.Primitive==AssemblyPrimitive.Inductor)
                {
                    double i=sample.TerminalCurrents[part.Id+":P"];
                    inductorEnergy+=.5*part.Value.Typ*i*i;
                }
                if(part.Analog?.Transformer!=null)
                {
                    var model=part.Analog.Transformer;
                    for(int row=0;row<model.WindingCount;row++)
                        for(int column=0;column<model.WindingCount;column++)
                            inductorEnergy+=.5*sample.State(run.Layout,part,"winding-"+row)*AssemblyAnalogStamp.Inductance(model,row,column)*sample.State(run.Layout,part,"winding-"+column);
                }
            }
            SourceTerminalWatts=sourceTerminal;
            SourceEmfWatts=emfWork;
            SourceResistanceWatts=resistance;
            WholeTerminalResidualWatts=totalPower;
            MaximumNodeResidualAmps=kcl.Values.Max(v=>Math.Abs(v));
            PhaseAVolts=sample.NodeVolts[ports.PhaseANode]-sample.NodeVolts["0"];
            PhaseBVolts=sample.NodeVolts[ports.PhaseBNode]-sample.NodeVolts["0"];
            MaximumJunctionKelvin=maxTemperature;
            MaximumPowerPinAmps=maxCurrent;
            ExternalCapacitorEnergy=capacitorEnergy;
            ExternalInductorEnergy=inductorEnergy;
        }
    }
    public sealed class PowerStageReview
    {
        public PhysicalAssemblyRun Run { get; }
        public PowerStagePorts Ports { get; }
        public IReadOnlyList<PowerStagePoint> Points { get; }
        public double Duration { get; }
        public double MeanOutputVolts { get; }
        public double RmsOutputVolts { get; }
        public double MinimumOutputVolts { get; }
        public double MaximumOutputVolts { get; }
        public double PeakToPeakOutputVolts => MaximumOutputVolts-MinimumOutputVolts;
        public double LoadWork { get; }
        public double SourceTerminalWork { get; }
        public double SourceEmfWork { get; }
        public double SourceResistanceWork { get; }
        public double MaximumNodeResidual { get; }
        public double MaximumWholePowerResidual { get; }
        public bool AllSourcesSelected { get; }
        public double? FiniteWindowLoadToSourceRatio => AllSourcesSelected&&SourceEmfWork>0?LoadWork/SourceEmfWork:null;
        public PowerStageReview(PhysicalAssemblyRun run,PowerStagePorts ports)
        {
            if(run==null||ports==null) throw new ArgumentException("Actual stage run and complete explicit selection required.");
            if(!run.Document.Components.Any(p=>p.Analog?.GeneralIc!=null&&Enf.OcsFFT.Core.Lab.IntegratedCircuits.PowerTransferDefinition.IsTransfer(p.Analog.GeneralIc.Function)))
                throw new ArgumentException("This stage review requires actual explicit power-transfer devices, not a topology name alone.");
            var points=new List<PowerStagePoint>();
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            for(int index=1;index<run.Samples.Count;index++)
            {
                if(run.Samples[index-1].Seconds<ports.WindowStart-tolerance||run.Samples[index].Seconds>ports.WindowEnd+tolerance) continue;
                points.Add(new PowerStagePoint(run,ports,index));
            }
            if(points.Count==0) throw new ArgumentException("Selected window contains no complete accepted intervals.");
            Run=run;
            Ports=ports;
            Points=points.AsReadOnly();
            Duration=points.Sum(p=>p.Step);
            MeanOutputVolts=points.Sum(p=>p.Step*p.OutputVolts)/Duration;
            RmsOutputVolts=Math.Sqrt(points.Sum(p=>p.Step*p.OutputVolts*p.OutputVolts)/Duration);
            MinimumOutputVolts=points.Min(p=>p.OutputVolts);
            MaximumOutputVolts=points.Max(p=>p.OutputVolts);
            LoadWork=points.Sum(p=>p.Step*p.LoadWatts);
            SourceTerminalWork=points.Sum(p=>p.Step*p.SourceTerminalWatts);
            SourceEmfWork=points.Sum(p=>p.Step*p.SourceEmfWatts);
            SourceResistanceWork=points.Sum(p=>p.Step*p.SourceResistanceWatts);
            MaximumNodeResidual=points.Max(p=>p.MaximumNodeResidualAmps);
            MaximumWholePowerResidual=points.Max(p=>Math.Abs(p.WholeTerminalResidualWatts));
            AllSourcesSelected=run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).All(p=>ports.SourceComponents.Contains(p.Id));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual externally wired power-stage selected-window review\n");
            text.AppendLine("Run complete = "+Run.IsComplete+"; explicit accepted window ["+N(Ports.WindowStart)+", "+N(Ports.WindowEnd)+"] s; intervals = "+Points.Count);
            text.AppendLine("Output = "+Ports.OutputPositive+" minus "+Ports.OutputNegative+"; load = "+Ports.LoadComponent+"; selected sources = "+string.Join(", ",Ports.SourceComponents));
            text.AppendLine("Time-weighted output mean / RMS = "+N(MeanOutputVolts)+" / "+N(RmsOutputVolts)+" V");
            text.AppendLine("Actual output min / max / peak-to-peak = "+N(MinimumOutputVolts)+" / "+N(MaximumOutputVolts)+" / "+N(PeakToPeakOutputVolts)+" V");
            text.AppendLine("Actual load work = "+N(LoadWork)+" J; selected source EMF / net terminal export / source resistor heat = "+N(SourceEmfWork)+" / "+N(SourceTerminalWork)+" / "+N(SourceResistanceWork)+" J");
            text.AppendLine("All finite voltage drivers selected = "+AllSourcesSelected+"; finite-window load / EMF work ratio = "+(FiniteWindowLoadToSourceRatio.HasValue?N(FiniteWindowLoadToSourceRatio.Value):"unavailable"));
            text.AppendLine("This ratio is NOT steady-state efficiency. Initial reservoirs and continuing storage/temperature changes can raise or lower it; negative/zero input work makes it unavailable. No clipping to [0,1] masks energy discrepancies.");
            text.AppendLine("Maximum actual node KCL residual = "+N(MaximumNodeResidual)+" A; whole-network terminal-power residual = "+N(MaximumWholePowerResidual)+" W");
            text.AppendLine("Every mean/work uses complete accepted intervals and their solved right-endpoint values, consistent with the backward-Euler receipts. Startup is included unless the user explicitly chooses a later pair of actual endpoints. No hidden DC output target, settling time, continuous crossing or commercial accuracy is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,output_V,load_A,load_W,source_emf_W,source_export_W,source_resistor_W,phase_a_V,phase_b_V,max_junction_K,max_ic_pin_A,external_cap_J,magnetic_J,node_residual_A,power_residual_W\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.OutputVolts),N(p.LoadAmps),N(p.LoadWatts),N(p.SourceEmfWatts),N(p.SourceTerminalWatts),N(p.SourceResistanceWatts),N(p.PhaseAVolts),N(p.PhaseBVolts),N(p.MaximumJunctionKelvin),N(p.MaximumPowerPinAmps),N(p.ExternalCapacitorEnergy),N(p.ExternalInductorEnergy),N(p.MaximumNodeResidualAmps),N(p.WholeTerminalResidualWatts)));
            return text.ToString();
        }
    }
}
