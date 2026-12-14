using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpClockWitness
    {
        public double Start { get; }
        public double End { get; }
        public double Origin { get; }
        public ChargePumpPhase ReconstructedPhase { get; }
        public ChargePumpPhase ActualPhase { get; }
        public int ActualChargePaths { get; }
        public int ActualTransferPaths { get; }
        public bool PhaseMatches => ReconstructedPhase==ActualPhase;
        public bool NoPhaseOverlap => ActualChargePaths==0||ActualTransferPaths==0;
        public bool ActiveCountMatches { get; }
        public bool HiddenScheduledBoundary { get; }
        internal PumpClockWitness(PhysicalAssemblyRun run,string component,int index)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog.ChargePump;
            var previous=run.Samples[index-1];
            var sample=run.Samples[index];
            var memory=previous.NextMemory;
            Start=previous.Seconds;
            End=sample.Seconds;
            Origin=ChargePumpHybrid.Origin(memory,component);
            double middle=(Start+End)*.5;
            bool enabled=ChargePumpHybrid.Enabled(memory,component),shutdown=ChargePumpHybrid.Shutdown(memory,component);
            if(shutdown) ReconstructedPhase=ChargePumpPhase.ThermalShutdown;
            else if(!enabled) ReconstructedPhase=ChargePumpPhase.Disabled;
            else if(middle<Origin) ReconstructedPhase=ChargePumpPhase.Starting;
            else
            {
                double elapsed=middle-Origin;
                double local=elapsed-Math.Floor(elapsed/model.Period)*model.Period;
                if(local<model.V("chargeFraction")*model.Period-model.V("gapSeconds")) ReconstructedPhase=ChargePumpPhase.Charge;
                else if(local<model.V("chargeFraction")*model.Period) ReconstructedPhase=ChargePumpPhase.FirstGap;
                else if(local<model.Period-model.V("gapSeconds")) ReconstructedPhase=ChargePumpPhase.Transfer;
                else ReconstructedPhase=ChargePumpPhase.SecondGap;
            }
            ActualPhase=(ChargePumpPhase)(int)sample.Observation(component,"charge-pump.phase");
            ActualChargePaths=model.Paths.Count(p=>p.ChargePath&&sample.Observation(component,"charge-pump."+p.Id+".active")!=0);
            ActualTransferPaths=model.Paths.Count(p=>!p.ChargePath&&sample.Observation(component,"charge-pump."+p.Id+".active")!=0);
            ActiveCountMatches=ActualChargePaths==(ReconstructedPhase==ChargePumpPhase.Charge?2:0)&&ActualTransferPaths==(ReconstructedPhase==ChargePumpPhase.Transfer?2:0);
            double tolerance=Math.Max(1e-15,run.Document.Duration*1e-12);
            bool crosses=false;
            if(enabled&&!shutdown)
            {
                long first=Math.Max(0,(long)Math.Floor((Start-Origin)/model.Period));
                long last=Math.Max(first,(long)Math.Floor((End-Origin)/model.Period));
                if(last-first>4) crosses=true;
                else
                    for(long cycle=first;cycle<=last+1;cycle++)
                        foreach(double fraction in new[] {0,model.V("chargeFraction")*model.Period-model.V("gapSeconds"),model.V("chargeFraction")*model.Period,model.Period-model.V("gapSeconds")})
                        {
                            double edge=Origin+cycle*model.Period+fraction;
                            if(edge>Start+tolerance&&edge<End-tolerance) crosses=true;
                        }
            }
            HiddenScheduledBoundary=crosses;
        }
    }
    public sealed class ChargePumpClockReview
    {
        public IReadOnlyList<PumpClockWitness> Points { get; }
        public int PhaseMismatchCount { get; }
        public int OverlapCount { get; }
        public int ActiveCountMismatch { get; }
        public int HiddenBoundaryCount { get; }
        public ChargePumpClockReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2||run.Document.Components.Single(p=>p.Id==component).Analog?.ChargePump==null)
                throw new ArgumentException("Actual retained autonomous pump clock trajectory required.");
            var rows=Enumerable.Range(1,run.Samples.Count-1).Select(index=>new PumpClockWitness(run,component,index)).ToArray();
            Points=Array.AsReadOnly(rows);
            PhaseMismatchCount=rows.Count(p=>!p.PhaseMatches);
            OverlapCount=rows.Count(p=>!p.NoPhaseOverlap);
            ActiveCountMismatch=rows.Count(p=>!p.ActiveCountMatches);
            HiddenBoundaryCount=rows.Count(p=>p.HiddenScheduledBoundary);
        }
        public string Describe()
        {
            var text=new StringBuilder("Independent actual oscillator phase/nonoverlap/time-grid receipt audit\n");
            text.AppendLine("Phase mismatches "+PhaseMismatchCount+"; simultaneous charge/transfer active-path intervals "+OverlapCount+"; active path-count mismatches "+ActiveCountMismatch+"; represented intervals hiding declared schedule boundaries "+HiddenBoundaryCount);
            foreach(var p in Points.Where(p=>!p.PhaseMatches||!p.NoPhaseOverlap||!p.ActiveCountMatches||p.HiddenScheduledBoundary))
                text.AppendLine("["+p.Start.ToString("G17",CultureInfo.InvariantCulture)+", "+p.End.ToString("G17",CultureInfo.InvariantCulture)+"] s | reconstructed/actual "+p.ReconstructedPhase+" / "+p.ActualPhase+" | active charge/transfer "+p.ActualChargePaths+" / "+p.ActualTransferPaths+" | hidden declared edge "+p.HiddenScheduledBoundary);
            text.AppendLine("Reconstruction uses explicit origin/period/duty/gap arithmetic, not the stamp phase method. Active-path counts are actual observations; finite off leakage is not counted as commanded on. Only declared oscillator boundaries are audited; exact analog UVLO/EN/thermal crossings, internal transistor races and real gate nonoverlap are not proven by zero findings. This is a review of an already retained run, not an executable regression result or a hardware shoot-through safety certificate.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,origin_s,reconstructed_phase,actual_phase,charge_paths,transfer_paths,phase_matches,no_phase_overlap,active_count_matches,hidden_scheduled_boundary\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.Origin),p.ReconstructedPhase.ToString(),p.ActualPhase.ToString(),p.ActualChargePaths,p.ActualTransferPaths,p.PhaseMatches?"true":"false",p.NoPhaseOverlap?"true":"false",p.ActiveCountMatches?"true":"false",p.HiddenScheduledBoundary?"true":"false"));
            return text.ToString();
        }
    }
}
