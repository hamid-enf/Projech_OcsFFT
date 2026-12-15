using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class AssemblyAnalogEdits
    {
        public static PhysicalAssemblyDocument Replace(PhysicalAssemblyDocument document,string component,AssemblyAnalogConstruction replacement)
        {
            if(document==null||replacement==null) throw new ArgumentNullException();
            var selected=document.Components.SingleOrDefault(p=>p.Id==component)??throw new ArgumentException("Unknown stable component identity.");
            if(selected.Analog==null) throw new ArgumentException("Selected part has no analog construction; no automatic family conversion performed.");
            replacement.Package.RequirePins(selected.PinIds);
            var edited=new AssemblyComponent(selected.Id,null,null,selected.SeriesOhms,selected.Length,selected.Width,selected.Height,null,null,
                selected.Drive,selected.Environment,selected.Pose,selected.Terminals,selected.BodyMaterial,selected.LeadMaterial,selected.BodyEvidence,replacement);
            return new PhysicalAssemblyDocument(document.Id,document.Step,document.Duration,document.Nodes,document.Components.Select(p=>p.Id==component?edited:p));
        }
        public static PhysicalAssemblyDocument SetPotPosition(PhysicalAssemblyDocument document,string component,double fraction)
        {
            var p=Require(document,component);
            var a=p.Analog;
            if(a.Potentiometer==null) throw new ArgumentException("This edit is only for the manual actuator, never a digital wiper register.");
            var replacement=new AssemblyAnalogConstruction(a.Family,a.Package,potentiometer:a.Potentiometer.At(fraction),potentiometerBody:a.PotentiometerBody);
            return Replace(document,component,replacement);
        }
        public static PhysicalAssemblyDocument SetDrive(PhysicalAssemblyDocument document,string component,AssemblyDrive drive,bool environment)
        {
            if(drive==null) throw new ArgumentNullException(nameof(drive));
            var p=document?.Components.SingleOrDefault(p=>p.Id==component)??throw new ArgumentException("Unknown component.");
            var edited=new AssemblyComponent(p.Id,p.Primitive,p.Value,p.SeriesOhms,p.Length,p.Width,p.Height,p.Instrumented,p.Coupled,
                environment?p.Drive:drive,environment?drive:p.Environment,p.Pose,p.Terminals,p.BodyMaterial,p.LeadMaterial,p.BodyEvidence,p.Analog);
            return new PhysicalAssemblyDocument(document.Id,document.Step,document.Duration,document.Nodes,document.Components.Select(p=>p.Id==component?edited:p));
        }
        public static PhysicalAssemblyDocument SetTiming(PhysicalAssemblyDocument document,double step,double duration)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            return new PhysicalAssemblyDocument(document.Id,step,duration,document.Nodes,document.Components);
        }
        public static PhysicalAssemblyDocument ReverseWinding(PhysicalAssemblyDocument document,string component,int winding)
        {
            var p=Require(document,component);
            var m=p.Analog.Transformer??throw new ArgumentException("Transformer construction required.");
            if(winding<0||winding>=m.WindingCount) throw new ArgumentOutOfRangeException(nameof(winding));
            string dot="W"+(winding+1)+"D",end="W"+(winding+1)+"E";
            var links=p.Terminals.ToDictionary(t=>t.Key,t=>t.Value,StringComparer.Ordinal);
            (links[dot],links[end])=(links[end],links[dot]);
            var edited=new AssemblyComponent(p.Id,null,null,p.SeriesOhms,p.Length,p.Width,p.Height,null,null,p.Drive,p.Environment,p.Pose,links,p.BodyMaterial,p.LeadMaterial,p.BodyEvidence,p.Analog);
            return new PhysicalAssemblyDocument(document.Id,document.Step,document.Duration,document.Nodes,document.Components.Select(c=>c.Id==component?edited:c));
        }
        public static PhysicalAssemblyDocument SetModelCoefficient(PhysicalAssemblyDocument document,string component,string key,double value,Provenance source)
        {
            var p=Require(document,component);
            var a=p.Analog;
            AssemblyAnalogConstruction replacement;
            if(a.Semiconductor!=null)
            {
                var d=a.Semiconductor;
                replacement=AssemblyAnalogConstruction.FromDevice(new Semiconductors.DeviceExperiment(d.Model.With(key,value,source),d.Package,d.Fixture));
            }
            else if(a.Electrostatic!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,electrostatic:a.Electrostatic.With(key,value,source));
            else if(a.Piezoelectric!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,piezoelectric:a.Piezoelectric.With(key,value,source));
            else if(a.ElectrochemicalCell!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,electrochemicalCell:a.ElectrochemicalCell.With(key,value,source));
            else if(a.Photovoltaic!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,photovoltaic:a.Photovoltaic.With(key,value,source));
            else if(a.ShuntReference!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,shuntReference:a.ShuntReference.With(key,value,source));
            else if(a.MovingCoil!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,movingCoil:a.MovingCoil.With(key,value,source));
            else if(a.Thermoelectric!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,thermoelectric:a.Thermoelectric.With(key,value,source));
            else if(a.WeightedDac!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,weightedDac:a.WeightedDac.With(key,value,source));
            else if(a.TrackHold!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,trackHold:a.TrackHold.With(key,value,source));
            else if(a.Multiplexer!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,multiplexer:a.Multiplexer.With(key,value,source));
            else if(a.OpticalCoupler!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,opticalCoupler:a.OpticalCoupler.With(key,value,source));
            else if(a.DifferentialLink!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,differentialLink:a.DifferentialLink.With(key,value,source));
            else if(a.ChargePump!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,chargePump:a.ChargePump.With(key,value,source));
            else if(a.GeneralIc!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,generalIc:a.GeneralIc.With(key,value,source));
            else if(a.LinearPass!=null) replacement=new AssemblyAnalogConstruction(a.Family,a.Package,linearPass:a.LinearPass.With(key,value,source));
            else if(a.Instrumentation!=null)
                replacement=new AssemblyAnalogConstruction(a.Family,a.Package,instrumentation:a.Instrumentation.With(key,value,source));
            else if(a.Transformer!=null) replacement=AssemblyAnalogConstruction.FromTransformer(a.Transformer.With(key,value,source));
            else if(a.Potentiometer!=null)
                replacement=new AssemblyAnalogConstruction(a.Family,a.Package,potentiometer:a.Potentiometer.With(key,value,source),potentiometerBody:a.PotentiometerBody);
            else throw new ArgumentException("This construction uses an atomic retained record; edit its full strict model JSON instead.");
            return Replace(document,component,replacement);
        }
        public static PhysicalAssemblyDocument Duplicate(PhysicalAssemblyDocument document,string component,string newId,AssemblyPose pose,IEnumerable<KeyValuePair<string,string>> terminals)
        {
            var p=Require(document,component);
            var copy=new AssemblyComponent(newId,null,null,p.SeriesOhms,p.Length,p.Width,p.Height,null,null,p.Drive,p.Environment,pose,terminals,p.BodyMaterial,p.LeadMaterial,p.BodyEvidence,p.Analog);
            return PhysicalAssemblyEdits.Add(document,copy,Array.Empty<AssemblyNode>());
        }
        private static AssemblyComponent Require(PhysicalAssemblyDocument document,string component)
        {
            var p=document?.Components.SingleOrDefault(p=>p.Id==component)??throw new ArgumentException("Unknown stable component identity.");
            if(p.Analog==null) throw new ArgumentException("Actual retained analog construction required; no primitive equivalent substituted.");
            return p;
        }
    }
}
