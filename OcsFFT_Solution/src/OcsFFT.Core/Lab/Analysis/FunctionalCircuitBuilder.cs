using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal sealed class FunctionalCircuitBuilder
    {
        private readonly FunctionalCircuitDesign _design;
        private readonly List<AssemblyNode> _nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
        private readonly List<AssemblyComponent> _parts=new List<AssemblyComponent>();
        private readonly HashSet<string> _names=new HashSet<string>(StringComparer.Ordinal) {"0"};
        public FunctionalCircuitBuilder(FunctionalCircuitDesign design)
        {
            _design=design??throw new ArgumentNullException(nameof(design));
        }
        public void Node(string id,double initial=0)
        {
            if(!_names.Add(id)) throw new ArgumentException("Duplicate explicit functional graph node: "+id);
            _nodes.Add(new AssemblyNode(id,initial));
        }
        private void RequireNode(string id)
        {
            if(!_names.Contains(id)) throw new ArgumentException("No inferred hidden node: "+id);
        }
        public void Passive(string id,AssemblyPrimitive kind,string p,string n,string coefficient,double x,double y)
        {
            string unit=kind switch {
                AssemblyPrimitive.Resistor=>"ohm",
                AssemblyPrimitive.Capacitor=>"F",
                AssemblyPrimitive.Inductor=>"H",
                _=>throw new ArgumentException("Explicit passive construction required.")
            };
            AddPrimitive(id,kind,p,n,_design.Scalar(coefficient,"value",unit),x,y,.1,AssemblyDrive.Constant(0));
        }
        public void Resistor(string id,string p,string n,double ohms,double x,double y,string reason)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit external "+reason+"; not inferred from package or commercial PN");
            AddPrimitive(id,AssemblyPrimitive.Resistor,p,n,ParameterSpec.Exact("value","ohm",ohms,evidence),x,y,.1,AssemblyDrive.Constant(0));
        }
        private void AddPrimitive(string id,AssemblyPrimitive kind,string p,string n,ParameterSpec value,double x,double y,double series,AssemblyDrive drive)
        {
            RequireNode(p);
            RequireNode(n);
            _parts.Add(new AssemblyComponent(id,kind,value,series,.012,.005,.005,null,null,drive,
                AssemblyDrive.Constant(_design.V("initialKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
        }
        public void Source(string id,string node,double initial,AssemblyDrive drive,double x,double y,string impedance="sourceOhms")
        {
            Node(node,initial);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit bounded finite source support envelope for external functional circuit; not an ideal imposed pin voltage");
            AddPrimitive(id,AssemblyPrimitive.VoltageDriver,node,"0",ParameterSpec.Exact("value","V",100,evidence),x,y,_design.V(impedance),drive);
        }
        public void Constant(string node,double volts,double x,double y,string impedance="sourceOhms")
        {
            Source(node+"-source",node,volts,AssemblyDrive.Constant(volts),x,y,impedance);
        }
        public void Supply()
        {
            Constant("supply",_design.Supply,-.20,.14,"supplyOhms");
        }
        public void Signal(string node,double x,double y,double phase=0)
        {
            double low=_design.Supply*_design.V("signalLowFraction"),high=_design.Supply*_design.V("signalHighFraction");
            Source(node+"-source",node,low,FunctionalCircuitPrograms.Pulses(_design,low,high,phase),x,y);
        }
        public void Digital(string node,double x,double y,double phase=0,double duty=.5,int divide=1)
        {
            double high=_design.Supply*.9;
            Source(node+"-source",node,0,FunctionalCircuitPrograms.Pulses(_design,0,high,phase,duty,divide),x,y);
        }
        public void Reset(string node,double x,double y)
        {
            double high=_design.Supply*.9;
            var drive=new AssemblyDrive(high,0,_design.Duration*_design.V("resetFraction"),_design.Duration,
                new Provenance(SourceKind.UserDefined,"Explicit physical active-low reset source near end of retained experiment"));
            Source(node+"-source",node,high,drive,x,y);
        }
        public void Output(string node,double x,double y,double initial=0)
        {
            Node(node,initial);
            Load(node,x,y);
        }
        public void Load(string node,double x,double y)
        {
            Passive(node+"-load",AssemblyPrimitive.Resistor,node,"0","loadOhms",x,y);
            Passive(node+"-capacitor",AssemblyPrimitive.Capacitor,node,"0","outputFarads",x,y-.025);
        }
        public void General(string id,GeneralIcFunction function,double x,double y,Dictionary<string,string> links)
        {
            var original=GeneralIcModel.Educational(function);
            var values=original.Inputs.Export().Select(p=>p.Name switch {
                "maximumStep"=>_design.Scalar("maximumStep",p.Name,p.Unit),
                "delayRise"=>_design.Scalar("gateDelay",p.Name,p.Unit),
                "delayFall"=>_design.Scalar("gateDelay",p.Name,p.Unit),
                "initialKelvin"=>_design.Scalar("initialKelvin",p.Name,p.Unit),
                "pinCapacitance"=>_design.Scalar("pinFarads",p.Name,p.Unit),
                _=>p
            });
            var model=new GeneralIcModel(_design.Id+"."+id,function,values);
            var package=FunctionalCircuitPackages.TwoRow(_design,id,model.Pins);
            var construction=new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,package,generalIc:model);
            Analog(id,construction,x,y,links);
        }
        public void Analog(string id,AssemblyAnalogConstruction construction,double x,double y,Dictionary<string,string> links)
        {
            foreach(var node in links.Values) RequireNode(node);
            _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,null,AssemblyDrive.Constant(0),
                AssemblyDrive.Constant(_design.V("initialKelvin")),new AssemblyPose(x,y,0,0),links,analog:construction));
        }
        public PhysicalAssemblyDocument Finish()
        {
            return new PhysicalAssemblyDocument(_design.Id,_design.Step,_design.Duration,_nodes,_parts);
        }
    }
    public static class FunctionalCircuitPrograms
    {
        public static AssemblyDrive Pulses(FunctionalCircuitDesign design,double low,double high,double phase=0,double? duty=null,int divide=1)
        {
            if(design==null||!double.IsFinite(low)||!double.IsFinite(high)||!double.IsFinite(phase)||phase<0||phase>=1||divide<1||divide>16)
                throw new ArgumentException("Explicit bounded source levels, phase and period divider required.");
            double active=duty??design.V("signalDuty");
            if(!double.IsFinite(active)||active<=0||active>=1) throw new ArgumentException("Explicit nonzero on/off windows required.");
            double period=design.Period*divide;
            var edges=new List<AssemblyDriveEdge>();
            for(int cycle=0;cycle<=(int)design.V("signalCycles");cycle++)
            {
                double start=(cycle+phase)*period;
                double end=start+active*period;
                if(start>0&&start<=design.Duration) edges.Add(new AssemblyDriveEdge(start,high));
                if(end>0&&end<=design.Duration) edges.Add(new AssemblyDriveEdge(end,low));
            }
            if(edges.Count==0) throw new ArgumentException("Physical source program must contain at least one represented edge.");
            double initial=phase==0?high:low;
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit periodic external finite-source levels; source edge decisions are distinct from accepted output events");
            return new AssemblyDrive(new AssemblyDriveTimeline(initial,edges.OrderBy(e=>e.Seconds),evidence));
        }
        public static AssemblyDrive Triangle(FunctionalCircuitDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            int levels=(int)design.V("sweepSteps"),cycles=(int)design.V("signalCycles");
            double low=design.Supply*design.V("signalLowFraction"),high=design.Supply*design.V("signalHighFraction");
            var edges=new List<AssemblyDriveEdge>();
            for(int cycle=0;cycle<cycles;cycle++)
                for(int level=0;level<levels;level++)
                {
                    double time=(cycle+level/(double)levels)*design.Period;
                    if(time==0) continue;
                    double phase=level/(double)levels;
                    double fraction=phase<=.5?2*phase:2*(1-phase);
                    edges.Add(new AssemblyDriveEdge(time,low+(high-low)*fraction));
                }
            edges.Add(new AssemblyDriveEdge(design.Duration,low));
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit finite-source triangle staircase with inside/outside window dwell levels, not ideal instantaneous threshold or interpolation evidence");
            return new AssemblyDrive(new AssemblyDriveTimeline(low,edges,evidence));
        }
        public static AssemblyDrive StaircaseSine(FunctionalCircuitDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            int levels=(int)design.V("audioSteps"),cycles=(int)design.V("signalCycles");
            double centre=design.Supply*.5,amplitude=design.Supply*design.V("audioAmplitudeFraction");
            var edges=new List<AssemblyDriveEdge>();
            for(int cycle=0;cycle<cycles;cycle++)
                for(int level=0;level<levels;level++)
                {
                    double time=(cycle+level/(double)levels)*design.Period;
                    if(time==0) continue;
                    double value=centre+amplitude*Math.Sin(2*Math.PI*level/levels);
                    edges.Add(new AssemblyDriveEdge(time,value));
                }
            edges.Add(new AssemblyDriveEdge(design.Duration,centre));
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit retained sine staircase generator; no continuous-sine interpolation or anti-alias filtering is hidden");
            return new AssemblyDrive(new AssemblyDriveTimeline(centre,edges,evidence));
        }
    }
    public static class FunctionalCircuitPackages
    {
        public static AssemblyAnalogEnvelope TwoRow(FunctionalCircuitDesign design,string id,IEnumerable<string> terminalNames)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var names=terminalNames?.ToArray()??throw new ArgumentNullException(nameof(terminalNames));
            if(names.Length<2||names.Length>32||names.Distinct(StringComparer.Ordinal).Count()!=names.Length)
                throw new ArgumentException("Exact unique explanatory terminal inventory required.");
            double length=design.V("bodyLength"),width=design.V("bodyWidth"),height=design.V("bodyHeight");
            double radius=design.V("leadRadius"),reach=design.V("leadReach");
            int sideCount=(names.Length+1)/2;
            double pitch=length/(sideCount+1);
            if(pitch<=3*radius) throw new ArgumentException("Independent package lead pitch is smaller than retained physical lead thickness.");
            var pins=new List<AssemblyAnalogPin>();
            for(int index=0;index<names.Length;index++)
            {
                bool first=index<sideCount;
                int along=first?index:names.Length-1-index;
                double x=length*((along+1.0)/(sideCount+1)-.5);
                double side=first?-1:1;
                var anchor=new IsolatedPackagePoint(x,side*width*.5,-height*.15);
                var end=new IsolatedPackagePoint(x,side*(width*.5+reach),-height*.5);
                pins.Add(new AssemblyAnalogPin(names[index],anchor,end,radius));
            }
            var evidence=new Provenance(SourceKind.UserDefined,"Independent user-sized two-row explanatory macro body and ordered named terminals; NOT a commercial numbered DIP/SOIC pinout, CAD or family compatibility claim");
            return new AssemblyAnalogEnvelope(design.Id+"."+id+".body",length,width,height,
                "Assumed insulating molded body","Assumed copper-alloy exposed leads",evidence,pins);
        }
    }
}
