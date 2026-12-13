using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeExponentialResidualBlock
    {
        public int Index { get; }
        public double StartRelativeSeconds { get; }
        public double EndRelativeSeconds { get; }
        public bool IncludesRightEndpoint { get; }
        public int OriginalSampleCount { get; }
        public double SumOfAssignedPrimaryTimeSupport { get; }
        public double? MeanLogResidual { get; }
        public double? RmsLogResidual { get; }
        public double? MinimumLogResidual { get; }
        public double? MaximumLogResidual { get; }
        public double? FirstSelectedSampleSeconds { get; }
        public double? LastSelectedSampleSeconds { get; }
        internal ScopeExponentialResidualBlock(int index,int blockCount,double first,double last,IReadOnlyList<ScopeExponentialSample> samples)
        {
            Index=index;
            double duration=last-first;
            StartRelativeSeconds=first+duration*((double)index/blockCount);
            EndRelativeSeconds=index+1==blockCount?last:first+duration*((double)(index+1)/blockCount);
            IncludesRightEndpoint=index+1==blockCount;
            double sum=0,squared=0,support=0;
            foreach(var sample in samples)
            {
                double t=sample.CapturedRelativeSeconds;
                if(t<StartRelativeSeconds||t>EndRelativeSeconds||(!IncludesRightEndpoint&&t==EndRelativeSeconds)||!sample.LogResidual.HasValue) continue;
                double residual=sample.LogResidual.Value;
                if(!FirstSelectedSampleSeconds.HasValue) FirstSelectedSampleSeconds=t;
                LastSelectedSampleSeconds=t;
                OriginalSampleCount++;
                double weight=sample.NormalizedTimeSupportWeight;
                support+=weight;
                sum+=weight*residual;
                squared+=weight*residual*residual;
                MinimumLogResidual=MinimumLogResidual.HasValue?Math.Min(MinimumLogResidual.Value,residual):residual;
                MaximumLogResidual=MaximumLogResidual.HasValue?Math.Max(MaximumLogResidual.Value,residual):residual;
            }
            SumOfAssignedPrimaryTimeSupport=support;
            if(support>0)
            {
                double mean=sum/support,rms=Math.Sqrt(Math.Max(0,squared/support));
                if(double.IsFinite(mean)) MeanLogResidual=mean;
                if(double.IsFinite(rms)) RmsLogResidual=rms;
            }
        }
    }

    /// <summary>Chronological residual shape without a stochastic noise model.
    /// Display blocks partition sample timestamps, not continuous moments.</summary>
    public sealed class ScopeExponentialResidualStructure
    {
        public bool Available { get; }
        public int RequestedEqualTimeDisplayBlocks { get; }
        public int PositiveLogResidualSampleCount { get; }
        public int NegativeLogResidualSampleCount { get; }
        public int ExactZeroLogResidualSampleCount { get; }
        public int NonzeroResidualSignChangeCount { get; }
        public int LongestConsecutivePositiveSampleRun { get; }
        public int LongestConsecutiveNegativeSampleRun { get; }
        public double? LargestAbsoluteLogResidualAtSeconds { get; }
        public double? LargestAbsoluteLogResidual { get; }
        public double? MinimumCumulativeWeightedLogResidual { get; }
        public double? MaximumCumulativeWeightedLogResidual { get; }
        public double? FinalCumulativeWeightedLogResidual { get; }
        public IReadOnlyList<ScopeExponentialResidualBlock> Blocks { get; }
        public string Interpretation { get; }="Chronological log-residual diagnostics at original sample times only. Sign runs are sample counts and can be biased by adaptive sampling density; they are not independence/randomness tests. Cumulative values sum primary normalized nodal time-support times residual; they are not continuously integrated error bounds. Equal-time display blocks assign whole original-sample weights by sample timestamp (right-open except the final block), not by clipped support overlap; no partial interval moments are reconstructed. Empty blocks remain empty. No statistical significance, confidence, white-noise assumption or automatic model-acceptance threshold is asserted.";

        public ScopeExponentialResidualStructure(ScopeExponentialFit fit,int equalTimeDisplayBlocks=4)
        {
            if(fit==null) throw new ArgumentNullException(nameof(fit));
            if(equalTimeDisplayBlocks<2||equalTimeDisplayBlocks>32) throw new ArgumentOutOfRangeException(nameof(equalTimeDisplayBlocks));
            RequestedEqualTimeDisplayBlocks=equalTimeDisplayBlocks;
            var blocks=new List<ScopeExponentialResidualBlock>();
            if(!fit.Available) { Blocks=blocks.AsReadOnly(); return; }
            Available=true;
            var samples=fit.Samples();
            int lastNonzeroSign=0,positiveRun=0,negativeRun=0;
            double cumulative=0,minimum=0,maximum=0;
            foreach(var sample in samples)
            {
                double residual=sample.LogResidual.Value;
                double absolute=Math.Abs(residual);
                if(!LargestAbsoluteLogResidual.HasValue||absolute>LargestAbsoluteLogResidual.Value)
                { LargestAbsoluteLogResidual=absolute; LargestAbsoluteLogResidualAtSeconds=sample.CapturedRelativeSeconds; }
                int sign=Math.Sign(residual);
                if(sign>0)
                {
                    PositiveLogResidualSampleCount++;
                    positiveRun++;
                    negativeRun=0;
                    LongestConsecutivePositiveSampleRun=Math.Max(LongestConsecutivePositiveSampleRun,positiveRun);
                }
                else if(sign<0)
                {
                    NegativeLogResidualSampleCount++;
                    negativeRun++;
                    positiveRun=0;
                    LongestConsecutiveNegativeSampleRun=Math.Max(LongestConsecutiveNegativeSampleRun,negativeRun);
                }
                else { ExactZeroLogResidualSampleCount++; positiveRun=0; negativeRun=0; }
                if(sign!=0)
                {
                    if(lastNonzeroSign!=0&&sign!=lastNonzeroSign) NonzeroResidualSignChangeCount++;
                    lastNonzeroSign=sign;
                }
                cumulative+=sample.NormalizedTimeSupportWeight*residual;
                minimum=Math.Min(minimum,cumulative);
                maximum=Math.Max(maximum,cumulative);
            }
            if(double.IsFinite(minimum)) MinimumCumulativeWeightedLogResidual=minimum;
            if(double.IsFinite(maximum)) MaximumCumulativeWeightedLogResidual=maximum;
            if(double.IsFinite(cumulative)) FinalCumulativeWeightedLogResidual=cumulative;
            for(int i=0;i<equalTimeDisplayBlocks;i++)
                blocks.Add(new ScopeExponentialResidualBlock(i,equalTimeDisplayBlocks,fit.ActualStartSeconds.Value,fit.ActualEndSeconds.Value,samples));
            Blocks=blocks.AsReadOnly();
        }

        public string Describe()
        {
            var text=new StringBuilder("CHRONOLOGICAL LOG-RESIDUAL STRUCTURE · no stochastic acceptance test\n");
            if(!Available) { text.AppendLine("Primary decay model unavailable; fitted-residual structure is withheld."); return text.ToString(); }
            text.AppendLine("Positive/negative/exact-zero residual samples="+PositiveLogResidualSampleCount+" / "+NegativeLogResidualSampleCount+" / "+ExactZeroLogResidualSampleCount);
            text.AppendLine("Nonzero residual sign changes="+NonzeroResidualSignChangeCount+"; longest consecutive positive/negative sample runs="+LongestConsecutivePositiveSampleRun+" / "+LongestConsecutiveNegativeSampleRun);
            text.AppendLine("Largest absolute log residual="+N(LargestAbsoluteLogResidual)+" at "+N(LargestAbsoluteLogResidualAtSeconds)+" rel s");
            text.AppendLine("Cumulative weighted log residual min/max/final="+N(MinimumCumulativeWeightedLogResidual)+" / "+N(MaximumCumulativeWeightedLogResidual)+" / "+N(FinalCumulativeWeightedLogResidual));
            foreach(var block in Blocks)
                text.AppendLine("Display block "+block.Index+" ["+N(block.StartRelativeSeconds)+", "+N(block.EndRelativeSeconds)+(block.IncludesRightEndpoint?"]":" )")
                    +" rel s: "+block.OriginalSampleCount+" original samples; primary assigned support="+N(block.SumOfAssignedPrimaryTimeSupport)
                    +"; log residual mean="+N(block.MeanLogResidual)+"; RMS="+N(block.RmsLogResidual));
            text.AppendLine(Interpretation);
            return text.ToString();
        }

        public string BlocksCsv()
        {
            var csv=new StringBuilder("display_block,start_rel_s,end_rel_s,includes_right_endpoint,original_samples,assigned_primary_normalized_time_support,mean_log_residual,RMS_log_residual,min_log_residual,max_log_residual,first_sample_rel_s,last_sample_rel_s\n");
            foreach(var block in Blocks)
                csv.Append(block.Index.ToString(CultureInfo.InvariantCulture)).Append(',').Append(N(block.StartRelativeSeconds)).Append(',')
                    .Append(N(block.EndRelativeSeconds)).Append(',').Append(block.IncludesRightEndpoint?"true":"false").Append(',')
                    .Append(block.OriginalSampleCount.ToString(CultureInfo.InvariantCulture)).Append(',').Append(N(block.SumOfAssignedPrimaryTimeSupport)).Append(',')
                    .Append(N(block.MeanLogResidual)).Append(',').Append(N(block.RmsLogResidual)).Append(',').Append(N(block.MinimumLogResidual)).Append(',')
                    .Append(N(block.MaximumLogResidual)).Append(',').Append(N(block.FirstSelectedSampleSeconds)).Append(',').AppendLine(N(block.LastSelectedSampleSeconds));
            return csv.ToString();
        }
        private static string N(double? value) { return value.HasValue?value.Value.ToString("R",CultureInfo.InvariantCulture):""; }
    }
}
