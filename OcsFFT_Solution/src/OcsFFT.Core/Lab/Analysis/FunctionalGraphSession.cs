using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalGraphSession
    {
        private readonly List<PhysicalAssemblyDocument> _undo=new List<PhysicalAssemblyDocument>();
        private readonly List<PhysicalAssemblyDocument> _redo=new List<PhysicalAssemblyDocument>();
        public PhysicalAssemblyDocument Current { get; private set; }
        public int Revision { get; private set; }
        public bool CanUndo => _undo.Count>0;
        public bool CanRedo => _redo.Count>0;
        public FunctionalGraphSession(PhysicalAssemblyDocument initial)
        {
            Current=initial??throw new ArgumentNullException(nameof(initial));
        }
        public void Adopt(PhysicalAssemblyDocument next)
        {
            if(next==null) throw new ArgumentNullException(nameof(next));
            _undo.Add(Current);
            if(_undo.Count>32) _undo.RemoveAt(0);
            _redo.Clear();
            Current=next;
            Revision++;
        }
        public void Undo()
        {
            if(!CanUndo) throw new ArgumentException("No prior accepted graph edit.");
            _redo.Add(Current);
            Current=_undo[_undo.Count-1];
            _undo.RemoveAt(_undo.Count-1);
            Revision++;
        }
        public void Redo()
        {
            if(!CanRedo) throw new ArgumentException("No pending graph redo.");
            _undo.Add(Current);
            Current=_redo[_redo.Count-1];
            _redo.RemoveAt(_redo.Count-1);
            Revision++;
        }
        private AssemblyComponent Require(string id)
        {
            return Current.Components.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Existing actual component identity required.");
        }
        private static Provenance Evidence(string attribution)
        {
            if(string.IsNullOrWhiteSpace(attribution)||attribution.Length>3000)
                throw new ArgumentException("Bounded explicit attribution for changed educational construction required.");
            return new Provenance(SourceKind.UserDefined,attribution);
        }
        private void Replace(AssemblyComponent before,AssemblyComponent after)
        {
            Adopt(new PhysicalAssemblyDocument(Current.Id,Current.Step,Current.Duration,Current.Nodes,
                Current.Components.Select(p=>ReferenceEquals(p,before)?after:p)));
        }
        private static AssemblyComponent Copy(AssemblyComponent p,ParameterSpec value=null,AssemblyDrive drive=null,AssemblyDrive environment=null,
            double? series=null,AssemblyAnalogConstruction analog=null)
        {
            return new AssemblyComponent(p.Id,p.Primitive,value??p.Value,series??p.SeriesOhms,p.Length,p.Width,p.Height,
                p.Instrumented,p.Coupled,drive??p.Drive,environment??p.Environment,p.Pose,p.Terminals,
                p.BodyMaterial,p.LeadMaterial,p.BodyEvidence,analog??p.Analog,p.Infrastructure);
        }
        public void Passive(string id,double selected,string attribution)
        {
            var part=Require(id);
            if(part.Primitive!=AssemblyPrimitive.Resistor&&part.Primitive!=AssemblyPrimitive.Capacitor&&part.Primitive!=AssemblyPrimitive.Inductor)
                throw new ArgumentException("Explicit external R/C/L component required; source support is not a passive value.");
            var value=ParameterSpec.Exact(part.Value.Name,part.Value.Unit,selected,Evidence(attribution));
            Replace(part,Copy(part,value:value));
        }
        public void Source(string id,double initial,IEnumerable<AssemblyDriveEdge> edges,double internalOhms,string attribution)
        {
            var part=Require(id);
            if(part.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Actual finite voltage driver required.");
            var timeline=new AssemblyDriveTimeline(initial,edges,Evidence(attribution));
            if(timeline.MaximumAbsoluteValue>part.Value.Typ)
                throw new ArgumentException("Changed source levels exceed independently declared source voltage support.");
            if(timeline.Edges.Any(e=>e.Seconds>Current.Duration))
                throw new ArgumentException("All edited explicit source edges must lie in retained experiment duration.");
            Replace(part,Copy(part,drive:new AssemblyDrive(timeline),series:internalOhms));
        }
        public void ConstantSource(string id,double volts,double internalOhms,string attribution)
        {
            var part=Require(id);
            if(part.Primitive!=AssemblyPrimitive.VoltageDriver||!double.IsFinite(volts)||Math.Abs(volts)>part.Value.Typ)
                throw new ArgumentException("Actual source and bounded signed EMF required.");
            var evidence=Evidence(attribution);
            var drive=new AssemblyDrive(volts,volts,0,Current.Duration,evidence);
            Replace(part,Copy(part,drive:drive,series:internalOhms));
        }
        public void Ambient(string id,double kelvin,string attribution)
        {
            var part=Require(id);
            if(part.Analog?.Electrostatic!=null) part.Analog.Electrostatic.RequireAmbient(kelvin);
            else if(part.Analog?.Piezoelectric!=null) part.Analog.Piezoelectric.RequireAmbient(kelvin);
            else if(part.Analog?.ElectrochemicalCell!=null) part.Analog.ElectrochemicalCell.RequireAmbient(kelvin);
            else if(part.Analog?.Photovoltaic!=null) part.Analog.Photovoltaic.RequireAmbient(kelvin);
            else if(part.Analog?.ShuntReference!=null) part.Analog.ShuntReference.RequireAmbient(kelvin);
            else if(part.Analog?.MovingCoil!=null) part.Analog.MovingCoil.RequireAmbient(kelvin);
            else if(part.Analog?.Thermoelectric!=null) part.Analog.Thermoelectric.RequireAmbient(kelvin);
            else if(part.Analog?.WeightedDac!=null) part.Analog.WeightedDac.RequireKelvin(kelvin);
            else if(part.Analog?.TrackHold!=null) part.Analog.TrackHold.RequireKelvin(kelvin);
            else if(part.Analog?.Multiplexer!=null) part.Analog.Multiplexer.RequireKelvin(kelvin);
            else if(part.Analog?.OpticalCoupler!=null) part.Analog.OpticalCoupler.RequireKelvin(kelvin);
            else if(part.Analog?.DifferentialLink!=null) part.Analog.DifferentialLink.RequireKelvin(kelvin);
            else if(part.Analog?.ChargePump!=null) part.Analog.ChargePump.RequireKelvin(kelvin);
            else if(part.Analog?.GeneralIc!=null) part.Analog.GeneralIc.RequireKelvin(kelvin);
            else if(part.Analog?.LinearPass!=null) part.Analog.LinearPass.RequireKelvin(kelvin);
            else throw new ArgumentException("Actual modeled junction/ambient path required; op-amp thermal behavior is not fabricated.");
            var drive=new AssemblyDrive(kelvin,kelvin,0,Current.Duration,Evidence(attribution));
            Replace(part,Copy(part,environment:drive));
        }
        public void GeneralCoefficient(string id,string key,double value,string attribution)
        {
            var part=Require(id);
            var original=part.Analog?.GeneralIc??throw new ArgumentException("Actual finite-pin general IC required.");
            var model=original.With(key,value,Evidence(attribution));
            var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,part.Analog.Package,generalIc:model);
            Replace(part,Copy(part,analog:analog));
        }
        public void PassCoefficient(string id,string key,double value,string attribution)
        {
            var part=Require(id);
            var original=part.Analog?.LinearPass??throw new ArgumentException("Actual independently signed pass/reference model required.");
            var model=original.With(key,value,Evidence(attribution));
            var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.LinearPassRegulator,part.Analog.Package,linearPass:model);
            Replace(part,Copy(part,analog:analog));
        }
        public static IReadOnlyDictionary<string,double> AmplifierCoefficients(OperationalAmplifierModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(new Dictionary<string,double>(StringComparer.Ordinal) {
                {"dcGain",model.DcOpenLoopGain},
                {"poleHz",model.DominantPoleHz},
                {"slewVoltsPerSecond",model.SlewVoltsPerSecond},
                {"outputOhms",model.OutputOhms},
                {"outputLimitAmps",model.OutputLimitAmps},
                {"differentialOhms",model.InputDifferentialOhms},
                {"offsetVolts",model.InputOffsetVolts},
                {"quiescentAmps",model.QuiescentAmps},
                {"minimumSupplyVolts",model.MinimumSupplyVolts},
                {"maximumSupplyVolts",model.MaximumSupplyVolts},
                {"outputHeadroomVolts",model.OutputHeadroomVolts},
                {"inputHeadroomVolts",model.InputHeadroomVolts}
            });
        }
        public void AmplifierCoefficient(string id,string key,double selected,string attribution)
        {
            var part=Require(id);
            var original=part.Analog?.Amplifier??throw new ArgumentException("Actual independent amplifier construction required.");
            var coefficients=AmplifierCoefficients(original).ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
            if(!coefficients.ContainsKey(key)||!double.IsFinite(selected))
                throw new ArgumentException("Known finite independently editable amplifier coefficient required.");
            Evidence(attribution);
            coefficients[key]=selected;
            var model=new OperationalAmplifierModel(original.Id,
                coefficients["dcGain"],coefficients["poleHz"],coefficients["slewVoltsPerSecond"],
                coefficients["outputOhms"],coefficients["outputLimitAmps"],coefficients["differentialOhms"],
                coefficients["offsetVolts"],coefficients["quiescentAmps"],coefficients["minimumSupplyVolts"],
                coefficients["maximumSupplyVolts"],coefficients["outputHeadroomVolts"],coefficients["inputHeadroomVolts"],
                Evidence(attribution+"; independent amplifier macro snapshot retaining unchanged assumed coefficients, not individual manufacturer calibration"));
            var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.OperationalAmplifier,part.Analog.Package,amplifier:model);
            Replace(part,Copy(part,analog:analog));
        }
        public void PinGeometry(string id,string pin,IsolatedPackagePoint anchor,IsolatedPackagePoint end,double radius,string attribution)
        {
            var part=Require(id);
            var original=part.Analog??throw new ArgumentException("Actual independently constructed analog package required.");
            var package=original.Package;
            if(!package.Pins.Any(p=>p.Id==pin)) throw new ArgumentException("Existing named physical terminal required; pin inventory cannot change through geometry editing.");
            if(Math.Abs(anchor.X)>package.Length*.5+radius||Math.Abs(anchor.Y)>package.Width*.5+radius||Math.Abs(anchor.Z)>package.Height*.5+radius)
                throw new ArgumentException("Exposed lead anchor must remain on or inside the independently retained body envelope; edit the package body separately rather than placing a hidden remote anchor.");
            var lead=new AssemblyAnalogPin(pin,anchor,end,radius);
            var next=new AssemblyAnalogEnvelope(package.Id,package.Length,package.Width,package.Height,package.BodyMaterial,package.LeadMaterial,
                Evidence(attribution),package.Pins.Select(p=>p.Id==pin?lead:p));
            AssemblyAnalogConstruction construction;
            if(original.Electrostatic!=null) construction=new AssemblyAnalogConstruction(original.Family,next,electrostatic:original.Electrostatic);
            else if(original.Piezoelectric!=null) construction=new AssemblyAnalogConstruction(original.Family,next,piezoelectric:original.Piezoelectric);
            else if(original.ElectrochemicalCell!=null) construction=new AssemblyAnalogConstruction(original.Family,next,electrochemicalCell:original.ElectrochemicalCell);
            else if(original.Photovoltaic!=null) construction=new AssemblyAnalogConstruction(original.Family,next,photovoltaic:original.Photovoltaic);
            else if(original.ShuntReference!=null) construction=new AssemblyAnalogConstruction(original.Family,next,shuntReference:original.ShuntReference);
            else if(original.MovingCoil!=null) construction=new AssemblyAnalogConstruction(original.Family,next,movingCoil:original.MovingCoil);
            else if(original.Thermoelectric!=null) construction=new AssemblyAnalogConstruction(original.Family,next,thermoelectric:original.Thermoelectric);
            else if(original.WeightedDac!=null) construction=new AssemblyAnalogConstruction(original.Family,next,weightedDac:original.WeightedDac);
            else if(original.TrackHold!=null) construction=new AssemblyAnalogConstruction(original.Family,next,trackHold:original.TrackHold);
            else if(original.Multiplexer!=null) construction=new AssemblyAnalogConstruction(original.Family,next,multiplexer:original.Multiplexer);
            else if(original.OpticalCoupler!=null) construction=new AssemblyAnalogConstruction(original.Family,next,opticalCoupler:original.OpticalCoupler);
            else if(original.DifferentialLink!=null) construction=new AssemblyAnalogConstruction(original.Family,next,differentialLink:original.DifferentialLink);
            else if(original.ChargePump!=null) construction=new AssemblyAnalogConstruction(original.Family,next,chargePump:original.ChargePump);
            else if(original.GeneralIc!=null) construction=new AssemblyAnalogConstruction(original.Family,next,generalIc:original.GeneralIc);
            else if(original.Amplifier!=null) construction=new AssemblyAnalogConstruction(original.Family,next,amplifier:original.Amplifier);
            else if(original.LinearPass!=null) construction=new AssemblyAnalogConstruction(original.Family,next,linearPass:original.LinearPass);
            else throw new ArgumentException("This independent lead editor supports general IC, autonomous pump, op-amp and linear pass bodies only.");
            Replace(part,Copy(part,analog:construction));
        }
        public void Move(string id,double x,double y,double z,double degrees)
        {
            Adopt(PhysicalAssemblyEdits.Move(Current,id,new AssemblyPose(x,y,z,degrees)));
        }
        public void Rewire(string id,string pin,string node)
        {
            Adopt(PhysicalAssemblyEdits.Rewire(Current,id,pin,node));
        }
        public void Split(string id,string pin,string node,double initial)
        {
            Adopt(PhysicalAssemblyEdits.SplitTerminal(Current,id,pin,node,initial));
        }
        public void Initial(string node,double volts)
        {
            Adopt(PhysicalAssemblyEdits.SetInitial(Current,node,volts));
        }
        private static bool ExcludedBoundary(AssemblyDrive drive,double duration)
        {
            if(drive.Timeline!=null) return drive.Timeline.Edges.Any(e=>e.Seconds>duration);
            if(drive.Before==drive.During) return false;
            return drive.On>duration||drive.Off+drive.RampSeconds>duration;
        }
        public void TimeGrid(double step,double duration)
        {
            foreach(var part in Current.Components)
            {
                if(ExcludedBoundary(part.Drive,duration))
                    throw new ArgumentException("Shortening duration would discard declared explicit source edges; edit those first.");
                if(ExcludedBoundary(part.Environment,duration))
                    throw new ArgumentException("Shortening duration would discard actual prescribed environment edges; edit those first.");
                if(part.Analog?.GeneralIc!=null&&step>part.Analog.GeneralIc.V("maximumStep"))
                    throw new ArgumentException("Requested common step exceeds an actual installed general IC support coefficient.");
            }
            var next=new PhysicalAssemblyDocument(Current.Id,step,duration,Current.Nodes,Current.Components);
            AssemblyAnalogStates.RequireDocument(next);
            Adopt(next);
        }
    }
}
