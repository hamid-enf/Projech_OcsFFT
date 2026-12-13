using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// A history frame is a different data product, not a ScopeTrace whose
    /// invented sampling interval could silently alias a high-frequency input.
    /// Normal/Single triggers remain raw-only. Roll alone can select summaries.
    /// </summary>
    public static class ScopeHistoryAcquisition
    {
        public static ScopeFrame Frame(BenchOscilloscope scope,TransientResult run,ScopeHistoryWindow window)
        {
            if(scope==null||run==null||window==null||!window.HasData)
                throw new ArgumentException("A scope history frame requires an accepted history window.");
            if(scope.Settings.Mode!=ScopeTriggerMode.Roll)
                throw new ArgumentException("Compressed history cannot invent a qualifying trigger.");
            var settings=new Dictionary<int,ScopeChannelSettings>();
            int visible=0;
            foreach(var channel in scope.Channels)
            {
                settings.Add(channel.Number,channel.Settings);
                if(!channel.Settings.Enabled||!channel.Tip.HasValue) continue;
                ScopeChannelSettings captured;
                if(!run.ReceiverSettingsByChannel.TryGetValue(channel.Number,out captured)
                    ||!ScopeReceiver.SameFrontEnd(captured,channel.Settings)||!window.Statistics.ContainsKey(channel.Number))
                    return new ScopeFrame("STALE HISTORY: receiver configuration changed; acquire the recompiled circuit.");
                var check=ScopeHistoryResolution.CheckReceiver(window,channel.Number,channel.Settings);
                if(!check.IsSupported)
                    return new ScopeFrame("UNSUPPORTED HISTORY: CH"+channel.Number+" "+check.Validity
                        +"; historical accepted steps exceed the receiver limit. Start a new acquisition with a finer integration clock.");
                visible++;
            }
            if(visible==0) return new ScopeFrame("NO VISIBLE CHANNEL: attached receivers continue acquiring.");
            string status="SIMULATED · ROLL PEAK HISTORY · not raw waveform · "+window.Buckets.Count+" retained buckets"
                +" · coverage "+(window.EndSeconds-window.StartSeconds).ToString("G6",CultureInfo.InvariantCulture)+" s"
                +" · frequency/edge/cursor reconstruction unavailable";
            if(window.StartsBeforeRequestedWindow||window.EndsAfterRequestedWindow)
                status+=" · complete edge buckets included (actual extent shown)";
            if(window.MissingRequestedStart)
                status+=" · requested earlier history unavailable";
            if(window.DiscardedIntervals>0)
                status+=" · oldest retained history is bounded; "+window.DiscardedIntervals+" older intervals evicted";
            return new ScopeFrame(status,settings:settings,acquisition:scope.Settings,
                triggerAbsoluteSeconds:window.EndSeconds,inputTopology:scope.InputTopology,
                sourceTimeline:run.SourceTimeline,fidelity:run.Fidelity,
                scheduledEvents:run.ScheduledEventReceipts,initialState:run.InitialState,historyWindow:window,
                maximumIntegrationStepSeconds:double.IsFinite(run.MaximumStepSeconds)&&run.MaximumStepSeconds>0?run.MaximumStepSeconds:(double?)null,
                generatorBoundaries:run.GeneratorBoundaryReceipts);
        }
    }
}
