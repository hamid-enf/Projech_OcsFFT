using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class BrushMotorBody
    {
        public InstrumentedInputs Inputs { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("diameter","m",.005,.15,.024,"Independent explanatory fixed cylindrical housing outside diameter"),
            Rule("length","m",.005,.15,.03,"Fixed housing axial length about Z"),
            Rule("wall","m",.0001,.01,.001,"Independent fixed housing wall thickness"),
            Rule("rotorRadius","m",.001,.06,.007,"Explanatory moving rotor radius, not an inertia/flux calculation"),
            Rule("rotorLength","m",.003,.12,.020,"Moving rotor axial length"),
            Rule("shaftRadius","m",.0002,.01,.0015,"Moving shaft radius"),
            Rule("shaftReach","m",.002,.05,.01,"Exposed shaft reach beyond fixed housing top"),
            Rule("leadLength","m",.002,.03,.006,"Fixed electrical terminal exposed length below housing"),
            Rule("leadRadius","m",.00005,.002,.0003,"Fixed electrical terminal radius"),
            Rule("loadRadius","m",.002,.07,.009,"Separate attached load display disk radius, not a measured inertia"),
            Rule("loadThickness","m",.0005,.02,.002,"Attached rotating load display disk thickness"),
            Rule("commutatorBars","1",3,24,6,"Explanatory integer commutator segment count; does not introduce an electrical ripple model"),
            Rule("coilGroups","1",3,24,6,"Visible rotating coil group count; not a turn-count calibration"),
            Rule("magnetThickness","m",.0002,.02,.002,"Fixed opposing magnet radial thickness"),
            Rule("airGap","m",.0001,.01,.001,"Visible noncontact separation; no field solver or clearance certificate")
        });
        public BrushMotorBody(string id,IEnumerable<ParameterSpec> values)
        {
            Inputs=new InstrumentedInputs(id,Rules,values);
            foreach(var value in Inputs.Export()) BrushMotorModel.RequireExact(value);
            foreach(string key in new[] {"commutatorBars","coilGroups"})
                if(V(key)!=Math.Truncate(V(key))) throw new ArgumentException("Integral actual explanatory motor body inventory required.");
            if(V("rotorRadius")+V("airGap")+V("magnetThickness")+V("wall")>=V("diameter")*.5)
                throw new ArgumentException("Independent rotor, air gap, magnets and wall must fit the retained housing radius.");
            if(V("rotorLength")>=V("length")-2*V("wall")||V("shaftRadius")>=V("rotorRadius"))
                throw new ArgumentException("Rotor/shaft must fit actual retained housing dimensions.");
            if(V("leadRadius")*4>=V("diameter")*.4)
                throw new ArgumentException("Fixed motor terminals must remain physically distinct.");
        }
        public double V(string key) => Inputs[key];
        public double EnvelopeHeight => V("length")+2*Math.Max(V("leadLength"),V("shaftReach")+V("loadThickness"));
        public double EnvelopeWidth => Math.Max(V("diameter"),2*V("loadRadius"));
        public AssemblyAnalogEnvelope Envelope()
        {
            double x=V("diameter")*.2,z=-V("length")*.5;
            var pins=new[] {
                new AssemblyAnalogPin("M+",new IsolatedPackagePoint(-x,0,z),new IsolatedPackagePoint(-x,0,z-V("leadLength")),V("leadRadius")),
                new AssemblyAnalogPin("M-",new IsolatedPackagePoint(x,0,z),new IsolatedPackagePoint(x,0,z-V("leadLength")),V("leadRadius"))
            };
            var evidence=new Provenance(SourceKind.UserDefined,"Independent educational fixed motor housing/leads and separately moving shaft/rotor/load disk geometry; no manufacturer package/CAD or material calibration");
            return new AssemblyAnalogEnvelope(Inputs.Id,EnvelopeWidth,EnvelopeWidth,EnvelopeHeight,
                "Assumed fixed metal housing, insulating brush carrier and stationary magnets","Assumed fixed copper-alloy M+/M- leads",evidence,pins);
        }
        public BrushMotorBody With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent motor body coefficient required.");
            BrushMotorModel.RequireUser(evidence);
            return new BrushMotorBody(Inputs.Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p));
        }
        public static BrushMotorBody Educational()
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit independent educational motor geometry; mass/inertia/flux/resistance are NOT inferred from these assumed dimensions or materials");
            return new BrushMotorBody("motor.explanatory.fixed-moving-body",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)));
        }
    }
    public sealed class BrushMotorConstruction
    {
        public BrushMotorModel Model { get; }
        public BrushMotorBody Body { get; }
        public BrushMotorConstruction(BrushMotorModel model,BrushMotorBody body)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            Body=body??throw new ArgumentNullException(nameof(body));
        }
        public AssemblyAnalogConstruction Analog()
        {
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.BrushMotor,Body.Envelope(),motor:this);
        }
        public void RequireEnvelope(AssemblyAnalogEnvelope actual)
        {
            var expected=Body.Envelope();
            bool Close(double a,double b) => Math.Abs(a-b)<=1e-12;
            bool Point(IsolatedPackagePoint a,IsolatedPackagePoint b) => Close(a.X,b.X)&&Close(a.Y,b.Y)&&Close(a.Z,b.Z);
            if(!Close(actual.Length,expected.Length)||!Close(actual.Width,expected.Width)||!Close(actual.Height,expected.Height))
                throw new ArgumentException("Retained motor package envelope differs from actual fixed/moving body construction.");
            actual.RequirePins(BrushMotorModel.Pins);
            foreach(var pin in expected.Pins)
            {
                var real=actual.Pins.Single(p=>p.Id==pin.Id);
                if(!Point(real.Anchor,pin.Anchor)||!Point(real.End,pin.End)||!Close(real.Radius,pin.Radius))
                    throw new ArgumentException("Fixed motor terminal attachment differs from actual retained motor body.");
            }
        }
        public static BrushMotorConstruction Educational() => new BrushMotorConstruction(BrushMotorModel.Educational(),BrushMotorBody.Educational());
    }
}
