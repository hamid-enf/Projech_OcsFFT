using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Bounded report from one published accepted state. Future clock
    /// geometry is a look-ahead of the latest law, not accepted future evidence
    /// or a reconstruction of previous front-panel edits.</summary>
    public static class GeneratorBoundaryArchive
    {
        public static IReadOnlyDictionary<string,string> Create(TransientResult run,double lookAheadSeconds)
        {
            if(run==null||run.Time==null||run.Time.Length==0)
                throw new ArgumentException("Publish an accepted circuit snapshot before exporting source boundary evidence.");
            double now=run.Time[run.Time.Length-1];
            if(!double.IsFinite(now)||!double.IsFinite(lookAheadSeconds)||lookAheadSeconds<=0
                ||!double.IsFinite(now+lookAheadSeconds)||now+lookAheadSeconds<=now)
                throw new ArgumentException("Source boundary look-ahead must advance representable finite physical time.");
            if(!double.IsFinite(run.MaximumStepSeconds)||run.MaximumStepSeconds<=0)
                throw new ArgumentException("Snapshot has no finite positive integration ceiling for future clock geometry.");
            var clock=new GeneratorBoundaryClockPlan(run.SourceTimeline,now,now+lookAheadSeconds,run.MaximumStepSeconds,run.GeneratorOutputsOff);
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory finite source boundary evidence",
                formatVersion=1,
                simulated=true,
                snapshotPhysicalSeconds=now,
                run.Ok,
                run.FailureDetail,
                run.InitialState,
                run.Fidelity,
                run.GeneratorTimelineRevision,
                run.GeneratorOutputsOff,
                currentMaximumStepSeconds=run.MaximumStepSeconds,
                latestSourceTimeline=run.SourceTimeline,
                finiteSourceClockLookAhead=clock,
                acceptedEvidence=GeneratorBoundaryReport.ReceiptMetadata(run.GeneratorBoundaryReceipts),
                containsCircuitTopology=false,
                containsRawWaveforms=false,
                containsFullEditReplay=false,
                limits="Latest accepted timeline settings and a pure physical-time look-ahead. Pending operator edits are not accepted laws and are excluded. A faulted trajectory's future geometry is hypothetical, not a claim that it can resume. Source boundary values are open-circuit source laws, not loaded terminal or receiver measurements. Report does not predict protection, diode transitions, settling, switch loss, impulses or periodic edge timing."
            },new JsonSerializerOptions {WriteIndented=true});
            return new ReadOnlyDictionary<string,string>(new Dictionary<string,string>
            {
                {"generator-boundary-evidence.json",metadata},
                {"accepted-generator-boundaries.csv",GeneratorBoundaryReport.AcceptedCsv(run.GeneratorBoundaryReceipts)},
                {"generator-clock-look-ahead.csv",clock.SegmentsCsv()},
                {"generator-boundary-readout.txt",GeneratorBoundaryReport.AcceptedText(run.GeneratorBoundaryReceipts,64)+"\n\n"+clock.Describe()+"\n"+clock.Interpretation}
            });
        }
    }
}
