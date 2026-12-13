using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeTriggerPrecisionTests
    {
        internal static void Run()
        {
            NoFixedTimeAllowance();
            ExtremeVoltageCrossing();
            FirstAndLatest();
            EndpointAndMetadata();
        }

        private static void NoFixedTimeAllowance()
        {
            var time=new[]{0.0,1e-12,2e-12};
            var voltage=new[]{-1.0,1.0,1.0};
            var absent=ScopeTriggerSearch.Find(time,voltage,0,ScopeTriggerSlope.Rising,2e-12,.5);
            var valid=ScopeTriggerSearch.Find(time,voltage,0,ScopeTriggerSlope.Rising,1e-12,.5);
            SelfTestHost.Check(absent==null&&valid!=null&&valid.Seconds==.5e-12
                &&valid.RequiredWindowStartSeconds==0&&valid.BracketDurationSeconds==1e-12,
                "scope trigger: a fixed picosecond allowance cannot invent unavailable pretrigger history");
        }

        private static void ExtremeVoltageCrossing()
        {
            var crossing=ScopeTriggerSearch.Find(new[]{0.0,1.0,2.0},new[]{-1e308,1e308,1e308},0,ScopeTriggerSlope.Rising,1,.5);
            SelfTestHost.Check(crossing!=null&&crossing.Seconds==.5&&crossing.RequiredWindowStartSeconds==0,
                "scope trigger: normalized voltage interpolation avoids opposite-sign endpoint overflow");
        }

        private static void FirstAndLatest()
        {
            var time=new double[11];
            var voltage=new double[11];
            for(int i=0;i<time.Length;i++) { time[i]=i; voltage[i]=i%2==0?-1:1; }
            var first=ScopeTriggerSearch.Find(time,voltage,0,ScopeTriggerSlope.Rising,1,.5);
            var latest=ScopeTriggerSearch.Find(time,voltage,0,ScopeTriggerSlope.Rising,1,.5,true);
            SelfTestHost.Check(first!=null&&latest!=null&&first.Seconds==.5&&latest.Seconds==8.5,
                "scope trigger: first/latest policy chooses only edges with complete physical windows");
        }

        private static void EndpointAndMetadata()
        {
            var crossing=ScopeTriggerSearch.Find(new[]{0.0,1.0,2.0,3.0},new[]{1.0,0.0,0.0,-1.0},0,ScopeTriggerSlope.Falling,2,.5);
            SelfTestHost.Check(crossing!=null&&crossing.Seconds==1&&crossing.RightSampleIndex==1,
                "scope trigger: an exact threshold endpoint is not moved to a later plateau departure");
            bool refused=false;
            try { new ScopeFrame("mismatched trigger",triggered:true,triggerAbsoluteSeconds:99,triggerCrossing:crossing); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"scope trigger: exported crossing evidence cannot disagree with the frame time anchor");
        }
    }
}
