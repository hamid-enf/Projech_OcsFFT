using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Receiver assumptions and original-sample rail/plateau witnesses.
    /// Equal-to-rail samples alone cannot distinguish saturation from a true
    /// input at that rail, and no clipping correction is attempted.</summary>
    public sealed class ScopeExponentialReceiverEvidence
    {
        public bool CapturedSettingsAvailable { get; }
        public ScopeCoupling? CapturedCoupling { get; }
        public int? CapturedProbeFactor { get; }
        public bool AdcQuantizationEnabled { get; }
        public double? DeclaredAdcCodeSpacingVolts { get; }
        public double? DeclaredPositiveRailVolts { get; }
        public double? DeclaredNegativeRailVolts { get; }
        public int AtOrAboveDeclaredPositiveRailSampleCount { get; }
        public int AtOrBelowDeclaredNegativeRailSampleCount { get; }
        public int ExactlyRepeatedAdjacentReceiverPairs { get; }
        public int LongestExactlyRepeatedReceiverSampleRun { get; }
        public double? FirstDeclaredRailWitnessRelativeSeconds { get; }
        public double? LastDeclaredRailWitnessRelativeSeconds { get; }
        public double? MinimumNonzeroAdjacentVoltageDifference { get; }
        public double? DeclaredErrorFloorOverAdcCodeSpacing { get; }
        public double? DeclaredErrorFloorOverReceiverNoiseRms { get; }
        public double? MinimumObservedErrorOverAdcCodeSpacing { get; }
        public double? DeclaredReceiverBandwidthHz { get; }
        public double? DeclaredReceiverPoleSeconds { get; }
        public double? FittedTimeConstantOverDeclaredReceiverPole { get; }
        public double? LargestOriginalIntervalOverReceiverPole { get; }
        public string Interpretation { get; }="Captured simulated front-end settings and original-sample witnesses, not ADC calibration, inferred analog clipping or measured noise. A sample at a declared rail may be legitimate; a repeated receiver value may be quantization, a flat input or floating-point resolution, not proof of saturation. Code spacing is the declared model's bipolar 2*fullscale/(2^bits-1), in recorded receiver volts; no extra probe multiplier is applied. Declared noise RMS is a model setting, not a noise estimate from the selected decay. Ratios to floor, code spacing and receiver pole are descriptive only. Bandwidth/coupling/loading/quantization are not de-embedded, and no universal pole-separation/resolution threshold is invented.";

        internal ScopeExponentialReceiverEvidence(ScopeExponentialFit fit,ScopeChannelSettings settings)
        {
            if(fit==null) throw new ArgumentNullException(nameof(fit));
            CapturedSettingsAvailable=settings!=null;
            if(settings!=null)
            {
                CapturedCoupling=settings.Coupling;
                CapturedProbeFactor=settings.ProbeFactor;
                AdcQuantizationEnabled=settings.AdcBits>0;
                if(AdcQuantizationEnabled)
                {
                    double spacing=2*settings.AdcFullScaleVolts/((1<<settings.AdcBits)-1);
                    DeclaredAdcCodeSpacingVolts=spacing;
                    DeclaredPositiveRailVolts=settings.AdcFullScaleVolts;
                    DeclaredNegativeRailVolts=-settings.AdcFullScaleVolts;
                    DeclaredErrorFloorOverAdcCodeSpacing=Ratio(fit.Request.MinimumAbsoluteErrorVolts,spacing);
                    if(fit.MinimumAbsoluteErrorVolts.HasValue)
                        MinimumObservedErrorOverAdcCodeSpacing=Ratio(fit.MinimumAbsoluteErrorVolts.Value,spacing);
                }
                if(settings.ReceiverNoiseRmsVolts>0)
                    DeclaredErrorFloorOverReceiverNoiseRms=Ratio(fit.Request.MinimumAbsoluteErrorVolts,settings.ReceiverNoiseRmsVolts);
                DeclaredReceiverBandwidthHz=settings.ReceiverBandwidthHz;
                if(settings.ReceiverBandwidthHz>0)
                {
                    double pole=1/(2*Math.PI*settings.ReceiverBandwidthHz);
                    DeclaredReceiverPoleSeconds=pole;
                    if(fit.Available) FittedTimeConstantOverDeclaredReceiverPole=Ratio(fit.TimeConstantSeconds.Value,pole);
                    if(fit.MaximumOriginalIntervalSeconds.HasValue)
                        LargestOriginalIntervalOverReceiverPole=Ratio(fit.MaximumOriginalIntervalSeconds.Value,pole);
                }
            }
            var samples=fit.Samples();
            int repeated=0;
            for(int i=0;i<samples.Count;i++)
            {
                var sample=samples[i];
                bool rail=false;
                if(AdcQuantizationEnabled)
                {
                    if(sample.ReceiverVolts>=DeclaredPositiveRailVolts.Value) { AtOrAboveDeclaredPositiveRailSampleCount++; rail=true; }
                    if(sample.ReceiverVolts<=DeclaredNegativeRailVolts.Value) { AtOrBelowDeclaredNegativeRailSampleCount++; rail=true; }
                }
                if(rail)
                {
                    if(!FirstDeclaredRailWitnessRelativeSeconds.HasValue) FirstDeclaredRailWitnessRelativeSeconds=sample.CapturedRelativeSeconds;
                    LastDeclaredRailWitnessRelativeSeconds=sample.CapturedRelativeSeconds;
                }
                if(i==0) repeated=1;
                else if(sample.ReceiverVolts==samples[i-1].ReceiverVolts) { ExactlyRepeatedAdjacentReceiverPairs++; repeated++; }
                else
                {
                    repeated=1;
                    double difference=Math.Abs(sample.ReceiverVolts-samples[i-1].ReceiverVolts);
                    if(double.IsFinite(difference)&&difference>0)
                        MinimumNonzeroAdjacentVoltageDifference=MinimumNonzeroAdjacentVoltageDifference.HasValue
                            ?Math.Min(MinimumNonzeroAdjacentVoltageDifference.Value,difference):difference;
                }
                LongestExactlyRepeatedReceiverSampleRun=Math.Max(LongestExactlyRepeatedReceiverSampleRun,repeated);
            }
        }

        private static double? Ratio(double numerator,double denominator)
        {
            double ratio=numerator/denominator;
            return double.IsFinite(ratio)?ratio:(double?)null;
        }

        public string Describe()
        {
            var text=new StringBuilder("CAPTURED RECEIVER LIMITATIONS · no de-embedding\n");
            text.AppendLine("Captured front-end settings available="+CapturedSettingsAvailable);
            if(CapturedSettingsAvailable)
            {
                text.AppendLine("Coupling="+CapturedCoupling+"; declared probe factor="+CapturedProbeFactor);
                if(CapturedCoupling==ScopeCoupling.AC)
                    text.AppendLine("AC coupling adds receiver/circuit dynamics; the fitted decay is not automatically the bare passive circuit pole or its DC final level.");
                if(CapturedCoupling==ScopeCoupling.GND)
                    text.AppendLine("GND coupling selects receiver return, not the intended external signal; a fitted noise/receiver artifact does not establish component decay.");
                text.AppendLine("Declared ADC quantization enabled="+AdcQuantizationEnabled+"; code spacing="+N(DeclaredAdcCodeSpacingVolts)+" V");
                text.AppendLine("Declared negative/positive rails="+N(DeclaredNegativeRailVolts)+" / "+N(DeclaredPositiveRailVolts)+" V");
                text.AppendLine("Samples at/below negative and at/above positive rails="+AtOrBelowDeclaredNegativeRailSampleCount+" / "+AtOrAboveDeclaredPositiveRailSampleCount);
                text.AppendLine("First/last declared rail witnesses="+N(FirstDeclaredRailWitnessRelativeSeconds)+" / "+N(LastDeclaredRailWitnessRelativeSeconds)+" rel s");
                text.AppendLine("Declared error floor/ADC code spacing="+N(DeclaredErrorFloorOverAdcCodeSpacing)+"; minimum observed error/code spacing="+N(MinimumObservedErrorOverAdcCodeSpacing));
                text.AppendLine("Declared error floor/declared receiver noise RMS="+N(DeclaredErrorFloorOverReceiverNoiseRms));
                text.AppendLine("Declared bandwidth="+N(DeclaredReceiverBandwidthHz)+" Hz; one-pole receiver time="+N(DeclaredReceiverPoleSeconds)+" s");
                text.AppendLine("Fitted tau/receiver pole="+N(FittedTimeConstantOverDeclaredReceiverPole)+"; largest original interval/receiver pole="+N(LargestOriginalIntervalOverReceiverPole));
            }
            text.AppendLine("Exactly repeated adjacent values="+ExactlyRepeatedAdjacentReceiverPairs+"; longest identical-value sample run="+LongestExactlyRepeatedReceiverSampleRun);
            text.AppendLine("Minimum nonzero finite adjacent receiver difference="+N(MinimumNonzeroAdjacentVoltageDifference)+" V");
            text.AppendLine(Interpretation);
            return text.ToString();
        }

        private static string N(double? value) { return value.HasValue?value.Value.ToString("R",CultureInfo.InvariantCulture):"unavailable"; }
    }
}
