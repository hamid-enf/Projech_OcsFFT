using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchScalarConstraintBoundaryTests
    {
        public static void Run()
        {
            ClosedLower();
            ClosedUpper();
            OpenLower();
            OpenUpper();
            ResistanceSeparation();
            NegativeDelays();
            OversizedDelays();
            ZeroDelays();
            TravelBounds();
            ForceBounds();
            AmbientBounds();
            EqualAmbient();
            PositiveAlpha();
            NegativeAlpha();
            NonpositiveLaw();
            FieldBounds();
            MagneticHysteresis();
            UnrelatedFieldMetadata();
            AmbientQuery();
            OpenQuery();
            ReferenceResistance();
            TemperatureEndpoints();
            UnknownEdit();
            UnsupportedEdit();
            EditIsolation();
        }
        private static void Bad(string key,double value,string name) => Reject(()=>Model().With(key,value,Evidence),name);
        private static void ClosedLower()
        {
            Bad("closedResistance",0,"closed contact cannot become ideal zero resistance");
            Check(Model().With("closedResistance",1e-6,Evidence)["closedResistance"].Typ==1e-6,"minimum finite contact resistance accepted");
        }
        private static void ClosedUpper()
        {
            Bad("closedResistance",1e6+1,"contact resistance beyond scalar support refused");
            var m=Model().With("openResistance",1e12,Evidence).With("closedResistance",1e6,Evidence);
            Check(m["closedResistance"].Typ==1e6,"maximum supported contact resistance accepted when leakage separates");
        }
        private static void OpenLower()
        {
            Bad("openResistance",0,"open contact cannot become ideal short");
            var m=Model().With("closedResistance",.001,Evidence).With("openResistance",1,Evidence);
            Check(m["openResistance"].Typ==1,"minimum open resistance accepted at required separation");
        }
        private static void OpenUpper()
        {
            Bad("openResistance",1e15+1,"open leakage resistance above support refused");
            Check(Model().With("openResistance",1e15,Evidence)["openResistance"].Typ==1e15,"maximum finite open resistance retained");
        }
        private static void ResistanceSeparation()
        {
            Bad("openResistance",49,"open resistance less than thousand times contact refused");
            Check(Model().With("openResistance",50,Evidence)["openResistance"].Typ==50,"exact thousand-fold separation inclusive");
        }
        private static void NegativeDelays()
        {
            foreach(string key in new[] {"operateDelay","releaseDelay","transferSeconds","bounceSeconds","motionSeconds"})
            {
                Bad(key,-.001,"negative delay/motion coefficient refused");
                Check(Model()[key].Typ>=0,"failed negative edit leaves source timing nonnegative");
            }
        }
        private static void OversizedDelays()
        {
            foreach(string key in new[] {"operateDelay","releaseDelay","transferSeconds","bounceSeconds","motionSeconds"})
            {
                Bad(key,60.001,"delay/motion coefficient beyond one-minute support refused");
                Check(Model().With(key,60,Evidence)[key].Typ==60,"maximum coefficient allowed independently of experiment horizon");
            }
        }
        private static void ZeroDelays()
        {
            var m=Model();
            foreach(string key in new[] {"operateDelay","releaseDelay","transferSeconds","bounceSeconds","motionSeconds"}) m=m.With(key,0,Evidence);
            Check(m["motionSeconds"].Typ==0,"zero kinematic duration explicitly supported");
            var p=Plan(m);
            Check(p.Edges.Count>0,"zero delays still retain actual commanded contact transitions");
            Check(p.Edges[0].Seconds==p.Commands[0].Seconds,"zero delays produce exact command-time edge");
        }
        private static void TravelBounds()
        {
            Bad("travelMetres",-.001,"negative kinematic travel refused");
            Bad("travelMetres",.2001,"travel above support refused");
            Check(Model().With("travelMetres",0,Evidence)["travelMetres"].Typ==0,"explicit zero travel coefficient retained");
        }
        private static void ForceBounds()
        {
            Bad("operatingForce",-1,"negative operating force refused");
            Bad("operatingForce",10001,"force beyond scalar support refused");
            Check(Model().With("operatingForce",0,Evidence)["operatingForce"].Typ==0,"zero prescribed operating force retained without invented mechanics");
        }
        private static void AmbientBounds()
        {
            Bad("minimumCelsius",-200.1,"ambient minimum below support refused");
            Bad("minimumCelsius",25.1,"ambient minimum above reference refused");
            Bad("maximumCelsius",24.9,"ambient maximum below reference refused");
            Bad("maximumCelsius",1000.1,"ambient maximum beyond support refused");
        }
        private static void EqualAmbient()
        {
            var m=Model().With("minimumCelsius",25,Evidence);
            Reject(()=>m.With("maximumCelsius",25,Evidence),"zero-width ambient interval refused");
            Check(m["maximumCelsius"].Typ==70,"failed interval collapse leaves previous upper support");
        }
        private static void PositiveAlpha()
        {
            Bad("resistanceAlpha",.0201,"positive alpha beyond support refused");
            var m=Model().With("resistanceAlpha",.003,Evidence);
            Check(m.Resistance(true,70)>m.Resistance(true,25),"positive retained alpha raises contact resistance with temperature");
        }
        private static void NegativeAlpha()
        {
            Bad("resistanceAlpha",-.0201,"negative alpha beyond support refused");
            var m=Model().With("resistanceAlpha",-.003,Evidence);
            Check(m.Resistance(true,70)<m.Resistance(true,25),"supported negative alpha lowers contact resistance");
        }
        private static void NonpositiveLaw()
        {
            var supported=Model().With("resistanceAlpha",-.02,Evidence);
            Check(supported.Resistance(true,70)>0,"negative alpha endpoint remains positive at existing 70 C maximum");
            var zeroEndpoint=Model().With("maximumCelsius",75,Evidence);
            Reject(()=>zeroEndpoint.With("resistanceAlpha",-.02,Evidence),"zero endpoint law refused at 75 C");
            var negativeEndpoint=Model().With("maximumCelsius",80,Evidence);
            Reject(()=>negativeEndpoint.With("resistanceAlpha",-.02,Evidence),"negative endpoint law refused at 80 C");
            var m=Model().With("resistanceAlpha",0,Evidence).With("minimumCelsius",-200,Evidence);
            Reject(()=>m.With("resistanceAlpha",.01,Evidence),"positive alpha cannot drive cold endpoint nonpositive");
        }
        private static void FieldBounds()
        {
            Bad("fieldOperateTesla",-1,"negative operate field refused");
            Bad("fieldReleaseTesla",10.1,"release field above support refused");
            Check(Model().With("fieldOperateTesla",0,Evidence)["fieldOperateTesla"].Typ==0,"nonmagnetic model can retain unused zero field coefficient");
        }
        private static void MagneticHysteresis()
        {
            var m=Assembly(SwitchPackageStyle.GlassReed).Electrical;
            Reject(()=>m.With("fieldOperateTesla",m["fieldReleaseTesla"].Typ,Evidence),"magnetic threshold equality refused");
            Reject(()=>m.With("fieldReleaseTesla",m["fieldOperateTesla"].Typ,Evidence),"magnetic release cannot equal operate");
            Check(m["fieldOperateTesla"].Typ>m["fieldReleaseTesla"].Typ,"source hysteresis retained after refusals");
        }
        private static void UnrelatedFieldMetadata()
        {
            var m=Model();
            var next=m.With("fieldReleaseTesla",.1,Evidence);
            Check(next.Action==ContactSwitchAction.Maintained,"unused field coefficients cannot turn selector into magnetic model");
            Check(next.Resistance(true,25)==m.Resistance(true,25),"unused field edit cannot alter contact law");
        }
        private static void AmbientQuery()
        {
            var m=Model();
            Reject(()=>m.Resistance(true,double.NaN),"NaN ambient sample refused");
            Reject(()=>m.Resistance(true,-21),"ambient below actual retained interval refused");
            Reject(()=>m.Resistance(true,71),"ambient above actual retained interval refused");
            Reject(()=>m.Resistance(false,double.PositiveInfinity),"open branch validates ambient too");
        }
        private static void OpenQuery()
        {
            var m=Model();
            Near(m.Resistance(false,-20),1e8,"cold open leakage uses prescribed finite resistance");
            Near(m.Resistance(false,70),1e8,"hot open leakage remains explicit state-independent coefficient");
        }
        private static void ReferenceResistance()
        {
            var m=Model();
            Near(m.Resistance(true,25),m["closedResistance"].Typ,"reference ambient coefficient used exactly");
            Near(m.Resistance(true,26)-m.Resistance(true,25),m["closedResistance"].Typ*m["resistanceAlpha"].Typ,"one-kelvin resistance change follows retained linear law");
        }
        private static void TemperatureEndpoints()
        {
            var m=Model();
            Check(m.Resistance(true,-20)>0,"lower actual ambient endpoint accepted positive");
            Check(m.Resistance(true,70)>0,"upper actual ambient endpoint accepted positive");
            Check(m.Resistance(true,70)>m.Resistance(true,-20),"educational positive alpha monotonic over actual interval");
        }
        private static void UnknownEdit()
        {
            var m=Model();
            Reject(()=>m.With("invented",1,Evidence),"unknown model edit refused");
            Check(m.Parameters!=null,"unknown edit cannot erase input sequence");
        }
        private static void UnsupportedEdit()
        {
            var m=Supported(.01,.1).Assembly.Electrical;
            Reject(()=>m.With("closedResistance",.2,Evidence),"explicit scalar update must remain in retained support");
            CheckSupport(m["closedResistance"],.01,.1);
        }
        private static void EditIsolation()
        {
            var m=Model();
            var next=m.With("operateDelay",.01,Evidence);
            Check(next["operateDelay"].Typ==.01,"explicit timing edit returned");
            Check(m["operateDelay"].Typ==.001,"timing edit does not mutate source");
            next["operateDelay"].Validity=new ValidityRange("other","other",null,null);
            Check(next["operateDelay"].Validity==null,"returned edited model still isolates scalar exports");
        }
    }
}
