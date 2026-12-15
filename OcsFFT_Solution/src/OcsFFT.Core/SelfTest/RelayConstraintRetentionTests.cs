using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class RelayConstraintRetentionTests
    {
        public static void Run()
        {
            FractionalTurns();
            ZeroTurns();
            EqualGapTravel();
            ReversedGapTravel();
            EqualTransfer();
            ReversedTransfer();
            LeakageSeparation();
            TemperatureResistance();
            UnknownParameter();
            InvalidIdentity();
            UnsupportedPosition();
            EndpointPositions();
            LinkageValidation();
            SpringEnergyValidation();
            ParameterSupportAtEndpoints();
            ParameterSupportIsolation();
            ExportSequenceIsolation();
            ConstructorRecovery();
            CopyCannotBypassConstraints();
            ImmutableEvidence();
        }
        private static ParameterSpec[] Values() => RelayConstruction.Educational().Parameters.ToArray();
        private static ParameterSpec[] Change(string key,double value)
        {
            return Values().Select(p=>p.Name==key?ParameterSpec.Exact(p.Name,p.Unit,value,Evidence):p).ToArray();
        }
        private static void FractionalTurns()
        {
            Reject(()=>Relay(Change("turns",700.5)),"bounded snapshot repair cannot permit fractional physical coil turns");
            Check(Relay(Change("turns",701)).Value("turns")==701,"integer turn update remains valid");
        }
        private static void ZeroTurns()
        {
            Reject(()=>Relay(Change("turns",0)),"zero physical turns refused by existing law");
            Reject(()=>Relay(Change("turns",100001)),"turns above declared law support refused");
        }
        private static void EqualGapTravel()
        {
            var p=RelayConstruction.Educational();
            Reject(()=>Relay(Change("travel",p.Value("restGap"))),"zero remaining hard-stop gap refused");
            Check(p.Value("restGap")>p.Value("travel"),"source relay retains positive hard-stop gap");
        }
        private static void ReversedGapTravel()
        {
            Reject(()=>Relay(Change("travel",.001)),"travel crossing declared rest gap refused");
            Check(Relay().Value("travel")==.00045,"refusal cannot rescale representative travel");
        }
        private static void EqualTransfer()
        {
            var p=Relay();
            Reject(()=>Relay(Change("releaseFraction",p.Value("pickupFraction"))),"zero relay transfer hysteresis refused");
            Check(p.Value("releaseFraction")<p.Value("pickupFraction"),"source transfer thresholds retained");
        }
        private static void ReversedTransfer()
        {
            Reject(()=>Relay(Change("releaseFraction",.9)),"release above pickup refused");
            Reject(()=>Relay(Change("pickupFraction",.2)),"pickup below existing release refused");
        }
        private static void LeakageSeparation()
        {
            var values=Change("closedOhms",2000);
            values=values.Select(p=>p.Name=="openOhms"?ParameterSpec.Exact(p.Name,p.Unit,1e6,Evidence):p).ToArray();
            Reject(()=>Relay(values),"open/closed relay contact resistances must stay at least three decades apart");
            Check(Relay().Value("openOhms")>=1000*Relay().Value("closedOhms"),"valid relay leakage separation preserved");
        }
        private static void TemperatureResistance()
        {
            var values=Change("copperAlpha",.01);
            values=values.Select(p=>p.Name=="coilCelsius"?ParameterSpec.Exact(p.Name,p.Unit,-80,Evidence):p).ToArray();
            Reject(()=>Relay(values),"temperature-adjusted nonpositive coil resistance refused");
            Check(Relay().CoilOhms>0,"valid relay imposed-temperature coil resistance positive");
        }
        private static void UnknownParameter()
        {
            var p=Relay();
            Reject(()=>p.Parameter("TURNs"),"relay parameter lookup ordinal");
            Reject(()=>p.Value("invented"),"relay unknown scalar lookup refused");
            Check(p.Value("turns")==700,"unknown lookup cannot alter valid key");
        }
        private static void InvalidIdentity()
        {
            Reject(()=>new RelayConstruction(null,Values()),"null relay construction identity refused");
            Reject(()=>new RelayConstruction(" ",Values()),"blank relay construction identity refused");
            Reject(()=>new RelayConstruction(new string('r',101),Values()),"oversized relay identity refused");
        }
        private static void UnsupportedPosition()
        {
            var p=Relay();
            Reject(()=>p.RequirePosition(-double.Epsilon),"negative subnormal armature position refused");
            Reject(()=>p.RequirePosition(p.Value("travel")+.000001),"position beyond hard stop refused");
            Reject(()=>p.RequirePosition(double.NaN),"NaN armature position refused");
            Reject(()=>p.RequirePosition(double.PositiveInfinity),"infinite armature position refused");
        }
        private static void EndpointPositions()
        {
            var p=Relay();
            p.RequirePosition(0);
            p.RequirePosition(p.Value("travel"));
            Check(p.Inductance(0)>0,"rest inductance finite positive");
            Check(p.Inductance(p.Value("travel"))>p.Inductance(0),"closing gap increases existing reluctance-law inductance");
            Check(p.Value("restGap")-p.Value("travel")>0,"hard-stop validation cannot eliminate residual gap");
        }
        private static void LinkageValidation()
        {
            var p=Relay();
            Reject(()=>p.Current(double.NaN,0),"NaN relay linkage refused before current query");
            Reject(()=>p.Force(double.PositiveInfinity),"infinite relay linkage refused before force query");
            Near(p.Current(0,0),0,"zero linkage yields zero coil current");
            Near(p.Force(0),0,"zero linkage yields zero magnetic force");
        }
        private static void SpringEnergyValidation()
        {
            var p=Relay();
            Reject(()=>p.SpringPotential(-.001),"spring energy cannot use position outside unilateral support");
            Near(p.SpringPotential(0),0,"spring potential reference explicit at rest");
            Check(p.SpringPotential(p.Value("travel"))>0,"positive preload/stiffness stores spring energy at closed stop");
        }
        private static void ParameterSupportAtEndpoints()
        {
            var values=Values();
            values[0]=Support(values[0],700,700);
            var p=Relay(values);
            CheckSupport(p.Parameter("turns"),700,700,"relay singleton coefficient support inclusive");
            Check(p.Parameter("turns").Validity.Contains(700),"retained singleton contains actual turns");
            Check(!p.Parameter("turns").Validity.Contains(701),"retained singleton excludes other turn count");
        }
        private static void ParameterSupportIsolation()
        {
            var values=Values();
            values[0]=Support(values[0],600,800);
            var p=Relay(values);
            var read=p.Parameter("turns");
            read.Validity=new ValidityRange("replacement","unit",700,700);
            CheckSupport(p.Parameter("turns"),600,800,"relay exported support assignment cannot replace retained support");
            CheckSupport(values[0],600,800,"relay exported support assignment cannot replace caller support");
        }
        private static void ExportSequenceIsolation()
        {
            var p=Relay();
            var first=p.Parameters.ToArray();
            var second=p.Parameters.ToArray();
            Check(first.Length==second.Length,"repeated relay export complete");
            Check(!ReferenceEquals(first[0],second[0]),"relay exports do not alias mutable scalar metadata");
            first[0].Validity=new ValidityRange("other","other",null,null);
            Check(second[0].Validity==null,"first export annotation cannot alter second export");
            Check(p.Parameter("turns").Validity==null,"first export annotation cannot alter retained relay");
        }
        private static void ConstructorRecovery()
        {
            Reject(()=>Relay(Change("turns",700.5)),"invalid intermediate turns refused");
            var p=Relay();
            Check(p.Value("turns")==700,"valid relay remains available after bad construction");
            Check(p.Value("releaseFraction")==.3,"failed turns cannot change unrelated transfer fraction");
            Check(p.Value("coilResistance")==180,"failed turns cannot change independent coil DCR");
        }
        private static void CopyCannotBypassConstraints()
        {
            var p=Relay();
            var values=p.Parameters.ToArray();
            values=values.Select(x=>x.Name=="travel"?ParameterSpec.Exact(x.Name,x.Unit,.001,Evidence):x.Clone()).ToArray();
            Reject(()=>Relay(values),"domain Clone does not bypass cross-coefficient relay validation");
            Check(p.Value("travel")==.00045,"rejected cloned inventory cannot change source hard-stop travel");
        }
        private static void ImmutableEvidence()
        {
            var p=Relay();
            var row=p.Parameter("turns");
            Check(row.Provenance.Source==SourceKind.UserDefined,"representative relay source stays assumed");
            Check(row.Provenance.Reference.Contains("no manufacturer relay calibration"),"relay source retains calibration limitation");
            Check(row.Provenance.Reference.Contains("switching rating"),"relay source retains switching qualification limitation");
        }
    }
}
