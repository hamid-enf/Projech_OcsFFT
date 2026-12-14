using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalPassiveReceipt
    {
        public string Component { get; }
        public AssemblyPrimitive Kind { get; }
        public double TerminalWork { get; }
        public double Heat { get; }
        public double FieldIncrement { get; }
        public double MethodDefect { get; }
        public double Charge { get; }
        public double MaximumLawResidual { get; }
        public double Closure => TerminalWork-Heat-FieldIncrement-MethodDefect;
        internal FunctionalPassiveReceipt(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            Component=part.Id;
            Kind=part.Primitive??throw new ArgumentException("Actual primitive required.");
            if(Kind!=AssemblyPrimitive.Resistor&&Kind!=AssemblyPrimitive.Capacitor)
                throw new ArgumentException("This functional passive adapter supports only explicit R and C; no invented omitted field energy.");
            double work=0,heat=0,field=0,defect=0,charge=0,residual=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                var prior=run.Samples[index-1];
                double dt=sample.Seconds-prior.Seconds;
                double voltage=sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
                double old=prior.NodeVolts[part.Node("P")]-prior.NodeVolts[part.Node("N")];
                double amps=sample.TerminalCurrents[part.Id+":P"];
                work+=dt*voltage*amps;
                charge+=dt*amps;
                double expected;
                if(Kind==AssemblyPrimitive.Resistor)
                {
                    expected=voltage/part.Value.Typ;
                    heat+=dt*voltage*expected;
                }
                else
                {
                    expected=part.Value.Typ*(voltage-old)/dt;
                    field+=.5*part.Value.Typ*(voltage*voltage-old*old);
                    defect+=.5*part.Value.Typ*(voltage-old)*(voltage-old);
                }
                residual=Math.Max(residual,Math.Abs(amps-expected));
            }
            TerminalWork=work;
            Heat=heat;
            FieldIncrement=field;
            MethodDefect=defect;
            Charge=charge;
            MaximumLawResidual=residual;
        }
    }
    public sealed class FunctionalSourceReceipt
    {
        public string Component { get; }
        public double EmfExport { get; }
        public double TerminalExport { get; }
        public double ResistorHeat { get; }
        public double AbsorptionSeconds { get; }
        public double MaximumLawResidual { get; }
        public double Closure => EmfExport-TerminalExport-ResistorHeat;
        internal FunctionalSourceReceipt(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            Component=part.Id;
            double emfWork=0,terminal=0,heat=0,absorption=0,residual=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                var prior=run.Samples[index-1];
                double dt=sample.Seconds-prior.Seconds;
                double emf=part.Drive.At((sample.Seconds+prior.Seconds)*.5);
                double voltage=sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
                double into=sample.TerminalCurrents[part.Id+":P"];
                double expected=(voltage-emf)/part.SeriesOhms;
                emfWork-=dt*emf*into;
                terminal-=dt*voltage*into;
                heat+=dt*into*into*part.SeriesOhms;
                if(voltage*into>0) absorption+=dt;
                residual=Math.Max(residual,Math.Abs(into-expected));
            }
            EmfExport=emfWork;
            TerminalExport=terminal;
            ResistorHeat=heat;
            AbsorptionSeconds=absorption;
            MaximumLawResidual=residual;
        }
    }
    public sealed class FunctionalUnitReceipt
    {
        public string Component { get; }
        public string Law { get; }
        public double TerminalWork { get; }
        public double MaximumPinCurrentSum { get; }
        public double? ReconstructedClosure { get; }
        public double? MaximumPinResidual { get; }
        public int AcceptedIntervals { get; }
        internal FunctionalUnitReceipt(PhysicalAssemblyRun run,AssemblyComponent part,int first,int last)
        {
            Component=part.Id;
            Law=part.Analog?.GeneralIc?.Function.ToString()??part.Analog?.Family.ToString()??"Unsupported";
            double work=0,sum=0,closure=0,pinResidual=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                double dt=sample.Seconds-run.Samples[index-1].Seconds;
                double amps=0;
                foreach(string pin in part.PinIds)
                {
                    double current=sample.TerminalCurrents[part.Id+":"+pin];
                    work+=dt*sample.NodeVolts[part.Node(pin)]*current;
                    amps+=current;
                }
                sum=Math.Max(sum,Math.Abs(amps));
                if(part.Analog?.GeneralIc!=null)
                {
                    var receipt=new GeneralIcInterval(run,part.Id,index);
                    closure+=receipt.CombinedClosure;
                    pinResidual=Math.Max(pinResidual,receipt.MaximumPinReconstructionResidual);
                }
            }
            TerminalWork=work;
            MaximumPinCurrentSum=sum;
            AcceptedIntervals=last-first;
            if(part.Analog?.GeneralIc!=null)
            {
                ReconstructedClosure=closure;
                MaximumPinResidual=pinResidual;
            }
        }
    }
    public sealed class FunctionalCircuitReceipts
    {
        public double Start { get; }
        public double End { get; }
        public double MaximumNodeResidual { get; }
        public double TerminalWorkSum { get; }
        public IReadOnlyList<FunctionalPassiveReceipt> Passives { get; }
        public IReadOnlyList<FunctionalSourceReceipt> Sources { get; }
        public IReadOnlyList<FunctionalUnitReceipt> Units { get; }
        public FunctionalCircuitReceipts(PhysicalAssemblyRun run,int first,int last)
        {
            if(run==null||first<0||last<=first||last>=run.Samples.Count)
                throw new ArgumentException("Actual increasing retained endpoint indices required; no invented window-boundary states.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            var passives=new List<FunctionalPassiveReceipt>();
            var sources=new List<FunctionalSourceReceipt>();
            var units=new List<FunctionalUnitReceipt>();
            foreach(var part in run.Document.Components)
            {
                if(part.Primitive==AssemblyPrimitive.VoltageDriver) sources.Add(new FunctionalSourceReceipt(run,part,first,last));
                else if(part.Primitive.HasValue) passives.Add(new FunctionalPassiveReceipt(run,part,first,last));
                else if(part.Analog?.GeneralIc!=null||part.Analog?.Amplifier!=null||part.Analog?.LinearPass!=null)
                    units.Add(new FunctionalUnitReceipt(run,part,first,last));
                else throw new ArgumentException("No complete functional receipt adapter for actual component "+part.Id);
            }
            double maximum=0,total=0;
            for(int index=first+1;index<=last;index++)
            {
                var sample=run.Samples[index];
                double dt=sample.Seconds-run.Samples[index-1].Seconds;
                var nodeCurrents=run.Document.Nodes.ToDictionary(n=>n.Id,n=>0.0,StringComparer.Ordinal);
                foreach(var part in run.Document.Components)
                    foreach(string pin in part.PinIds)
                    {
                        double amps=sample.TerminalCurrents[part.Id+":"+pin];
                        nodeCurrents[part.Node(pin)]+=amps;
                        total+=dt*sample.NodeVolts[part.Node(pin)]*amps;
                    }
                maximum=Math.Max(maximum,nodeCurrents.Values.Max(Math.Abs));
            }
            MaximumNodeResidual=maximum;
            TerminalWorkSum=total;
            Passives=passives.AsReadOnly();
            Sources=sources.AsReadOnly();
            Units=units.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual functional circuit R/C/source/unit interval receipts\n");
            text.AppendLine("Accepted endpoint window "+N(Start)+" to "+N(End)+" s; maximum all-node KCL residual = "+N(MaximumNodeResidual)+" A");
            text.AppendLine("All-pin terminal work sum = "+N(TerminalWorkSum)+" J (network incidence check, not model-level conservation certification)");
            foreach(var p in Passives)
                text.AppendLine(p.Component+" | "+p.Kind+" | terminal "+N(p.TerminalWork)+" J | heat "+N(p.Heat)+" J | field increment "+N(p.FieldIncrement)+" J | BE defect "+N(p.MethodDefect)+" J | closure "+N(p.Closure)+" J | law residual "+N(p.MaximumLawResidual)+" A");
            foreach(var s in Sources)
                text.AppendLine(s.Component+" | EMF export "+N(s.EmfExport)+" J | terminal export "+N(s.TerminalExport)+" J | internal heat "+N(s.ResistorHeat)+" J | closure "+N(s.Closure)+" J | absorption "+N(s.AbsorptionSeconds)+" s | law residual "+N(s.MaximumLawResidual)+" A");
            foreach(var u in Units)
                text.AppendLine(u.Component+" | "+u.Law+" | terminal "+N(u.TerminalWork)+" J | pin-current sum "+N(u.MaximumPinCurrentSum)+" A | reconstructed combined closure "+(u.ReconstructedClosure.HasValue?N(u.ReconstructedClosure.Value)+" J":"Unavailable: no general-IC energy adapter; inspect family-specific report"));
            text.AppendLine("All energy/current evidence comes from accepted intervals, never initialization. Signed source absorption is allowed by a finite Thevenin source; this is not proof that a real bench supply can sink power. Op-amp macro signal-state energy and missing thermal behavior are not fabricated from an equivalent capacitor. Unsupported component families are refused.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,kind,terminal_work_J,heat_J,field_increment_J,BE_defect_J,closure_J,current_law_residual_A,emf_export_J,absorption_s\n");
            foreach(var p in Passives)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),p.Kind.ToString(),N(p.TerminalWork),N(p.Heat),N(p.FieldIncrement),N(p.MethodDefect),N(p.Closure),N(p.MaximumLawResidual),"",""));
            foreach(var s in Sources)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(s.Component),"finite-source",N(-s.TerminalExport),N(s.ResistorHeat),"","",N(s.Closure),N(s.MaximumLawResidual),N(s.EmfExport),N(s.AbsorptionSeconds)));
            foreach(var u in Units)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(u.Component),InstrumentationComplexSystem.Quote(u.Law),N(u.TerminalWork),"","","",u.ReconstructedClosure.HasValue?N(u.ReconstructedClosure.Value):"",u.MaximumPinResidual.HasValue?N(u.MaximumPinResidual.Value):"","",""));
            return text.ToString();
        }
    }
}
