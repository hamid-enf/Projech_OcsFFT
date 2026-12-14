using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class BrushMotorEdits
    {
        public static PhysicalAssemblyDocument Replace(PhysicalAssemblyDocument document,string id,BrushMotorConstruction construction,AssemblyDrive torque=null,AssemblyDrive environment=null)
        {
            if(document==null||construction==null) throw new ArgumentNullException();
            var part=document.Components.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Actual motor component required.");
            if(part.Analog?.Motor==null) throw new ArgumentException("An unrelated part cannot be replaced by a motor using this editor.");
            var analog=construction.Analog();
            var shaft=torque??part.Drive;
            var ambient=environment??part.Environment;
            RequireProgram(shaft,-construction.Model.Load.V("maximumTorque"),construction.Model.Load.V("maximumTorque"),document.Duration,"shaft torque");
            RequireProgram(ambient,construction.Model.V("minimumKelvin"),construction.Model.V("maximumKelvin"),document.Duration,"motor environment");
            if(document.Step>construction.Model.V("maximumStep")) throw new ArgumentException("Replacement motor maximum step is below retained common graph step; edit the graph time grid explicitly first.");
            var changed=new AssemblyComponent(part.Id,null,null,part.SeriesOhms,part.Length,part.Width,part.Height,null,null,shaft,ambient,part.Pose,part.Terminals,
                part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,analog);
            return new PhysicalAssemblyDocument(document.Id,document.Step,document.Duration,document.Nodes,document.Components.Select(p=>ReferenceEquals(p,part)?changed:p));
        }
        private static void RequireProgram(AssemblyDrive drive,double low,double high,double duration,string kind)
        {
            if(drive==null) throw new ArgumentNullException(nameof(drive));
            foreach(double value in new[] {drive.Before,drive.During}) InstrumentedInputs.Range(value,low,high,"Actual "+kind+" source support");
            if(drive.Timeline!=null)
                foreach(var edge in drive.Timeline.Edges)
                {
                    InstrumentedInputs.Range(edge.ValueAfter,low,high,"Actual "+kind+" timeline support");
                    if(edge.Seconds>duration) throw new ArgumentException("Explicit "+kind+" boundary lies outside retained duration.");
                }
        }
        public static PhysicalAssemblyDocument MotorCoefficient(PhysicalAssemblyDocument document,string id,string key,double value,Provenance evidence)
        {
            var original=Require(document,id);
            return Replace(document,id,new BrushMotorConstruction(original.Model.With(key,value,evidence),original.Body));
        }
        public static PhysicalAssemblyDocument LoadCoefficient(PhysicalAssemblyDocument document,string id,string key,double value,Provenance evidence)
        {
            var original=Require(document,id);
            return Replace(document,id,new BrushMotorConstruction(original.Model.WithLoad(original.Model.Load.With(key,value,evidence)),original.Body));
        }
        public static PhysicalAssemblyDocument BodyCoefficient(PhysicalAssemblyDocument document,string id,string key,double value,Provenance evidence)
        {
            var original=Require(document,id);
            return Replace(document,id,new BrushMotorConstruction(original.Model,original.Body.With(key,value,evidence)));
        }
        private static BrushMotorConstruction Require(PhysicalAssemblyDocument document,string id)
        {
            return document?.Components.SingleOrDefault(p=>p.Id==id)?.Analog?.Motor??throw new ArgumentException("Existing actual motor construction required.");
        }
        public static PhysicalAssemblyDocument TorqueTimeline(PhysicalAssemblyDocument document,string id,double initial,IEnumerable<AssemblyDriveEdge> edges,Provenance evidence)
        {
            BrushMotorModel.RequireUser(evidence);
            var original=Require(document,id);
            return Replace(document,id,original,new AssemblyDrive(new AssemblyDriveTimeline(initial,edges,evidence)));
        }
        public static PhysicalAssemblyDocument ConstantTorque(PhysicalAssemblyDocument document,string id,double torque,Provenance evidence)
        {
            BrushMotorModel.RequireUser(evidence);
            return Replace(document,id,Require(document,id),new AssemblyDrive(torque,torque,0,document.Duration,evidence));
        }
    }
}
