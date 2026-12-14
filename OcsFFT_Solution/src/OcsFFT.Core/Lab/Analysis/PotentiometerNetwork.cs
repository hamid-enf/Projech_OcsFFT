using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PotentiometerNetwork
    {
        public static ComponentInstanceId Id(ComponentInstanceId owner,string pair)
        {
            if(owner.IsEmpty||pair!="AW"&&pair!="WB"&&pair!="AB") throw new ArgumentException("Explicit potentiometer delta pair identity required.");
            return new ComponentInstanceId("$potentiometer."+owner.Value+"."+pair);
        }
        public static void Validate(ComponentInstance component,PartValue value)
        {
            if(component==null||!PotentiometerModel.Supports(component.Definition.Value)||value?.Potentiometer==null||component.Pins.Count!=3)
                throw new ArgumentException("Three-terminal physical potentiometer and retained model required.");
            var names=new[] {"A","W","B"};
            for(int i=0;i<3;i++) if(component.Pins[i].Name!=names[i]) throw new ArgumentException("Potentiometer pin order must remain A, W, B.");
            value.Potentiometer.RequirePrimary(value.Primary);
            PotentiometerPackage.ForDefinition(component.Definition.Value).RequireEnvelope(PartLibrary.Find(component.Definition)?.Footprint);
        }
        public static IReadOnlyList<LabElement> Create(ComponentInstanceId owner,PotentiometerModel model,NetId a,NetId w,NetId b)
        {
            if(owner.IsEmpty||model==null||a.IsEmpty||w.IsEmpty||b.IsEmpty) throw new ArgumentException("Explicit complete potentiometer terminals required; no reference or rheostat strap is inferred.");
            double upper=model.UpperOhms,lower=model.LowerOhms,contact=model.ContactOhms;
            var source=new Provenance(SourceKind.UserDefined,"Exact star-to-delta reduction of retained isothermal potentiometer "+model.Id+"; delta branch heat is not individual physical track-segment heat");
            var result=new List<LabElement>();
            Add(result,owner,"AW",a,w,upper+contact+upper*contact/lower,source);
            Add(result,owner,"WB",w,b,lower+contact+lower*contact/upper,source);
            Add(result,owner,"AB",a,b,upper+lower+upper*lower/contact,source);
            return result.AsReadOnly();
        }
        private static void Add(List<LabElement> elements,ComponentInstanceId owner,string pair,NetId a,NetId b,double ohms,Provenance source)
        {
            if(!double.IsFinite(ohms)||ohms<=0||ohms>1e24) throw new ArgumentException("Potentiometer reduced branch exceeds explicit numerical bounds.");
            elements.Add(new LabElement(Id(owner,pair),ElementKind.Resistor,a,b,ParameterSpec.Exact("R","ohm",ohms,source)));
        }
        internal static void Add(CircuitGraph graph,ValueMap values,ComponentInstance component,List<LabElement> elements,BuildReport report)
        {
            try
            {
                if(!values.TryGet(component.Id,out var value))
                {
                    value=PartLibrary.Find(component.Definition)?.NewValue();
                    report.Defaulted.Add(component.Id);
                }
                Validate(component,value);
                elements.AddRange(Create(component.Id,value.Potentiometer,graph.NetOf(PinId.Of(component.Id,"A")),graph.NetOf(PinId.Of(component.Id,"W")),graph.NetOf(PinId.Of(component.Id,"B"))));
            }
            catch(ArgumentException ex) { report.Skipped.Add(component.Id+" potentiometer refused atomically: "+ex.Message); }
        }
        public static PotentiometerOperatingPoint Inspect(ComponentInstanceId owner,PotentiometerModel model,NetId a,NetId w,NetId b,TransientResult accepted)
        {
            if(accepted?.Ok!=true||accepted.Time==null||accepted.Time.Length==0) throw new ArgumentException("Actual accepted potentiometer publication required.");
            var expected=Create(owner,model,a,w,b);
            var states=new List<TransientBranchState>();
            foreach(var branch in expected)
            {
                var matches=accepted.BranchStates.Where(s=>s.Owner==branch.Owner).ToList();
                if(matches.Count!=1) throw new ArgumentException("Missing or duplicate potentiometer delta branch publication.");
                var state=matches[0];
                if(state.Kind!=ElementKind.Resistor||state.TerminalA!=branch.NetA||state.TerminalB!=branch.NetB||!state.IsCurrentDetermined
                    ||state.PhysicalSeconds!=accepted.Time.Last()||Math.Abs(state.CurrentAtoBAmps-state.VoltageAminusB/branch.Primary.Typ)>1e-12+1e-8*Math.Abs(state.CurrentAtoBAmps))
                    throw new ArgumentException("Potentiometer publication differs from retained terminal/coefficient inventory.");
                states.Add(state);
            }
            if(Math.Abs(states[0].VoltageAminusB+states[1].VoltageAminusB-states[2].VoltageAminusB)>1e-10+1e-9*Math.Abs(states[2].VoltageAminusB))
                throw new ArgumentException("Potentiometer delta terminal voltages do not obey KVL.");
            var point=new PotentiometerOperatingPoint(model,states[2].VoltageAminusB,states[1].VoltageAminusB,0);
            double deltaWatts=states.Sum(s=>s.AbsorbedPowerWatts);
            if(Math.Abs(deltaWatts-point.TotalWatts)>1e-12+1e-8*point.TotalWatts) throw new ArgumentException("Reduced and physical potentiometer power do not agree.");
            return point;
        }
    }
    public sealed class PotentiometerOperatingPoint
    {
        public double TapVolts { get; }
        public double AAmps { get; }
        public double WAmps { get; }
        public double BAmps { get; }
        public double UpperTrackWatts { get; }
        public double LowerTrackWatts { get; }
        public double WiperWatts { get; }
        public double TotalWatts => UpperTrackWatts+LowerTrackWatts+WiperWatts;
        public double TerminalPowerWatts { get; }
        public double KclResidualAmps => AAmps+WAmps+BAmps;
        public double PowerResidualWatts => TerminalPowerWatts-TotalWatts;
        public double TrackUtilization { get; }
        public double WiperUtilization { get; }
        public double VoltageUtilization { get; }
        public bool WithinDeclaredBoundaries => TrackUtilization<=1&&WiperUtilization<=1&&VoltageUtilization<=1;
        public PotentiometerOperatingPoint(PotentiometerModel model,double aVolts,double wVolts,double bVolts)
        {
            if(model==null||new[] {aVolts,wVolts,bVolts}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e6)) throw new ArgumentException("Complete bounded potentiometer voltage vector required.");
            double gu=1/model.UpperOhms,gl=1/model.LowerOhms,gc=1/model.ContactOhms;
            TapVolts=(gu*aVolts+gl*bVolts+gc*wVolts)/(gu+gl+gc);
            AAmps=(aVolts-TapVolts)*gu;
            BAmps=(bVolts-TapVolts)*gl;
            WAmps=(wVolts-TapVolts)*gc;
            UpperTrackWatts=AAmps*AAmps*model.UpperOhms;
            LowerTrackWatts=BAmps*BAmps*model.LowerOhms;
            WiperWatts=WAmps*WAmps*model.ContactOhms;
            TerminalPowerWatts=aVolts*AAmps+wVolts*WAmps+bVolts*BAmps;
            TrackUtilization=(UpperTrackWatts+LowerTrackWatts)/model.Value("maximumTrackWatts");
            WiperUtilization=Math.Abs(WAmps)/model.Value("maximumWiperAmps");
            VoltageUtilization=Math.Max(Math.Abs(aVolts-bVolts),Math.Max(Math.Abs(aVolts-wVolts),Math.Abs(wVolts-bVolts)))/model.Value("maximumTerminalVolts");
            if(!double.IsFinite(TotalWatts)||Math.Abs(KclResidualAmps)>1e-12+1e-8*(Math.Abs(AAmps)+Math.Abs(WAmps)+Math.Abs(BAmps)))
                throw new ArgumentException("Potentiometer physical current balance overflow/residual.");
        }
        public string Describe()
        {
            return "Physical star reconstruction, arbitrary B=0 gauge: internal tap "+TapVolts+" V; entering A/W/B currents "+AAmps+", "+WAmps+", "+BAmps+
                " A; upper/lower/contact heat "+UpperTrackWatts+", "+LowerTrackWatts+", "+WiperWatts+" W; KCL residual "+KclResidualAmps+
                " A; power residual "+PowerResidualWatts+" W. Whole-track/wiper/voltage boundary utilizations "+TrackUtilization+", "+WiperUtilization+", "+VoltageUtilization+
                ". Within explicitly assumed boundaries: "+WithinDeclaredBoundaries+". This is not a local hot-spot or taper-dependent partial-track rating model.";
        }
    }
}
