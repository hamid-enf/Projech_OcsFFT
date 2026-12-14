using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageSourceWitness
    {
        public string Component { get; }
        public double MinimumIntoSourceAmps { get; }
        public double MaximumIntoSourceAmps { get; }
        public double RmsIntoSourceAmps { get; }
        public double EmfExportWork { get; }
        public double TerminalExportWork { get; }
        public double ResistanceHeatWork { get; }
        public double RegenerativeTerminalDuration { get; }
        public double MaximumLawResidualAmps { get; }
        public double WorkClosure => EmfExportWork-TerminalExportWork-ResistanceHeatWork;
        internal PowerStageSourceWitness(PhysicalAssemblyRun run,PowerStagePorts ports,AssemblyComponent part)
        {
            if(part.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Actual finite voltage driver required.");
            Component=part.Id;
            double min=double.PositiveInfinity,max=double.NegativeInfinity,emfWork=0,terminalWork=0,heat=0,squared=0,duration=0,regenerative=0,residual=0;
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            for(int index=1;index<run.Samples.Count;index++)
            {
                var before=run.Samples[index-1];
                var sample=run.Samples[index];
                if(before.Seconds<ports.WindowStart-tolerance||sample.Seconds>ports.WindowEnd+tolerance) continue;
                double dt=sample.Seconds-before.Seconds;
                double emf=part.Drive.At((sample.Seconds+before.Seconds)*.5);
                double volts=sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
                double amps=sample.TerminalCurrents[part.Id+":P"];
                double terminal=volts*amps;
                min=Math.Min(min,amps);
                max=Math.Max(max,amps);
                squared+=dt*amps*amps;
                duration+=dt;
                emfWork-=dt*emf*amps;
                terminalWork-=dt*terminal;
                heat+=dt*part.SeriesOhms*amps*amps;
                if(terminal>0) regenerative+=dt;
                residual=Math.Max(residual,Math.Abs(amps-(volts-emf)/part.SeriesOhms));
            }
            if(duration<=0) throw new ArgumentException("Actual finite source needs complete selected intervals.");
            MinimumIntoSourceAmps=min;
            MaximumIntoSourceAmps=max;
            RmsIntoSourceAmps=Math.Sqrt(squared/duration);
            EmfExportWork=emfWork;
            TerminalExportWork=terminalWork;
            ResistanceHeatWork=heat;
            RegenerativeTerminalDuration=regenerative;
            MaximumLawResidualAmps=residual;
        }
    }
    public sealed class PowerStageSourceReview
    {
        public IReadOnlyList<PowerStageSourceWitness> Sources { get; }
        public PowerStageSourceReview(PhysicalAssemblyRun run,PowerStagePorts ports)
        {
            if(run==null||ports==null) throw new ArgumentException("Actual stage and explicit accepted window required.");
            Sources=Array.AsReadOnly(run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver)
                .Select(p=>new PowerStageSourceWitness(run,ports,p)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual finite source / regeneration / source-resistor review\n");
            foreach(var p in Sources)
            {
                text.AppendLine(p.Component+": actual into-source current min/max/RMS="+N(p.MinimumIntoSourceAmps)+" / "+N(p.MaximumIntoSourceAmps)+" / "+N(p.RmsIntoSourceAmps)+" A");
                text.AppendLine("  EMF export / terminal export / resistor heat="+N(p.EmfExportWork)+" / "+N(p.TerminalExportWork)+" / "+N(p.ResistanceHeatWork)+" J; closure="+N(p.WorkClosure)+" J");
                text.AppendLine("  terminal absorption exposure="+N(p.RegenerativeTerminalDuration)+" s; independent Thevenin-law residual="+N(p.MaximumLawResidualAmps)+" A");
            }
            text.AppendLine("Positive pin current enters each source; export work is signed separately. A finite ideal-EMF Thevenin source can absorb regenerated energy. That mathematical boundary is NOT an actual bench supply with certified sinking capability, current limit, OVP, trip or battery state. All such equipment behavior must be represented independently rather than inferred from source resistance.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("source,min_into_A,max_into_A,rms_into_A,emf_export_J,terminal_export_J,resistor_heat_J,closure_J,terminal_absorption_s,thevenin_residual_A\n");
            foreach(var p in Sources)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),N(p.MinimumIntoSourceAmps),N(p.MaximumIntoSourceAmps),N(p.RmsIntoSourceAmps),N(p.EmfExportWork),N(p.TerminalExportWork),N(p.ResistanceHeatWork),N(p.WorkClosure),N(p.RegenerativeTerminalDuration),N(p.MaximumLawResidualAmps)));
            return text.ToString();
        }
    }
}
