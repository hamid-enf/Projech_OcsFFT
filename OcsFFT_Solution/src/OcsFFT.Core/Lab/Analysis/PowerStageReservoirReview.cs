using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageReservoirWitness
    {
        public string Component { get; }
        public AssemblyPrimitive Kind { get; }
        public double InitialState { get; }
        public double FinalState { get; }
        public double InitialEnergy { get; }
        public double FinalEnergy { get; }
        public double MinimumState { get; }
        public double MaximumState { get; }
        public double RmsTerminalCurrent { get; }
        public double TerminalWork { get; }
        public double SeriesHeat { get; }
        public double MethodDefect { get; }
        public double IntegratedRate { get; }
        public double StateIntegralResidual { get; }
        public double EnergyClosure => TerminalWork-(FinalEnergy-InitialEnergy)-SeriesHeat-MethodDefect;
        internal PowerStageReservoirWitness(PhysicalAssemblyRun run,PowerStagePorts ports,AssemblyComponent part)
        {
            Component=part.Id;
            Kind=part.Primitive.Value;
            bool capacitor=Kind==AssemblyPrimitive.Capacitor;
            if(!capacitor&&Kind!=AssemblyPrimitive.Inductor) throw new ArgumentException("Explicit external L/C reservoir required.");
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            var initial=run.Samples.First(p=>Math.Abs(p.Seconds-ports.WindowStart)<=tolerance);
            double State(PhysicalAssemblySnapshot sample)
                => capacitor?sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")]:sample.NextMemory.Get(part.Id+".inductor-current");
            double old=State(initial),first=old,min=old,max=old,work=0,heat=0,defect=0,rate=0,squaredCurrent=0,duration=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Samples[index-1];
                var sample=run.Samples[index];
                if(before.Seconds<ports.WindowStart-tolerance||sample.Seconds>ports.WindowEnd+tolerance) continue;
                double dt=sample.Seconds-before.Seconds;
                double volts=sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
                double amps=sample.TerminalCurrents[part.Id+":P"];
                double state=State(sample);
                work+=dt*volts*amps;
                heat+=capacitor?0:dt*part.SeriesOhms*amps*amps;
                defect+=.5*part.Value.Typ*(state-old)*(state-old);
                rate+=dt*(capacitor?amps:volts-part.SeriesOhms*amps);
                squaredCurrent+=dt*amps*amps;
                duration+=dt;
                min=Math.Min(min,state);
                max=Math.Max(max,state);
                old=state;
            }
            if(duration<=0) throw new ArgumentException("Actual selected reservoir window has no intervals.");
            InitialState=first;
            FinalState=old;
            InitialEnergy=.5*part.Value.Typ*first*first;
            FinalEnergy=.5*part.Value.Typ*old*old;
            MinimumState=min;
            MaximumState=max;
            RmsTerminalCurrent=Math.Sqrt(squaredCurrent/duration);
            TerminalWork=work;
            SeriesHeat=heat;
            MethodDefect=defect;
            IntegratedRate=rate;
            StateIntegralResidual=rate-part.Value.Typ*(old-first);
        }
    }
    public sealed class PowerStageReservoirReview
    {
        public IReadOnlyList<PowerStageReservoirWitness> Reservoirs { get; }
        public PowerStageReservoirReview(PhysicalAssemblyRun run,PowerStagePorts ports)
        {
            if(run==null||ports==null) throw new ArgumentException("Actual retained stage and explicit accepted window required.");
            Reservoirs=Array.AsReadOnly(run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.Capacitor||p.Primitive==AssemblyPrimitive.Inductor)
                .Select(p=>new PowerStageReservoirWitness(run,ports,p)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent external reservoir charge / volt-second / field review\n");
            foreach(var p in Reservoirs)
            {
                string unit=p.Kind==AssemblyPrimitive.Capacitor?"V":"A";
                string rateUnit=p.Kind==AssemblyPrimitive.Capacitor?"C":"V*s";
                text.AppendLine(p.Component+" / "+p.Kind+": actual initial/final state="+N(p.InitialState)+" / "+N(p.FinalState)+" "+unit+"; min/max="+N(p.MinimumState)+" / "+N(p.MaximumState)+" "+unit);
                text.AppendLine("  field initial/final="+N(p.InitialEnergy)+" / "+N(p.FinalEnergy)+" J; terminal work="+N(p.TerminalWork)+" J; actual series heat="+N(p.SeriesHeat)+" J");
                text.AppendLine("  numerical defect="+N(p.MethodDefect)+" J; closure="+N(p.EnergyClosure)+" J; RMS actual pin current="+N(p.RmsTerminalCurrent)+" A");
                text.AppendLine("  integrated physical rate="+N(p.IntegratedRate)+" "+rateUnit+"; state-integral residual="+N(p.StateIntegralResidual)+" "+rateUnit);
            }
            text.AppendLine("Capacitor charge integral is C*deltaV. Inductor flux-linkage integral uses terminal voltage minus actual primitive DCR drop, and equals L*deltaI. Separate external ESR/DCR resistors retain their own heat receipts. Flying/output/clamp capacitors are independent fields. This report does not infer dielectric/conductor temperatures, manufacturer ripple-current ratings or transformer winding charge from a generic capacitor formula.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,kind,initial_state,final_state,min_state,max_state,initial_J,final_J,rms_pin_A,terminal_J,series_heat_J,method_defect_J,closure_J,integrated_rate,state_integral_residual\n");
            foreach(var p in Reservoirs)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),p.Kind,N(p.InitialState),N(p.FinalState),N(p.MinimumState),N(p.MaximumState),N(p.InitialEnergy),N(p.FinalEnergy),N(p.RmsTerminalCurrent),N(p.TerminalWork),N(p.SeriesHeat),N(p.MethodDefect),N(p.EnergyClosure),N(p.IntegratedRate),N(p.StateIntegralResidual)));
            return text.ToString();
        }
    }
}
