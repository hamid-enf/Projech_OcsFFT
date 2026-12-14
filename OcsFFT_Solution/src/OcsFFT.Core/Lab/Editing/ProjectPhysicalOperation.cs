using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class ProjectPhysicalControl
    {
        public string Key { get; }
        public string Label { get; }
        public string Unit { get; }
        public string Meaning { get; }
        public ProjectPhysicalControl(string key,string label,string unit,string meaning)
        {
            Key=key;
            Label=label;
            Unit=unit;
            Meaning=meaning;
        }
    }
    public static class ProjectPhysicalOperation
    {
        public static IReadOnlyList<ProjectPhysicalControl> Controls(ProjectPhysicalPart part)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            var c=part.Construction();
            var result=new List<ProjectPhysicalControl>();
            if(c.Primitive==AssemblyPrimitive.VoltageDriver)
                result.Add(new ProjectPhysicalControl("drive","Source terminal EMF","V","Finite output resistance remains separately retained; this does not impose an ideal node voltage."));
            if(c.Analog?.Potentiometer!=null)
                result.Add(new ProjectPhysicalControl("position","Mechanical wiper fraction","1","Static actuator position in [0,1]; track taper and finite contact resistance remain unchanged. Never edits a digital register."));
            if(c.Instrumented?.Connector!=null)
                result.Add(new ProjectPhysicalControl("drive","Connector insertion depth","m","Actual prescribed mating coordinate; independent contact engagement/hysteresis still determines each electrical path."));
            if(c.Instrumented?.Temperature!=null)
                result.Add(new ProjectPhysicalControl("environment","Sensor ambient temperature","K","Ambient boundary, not forced sensor state; self-heating and thermal lag remain active."));
            if(c.Instrumented?.Photodiode!=null)
                result.Add(new ProjectPhysicalControl("drive","Incident optical power","W","External optical boundary; bias, dark current and response state remain solved."));
            if(c.Instrumented?.Hall!=null)
                result.Add(new ProjectPhysicalControl("drive","Applied magnetic flux density","T","External field, not a fabricated voltage source replacing Hall supply/input/output behavior."));
            if(c.Instrumented?.Regulator!=null||c.Instrumented?.Buck!=null||c.Instrumented?.Connector!=null||c.Coupled?.Relay!=null||c.Coupled?.Fuse!=null||c.Analog?.Lamp!=null)
                result.Add(new ProjectPhysicalControl("environment","Ambient temperature","K","Thermal boundary only; temperature, dissipation and protective transitions remain model states."));
            return result.AsReadOnly();
        }
        private static AssemblyComponent Require(LabProject project,ComponentInstanceId id)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            return project.PhysicalParts.Require(id).Construction();
        }
        private static LabProject Replace(LabProject project,ComponentInstanceId id,AssemblyComponent construction)
        {
            var old=project.PhysicalParts.Require(id);
            return ProjectPhysicalEdits.Replace(project,id,old.WithConstruction(construction));
        }
        private static AssemblyComponent Boundary(AssemblyComponent c,AssemblyDrive drive,AssemblyDrive environment)
        {
            return new AssemblyComponent(c.Id,c.Primitive,c.Value,c.SeriesOhms,c.Length,c.Width,c.Height,c.Instrumented,c.Coupled,
                drive,environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence,c.Analog);
        }
        public static LabProject SetConstant(LabProject project,ComponentInstanceId id,string key,double value)
        {
            var c=Require(project,id);
            var control=Controls(project.PhysicalParts.Require(id)).SingleOrDefault(p=>p.Key==key)
                ??throw new ArgumentException("Selected physical construction exposes no such external control: "+key);
            if(!double.IsFinite(value)) throw new ArgumentException("Finite physical control value required.");
            if(key=="position")
            {
                var a=c.Analog;
                var next=new AssemblyAnalogConstruction(a.Family,a.Package,potentiometer:a.Potentiometer.At(value),potentiometerBody:a.PotentiometerBody);
                return Replace(project,id,new AssemblyComponent(c.Id,null,null,c.SeriesOhms,c.Length,c.Width,c.Height,null,null,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence,next));
            }
            var drive=AssemblyDrive.Constant(value);
            ValidateBoundary(c,control,drive);
            return Replace(project,id,Boundary(c,key=="drive"?drive:c.Drive,key=="environment"?drive:c.Environment));
        }
        public static LabProject SetBoundary(LabProject project,ComponentInstanceId id,string key,AssemblyDrive value)
        {
            if(value==null) throw new ArgumentNullException(nameof(value));
            var c=Require(project,id);
            var control=Controls(project.PhysicalParts.Require(id)).SingleOrDefault(p=>p.Key==key)
                ??throw new ArgumentException("This construction has no externally prescribed boundary with this key.");
            if(key!="drive"&&key!="environment") throw new ArgumentException("Mechanical wiper positions are static retained geometry, not a sampled external-state replacement.");
            ValidateBoundary(c,control,value);
            return Replace(project,id,Boundary(c,key=="drive"?value:c.Drive,key=="environment"?value:c.Environment));
        }
        private static void ValidateBoundary(AssemblyComponent c,ProjectPhysicalControl control,AssemblyDrive drive)
        {
            var values=drive.Timeline==null?new[] {drive.Before,drive.During}:new[] {drive.Timeline.Initial}.Concat(drive.Timeline.Edges.Select(e=>e.ValueAfter));
            foreach(double value in values)
            {
                if(control.Unit=="K"&&value<=0) throw new ArgumentException("Absolute thermal boundary must be above zero kelvin.");
                if(c.Primitive==AssemblyPrimitive.VoltageDriver&&Math.Abs(value)>c.Value.Typ) throw new ArgumentException("Source schedule exceeds its retained declared voltage support.");
                if(c.Instrumented?.Connector!=null&&control.Key=="drive")
                    InstrumentedInputs.Range(value,0,c.Instrumented.Model["fullEngagement"],"Physical mating coordinate");
                if(c.Instrumented?.Photodiode!=null&&control.Key=="drive") c.Instrumented.Photodiode.PhotoTarget(value);
                if(c.Instrumented?.Temperature!=null&&control.Key=="environment")
                    InstrumentedInputs.Range(value,c.Instrumented.Model["minimumKelvin"],c.Instrumented.Model["maximumKelvin"],"Retained sensor thermal boundary");
                if(c.Instrumented?.Connector!=null&&control.Key=="environment")
                    InstrumentedInputs.Range(value,c.Instrumented.Model["minimumKelvin"],c.Instrumented.Model["maximumKelvin"],"Retained connector thermal boundary");
            }
            if(c.Instrumented?.Connector!=null&&drive.Timeline!=null&&control.Key=="drive")
                throw new ArgumentException("Discontinuous connector teleportation is refused; prescribe a finite mating/withdrawal ramp.");
            if(c.Instrumented?.Connector!=null&&control.Key=="drive"&&drive.Before!=drive.During&&drive.RampSeconds<=0)
                throw new ArgumentException("Connector mating motion requires a finite ramp; no contact is moved instantaneously through another body.");
        }
        public static LabProject SetSwitchPlan(LabProject project,ComponentInstanceId id,IEnumerable<SwitchActuationCommand> commands)
        {
            var c=Require(project,id);
            var a=c.Analog;
            var s=a?.Switch??throw new ArgumentException("Actual retained mechanical switch required; relay coils and semiconductor gates must be wired electrically.");
            var plan=new SwitchActuationPlan(s.Assembly.Electrical,s.Assembly.Bounce,commands);
            var document=new SwitchExperimentDocument(s.Assembly,plan,s.Settings);
            var replacement=new AssemblyAnalogConstruction(a.Family,a.Package,contactSwitch:document);
            return Replace(project,id,new AssemblyComponent(c.Id,null,null,c.SeriesOhms,c.Length,c.Width,c.Height,null,null,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence,replacement));
        }
        public static LabProject ReverseWinding(LabProject project,ComponentInstanceId id,int winding)
        {
            var c=Require(project,id);
            var transformer=c.Analog?.Transformer??throw new ArgumentException("A retained transformer winding is required; no package-based electrical conversion performed.");
            if(winding<0||winding>=transformer.WindingCount) throw new ArgumentOutOfRangeException(nameof(winding));
            string first="W"+(winding+1)+"D",second="W"+(winding+1)+"E";
            var a=PinId.Of(id,first);
            var b=PinId.Of(id,second);
            var left=project.Graph.NetOf(a);
            var right=project.Graph.NetOf(b);
            if(left.IsEmpty||right.IsEmpty) throw new ArgumentException("Both actual winding ends must be wired before reversing their external connections.");
            return ProjectPhysicalHarness.Apply(project,new[] {
                new ProjectPhysicalConnection(a,right),new ProjectPhysicalConnection(b,left)
            });
        }
        public static LabProject Coefficient(LabProject project,ComponentInstanceId id,string key,double value,string attribution)
        {
            if(!double.IsFinite(value)||string.IsNullOrWhiteSpace(attribution)||attribution.Length>1500) throw new ArgumentException("Finite attributed explicit coefficient required.");
            var c=Require(project,id);
            var evidence=new Provenance(SourceKind.UserDefined,attribution);
            AssemblyAnalogConstruction analog=c.Analog;
            InstrumentedExperiment instrumented=c.Instrumented;
            CoupledFamilyExperiment coupled=c.Coupled;
            ParameterSpec primitive=c.Value;
            double series=c.SeriesOhms;
            if(c.Primitive.HasValue)
            {
                if(key=="value") primitive=ParameterSpec.Exact(c.Value.Name,c.Value.Unit,value,evidence);
                else if(key=="seriesOhms") series=value;
                else throw new ArgumentException("Primitive coefficient is value or seriesOhms; its package never supplies a resistance.");
            }
            else if(instrumented!=null)
            {
                var model=ReplaceInput(instrumented.Model.Export(),key,value,evidence);
                instrumented=new InstrumentedExperiment(instrumented.Id,instrumented.Family,model,instrumented.Fixture.Export(),instrumented.Package,instrumented.Connector?.Paths);
            }
            else if(coupled!=null)
                coupled=new CoupledFamilyExperiment(coupled.Id,coupled.Family,ReplaceInput(coupled.ModelInputs,key,value,evidence),coupled.FixtureInputs,coupled.Package,coupled.Dielectrics,coupled.RelayContacts);
            else if(analog.Semiconductor!=null)
            {
                var d=analog.Semiconductor;
                analog=AssemblyAnalogConstruction.FromDevice(new DeviceExperiment(d.Model.With(key,value,evidence),d.Package,d.Fixture));
            }
            else if(analog.GeneralIc!=null) analog=new AssemblyAnalogConstruction(analog.Family,analog.Package,generalIc:analog.GeneralIc.With(key,value,evidence));
            else if(analog.LinearPass!=null) analog=new AssemblyAnalogConstruction(analog.Family,analog.Package,linearPass:analog.LinearPass.With(key,value,evidence));
            else if(analog.Instrumentation!=null) analog=new AssemblyAnalogConstruction(analog.Family,analog.Package,instrumentation:analog.Instrumentation.With(key,value,evidence));
            else if(analog.Transformer!=null) analog=AssemblyAnalogConstruction.FromTransformer(analog.Transformer.With(key,value,evidence));
            else if(analog.Potentiometer!=null)
                analog=new AssemblyAnalogConstruction(analog.Family,analog.Package,potentiometer:analog.Potentiometer.With(key,value,evidence),potentiometerBody:analog.PotentiometerBody);
            else throw new ArgumentException("This construction must be replaced through its complete strict record to preserve coupled coefficient constraints.");
            return Replace(project,id,new AssemblyComponent(c.Id,c.Primitive,primitive,series,c.Length,c.Width,c.Height,instrumented,coupled,c.Drive,c.Environment,c.Pose,c.Terminals,c.BodyMaterial,c.LeadMaterial,c.BodyEvidence,analog));
        }
        private static IEnumerable<ParameterSpec> ReplaceInput(IEnumerable<ParameterSpec> source,string key,double value,Provenance evidence)
        {
            var list=source.ToArray();
            if(!list.Any(p=>p.Name==key)) throw new ArgumentException("Unknown exact retained coefficient key: "+key);
            return list.Select(p=>p.Name==key?ParameterSpec.Exact(p.Name,p.Unit,value,evidence):p).ToArray();
        }
        public static string Coefficients(ProjectPhysicalPart part)
        {
            var c=part.Construction();
            IEnumerable<ParameterSpec> inputs=Array.Empty<ParameterSpec>();
            if(c.Instrumented!=null) inputs=c.Instrumented.Model.Export();
            else if(c.Coupled!=null) inputs=c.Coupled.ModelInputs;
            else if(c.Primitive.HasValue) inputs=new[] {c.Value};
            else if(c.Analog?.GeneralIc!=null) inputs=c.Analog.GeneralIc.Inputs.Export();
            else if(c.Analog?.LinearPass!=null) inputs=c.Analog.LinearPass.Inputs.Export();
            else if(c.Analog?.Instrumentation!=null) inputs=c.Analog.Instrumentation.Inputs.Export();
            var text=new StringBuilder("Exact retained editable coefficients (no inferred manufacturer limits):\n");
            foreach(var p in inputs) text.Append(p.Name).Append(" = ").Append(p.Typ.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').Append(p.Unit).Append(" | ").AppendLine(p.Provenance.Reference);
            if(c.Analog!=null) text.AppendLine("Analog coupled records expose their exact coefficient inventories in the complete construction editor. Unsupported one-coefficient edits are refused rather than flattening the record.");
            return text.ToString();
        }
        public static string Describe(ProjectPhysicalPart part)
        {
            var c=part.Construction();
            var text=new StringBuilder();
            text.AppendLine(part.Name+" | "+part.Family);
            foreach(var item in Controls(part)) text.Append(item.Key).Append(" [").Append(item.Unit).Append("]: ").Append(item.Label).Append(" — ").AppendLine(item.Meaning);
            if(c.Analog?.Switch!=null) text.AppendLine("Actuation commands operate actual mechanical contact plans with retained bounce/transfer rules; they do not force ideal electrical closure.");
            if(c.Analog?.Transformer!=null) text.AppendLine("Winding reversal swaps actual main-graph dot/end connections, not a display sign or preset step-up/down label.");
            if(c.Analog?.DigitalPot!=null) text.AppendLine("Digital wiper is clocked from actual CS/SCLK/SDI circuit voltages; mechanical position override is deliberately unavailable.");
            if(c.Analog?.Semiconductor!=null) text.AppendLine("Gate/base drive must be wired to actual terminals; no hidden on/off control bypasses the retained semiconductor dynamics.");
            if(c.Coupled?.Relay!=null) text.AppendLine("Relay armature follows retained coil/mechanical states; it cannot be operated by a fabricated ideal contact button.");
            text.AppendLine(Coefficients(part));
            return text.ToString();
        }
    }
}
