using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.CoupledBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class ConnectorSlopeSupportBoundaryTests
    {
        public static void Run()
        {
            OpenSlope();
            ClosedSlope();
            OpenNegativeIndex();
            OpenUpperIndex();
            ClosedNegativeIndex();
            ClosedUpperIndex();
            OpenNegativeDepth();
            OpenExcessDepth();
            OpenNaNDepth();
            OpenInfiniteDepth();
            ClosedInvalidDepth();
            EndpointDepths();
            ReleaseEquality();
            PickupEquality();
            BetweenThresholds();
            FullEngagement();
            OpenResistance();
            ReferenceTemperature();
            UnsupportedTemperature();
            IndexSupportIndependentOfState();
            Recovery();
        }
        private static void OpenSlope()
        {
            var p=Connector();
            Near(p.ResistanceSlope(0,0,false),0,"valid unmated path has temperature-independent prescribed leakage");
            Near(p.ResistanceSlope(1,p.Inputs["fullEngagement"],false),0,"valid unmated final path slope zero at full depth");
            Check(p.Paths.Count==2,"open slope query cannot edit path inventory");
        }
        private static void ClosedSlope()
        {
            var p=Connector();
            double depth=p.Inputs["fullEngagement"];
            double expected=(p.Paths[0].ContactOhms+p.Paths[0].LeadOhms)*p.Inputs["alpha"];
            Near(p.ResistanceSlope(0,depth,true),expected,"engaged reference slope follows existing independent metal coefficient");
            Check(p.ResistanceSlope(0,depth,true)>0,"educational engaged metal slope positive");
        }
        private static void OpenNegativeIndex()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(-1,0,false),"unmated state cannot bypass negative path index validation");
            Check(p.Paths.Count==2,"invalid index does not remove path");
        }
        private static void OpenUpperIndex()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(p.Paths.Count,0,false),"unmated state cannot bypass upper path index support");
            Reject(()=>p.ResistanceSlope(int.MaxValue,0,false),"unmated huge index refused");
        }
        private static void ClosedNegativeIndex()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(-1,0,true),"engaged negative path index refused");
            Reject(()=>p.ResistanceSlope(int.MinValue,0,true),"engaged huge negative index refused");
        }
        private static void ClosedUpperIndex()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(p.Paths.Count,0,true),"engaged upper path index refused");
            Reject(()=>p.ResistanceSlope(int.MaxValue,0,true),"engaged huge index refused");
        }
        private static void OpenNegativeDepth()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(0,-.001,false),"unmated state cannot bypass negative insertion depth");
            Reject(()=>p.ResistanceSlope(0,-double.Epsilon,false),"unmated state refuses even subnormal negative insertion depth");
        }
        private static void OpenExcessDepth()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(0,p.Inputs["fullEngagement"]+.001,false),"unmated state cannot bypass excessive insertion depth");
            Check(p.Inputs["fullEngagement"]==.006,"refusal does not extend supported insertion envelope");
        }
        private static void OpenNaNDepth()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(0,double.NaN,false),"unmated slope cannot return plausible zero for NaN geometry");
            Near(p.ResistanceSlope(0,0,false),0,"valid unmated zero-depth remains usable");
        }
        private static void OpenInfiniteDepth()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(0,double.PositiveInfinity,false),"unmated infinite depth refused");
            Reject(()=>p.ResistanceSlope(0,double.NegativeInfinity,false),"unmated negative infinite depth refused");
        }
        private static void ClosedInvalidDepth()
        {
            var p=Connector();
            Reject(()=>p.ResistanceSlope(0,double.NaN,true),"engaged NaN depth refused");
            Reject(()=>p.ResistanceSlope(0,-.001,true),"engaged negative depth refused");
            Reject(()=>p.ResistanceSlope(0,.007,true),"engaged depth beyond support refused");
        }
        private static void EndpointDepths()
        {
            var p=Connector();
            Check(double.IsFinite(p.ResistanceSlope(0,0,true)),"engaged zero depth follows retained hysteresis state rather than inventing geometric error");
            Check(double.IsFinite(p.ResistanceSlope(0,p.Inputs["fullEngagement"],true)),"engaged maximum depth supported");
            Near(p.ResistanceSlope(0,0,false),0,"unmated minimum supported depth slope zero");
            Near(p.ResistanceSlope(0,p.Inputs["fullEngagement"],false),0,"unmated maximum supported depth slope zero");
        }
        private static void ReleaseEquality()
        {
            var p=Connector();
            double depth=p.Inputs["releaseDepth"];
            Check(!p.Engaged(true,depth),"withdrawal exactly at release threshold opens path");
            Check(!p.Engaged(false,depth),"unmated path below pickup remains open");
            Check(p.Engaged(true,depth+.00001),"engaged path just above release remains engaged");
        }
        private static void PickupEquality()
        {
            var p=Connector();
            double depth=p.Inputs["minimumEngagement"];
            Check(p.Engaged(false,depth),"insertion exactly at contact threshold closes path");
            Check(!p.Engaged(false,depth-.00001),"insertion below threshold remains open");
            Check(p.Engaged(true,depth),"already engaged path remains closed at pickup threshold");
        }
        private static void BetweenThresholds()
        {
            var p=Connector();
            double depth=(p.Inputs["releaseDepth"]+p.Inputs["minimumEngagement"])/2;
            Check(p.Engaged(true,depth),"withdrawal history retained inside hysteresis interval");
            Check(!p.Engaged(false,depth),"insertion history retained inside hysteresis interval");
            Check(p.ResistanceSlope(0,depth,true)>0,"engaged history uses metal slope inside interval");
            Near(p.ResistanceSlope(0,depth,false),0,"open history uses leakage slope inside interval");
        }
        private static void FullEngagement()
        {
            var p=Connector();
            double full=p.Inputs["fullEngagement"];
            Near(p.Resistance(0,p.Inputs["referenceKelvin"],full,true),p.Paths[0].LeadOhms+p.Paths[0].ContactOhms,"full insertion removes only modeled additional contact constriction");
            Check(p.Engaged(false,full),"full insertion engages initially open path");
            Check(p.Engaged(true,full),"full insertion retains engaged path");
        }
        private static void OpenResistance()
        {
            var p=Connector();
            Near(p.Resistance(0,p.Inputs["minimumKelvin"],0,false),p.Inputs["openOhms"],"open leakage independent of metal temperature");
            Near(p.Resistance(1,p.Inputs["maximumKelvin"],p.Inputs["fullEngagement"],false),p.Inputs["openOhms"],"last open path retains same explicit leakage law");
            Near(p.ResistanceSlope(1,0,false),0,"validated last open path slope zero");
        }
        private static void ReferenceTemperature()
        {
            var p=Connector();
            double full=p.Inputs["fullEngagement"],reference=p.Inputs["referenceKelvin"];
            double baseR=p.Resistance(0,reference,full,true);
            Near(p.Resistance(0,reference+1,full,true)-baseR,p.ResistanceSlope(0,full,true),"one-kelvin change equals retained linear slope");
            Check(p.Resistance(0,reference-1,full,true)<baseR,"positive coefficient lowers resistance below reference");
        }
        private static void UnsupportedTemperature()
        {
            var p=Connector();
            Reject(()=>p.Resistance(0,double.NaN,0,false),"open resistance validates temperature despite state-independent result");
            Reject(()=>p.Resistance(0,p.Inputs["minimumKelvin"]-1,0,false),"open resistance refuses unsupported lower temperature");
            Reject(()=>p.Resistance(0,p.Inputs["maximumKelvin"]+1,0,true),"engaged resistance refuses unsupported upper temperature");
        }
        private static void IndexSupportIndependentOfState()
        {
            var p=Connector();
            foreach(bool engaged in new[] {false,true})
            {
                Reject(()=>p.ResistanceSlope(-1,0,engaged),"both state branches require actual path identity");
                Reject(()=>p.ResistanceSlope(2,0,engaged),"both state branches reject missing third path");
                Check(double.IsFinite(p.ResistanceSlope(1,0,engaged)),"both state branches accept actual last path");
            }
        }
        private static void Recovery()
        {
            var p=Connector();
            double before=p.ResistanceSlope(0,.006,true);
            Reject(()=>p.ResistanceSlope(0,double.NaN,false),"invalid open query refused between valid slope queries");
            Check(p.ResistanceSlope(0,.006,true)==before,"invalid open query cannot poison later engaged result");
            Check(p.Paths[0].Id=="P1","invalid query cannot rewrite retained path identity");
        }
    }
}
