using System;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class OperationalAmplifierModel
    {
        public string Id { get; }
        public double DcOpenLoopGain { get; }
        public double DominantPoleHz { get; }
        public double SlewVoltsPerSecond { get; }
        public double OutputOhms { get; }
        public double OutputLimitAmps { get; }
        public double InputDifferentialOhms { get; }
        public double InputOffsetVolts { get; }
        public double QuiescentAmps { get; }
        public double MinimumSupplyVolts { get; }
        public double MaximumSupplyVolts { get; }
        public double OutputHeadroomVolts { get; }
        public double InputHeadroomVolts { get; }
        public Provenance Provenance { get; }
        public OperationalAmplifierModel(string id,double dcGain,double poleHz,double slew,double outputOhms,double outputLimit,double differentialOhms,
            double offsetVolts,double quiescentAmps,double minimumSupply,double maximumSupply,double outputHeadroom,double inputHeadroom,Provenance provenance)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||string.IsNullOrWhiteSpace(provenance?.Reference)) throw new ArgumentException("Attributed general operational-amplifier macro required.");
            Bound(dcGain,1,1e8);
            Bound(poleHz,.001,1e8);
            Bound(slew,1,1e12);
            Bound(outputOhms,.001,1e6);
            Bound(outputLimit,1e-9,100);
            Bound(differentialOhms,1,1e15);
            Bound(offsetVolts,-1,1);
            Bound(quiescentAmps,0,1);
            Bound(minimumSupply,.5,100);
            Bound(maximumSupply,minimumSupply,200);
            Bound(outputHeadroom,0,minimumSupply*.49);
            Bound(inputHeadroom,0,minimumSupply*.49);
            Id=id;
            DcOpenLoopGain=dcGain;
            DominantPoleHz=poleHz;
            SlewVoltsPerSecond=slew;
            OutputOhms=outputOhms;
            OutputLimitAmps=outputLimit;
            InputDifferentialOhms=differentialOhms;
            InputOffsetVolts=offsetVolts;
            QuiescentAmps=quiescentAmps;
            MinimumSupplyVolts=minimumSupply;
            MaximumSupplyVolts=maximumSupply;
            OutputHeadroomVolts=outputHeadroom;
            InputHeadroomVolts=inputHeadroom;
            Provenance=provenance;
        }
        private static void Bound(double value,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum) throw new ArgumentException("Finite bounded op-amp macro coefficient required.");
        }
        public void RequireRails(double positive,double negative)
        {
            if(!double.IsFinite(positive)||!double.IsFinite(negative)||Math.Abs(positive)>200||Math.Abs(negative)>200||positive-negative<MinimumSupplyVolts||positive-negative>MaximumSupplyVolts)
                throw new ArgumentException("Explicit op-amp rails must lie inside supported supply span.");
        }
        public double Target(double plus,double minus,double positiveRail,double negativeRail)
        {
            RequireRails(positiveRail,negativeRail);
            double centre=(positiveRail+negativeRail)*.5,half=(positiveRail-negativeRail)*.5-OutputHeadroomVolts;
            return centre+half*Math.Tanh(DcOpenLoopGain*(plus-minus+InputOffsetVolts)/half);
        }
        public double OutputCurrent(double internalVolts,double outputVolts)
        {
            return OutputLimitAmps*Math.Tanh((internalVolts-outputVolts)/(OutputOhms*OutputLimitAmps));
        }
        public double StateRate(double internalVolts,double plus,double minus,double positive,double negative)
        {
            return Math.Clamp(2*Math.PI*DominantPoleHz*(Target(plus,minus,positive,negative)-internalVolts),-SlewVoltsPerSecond,SlewVoltsPerSecond);
        }
        public static OperationalAmplifierModel Educational()
        {
            return new OperationalAmplifierModel("amplifier.opamp.educational",100000,10,500000,30,.02,1e7,0,.001,5,30,1,1,
                new Provenance(SourceKind.UserDefined,"Educational single-pole general op-amp, smooth output saturation and current compliance; not a manufacturer transfer function or qualified ordering code"));
        }
        public string Describe()
        {
            return Id+": finite DC open-loop gain "+DcOpenLoopGain+", dominant pole "+DominantPoleHz+" Hz, internal-state slew boundary "+SlewVoltsPerSecond+
                " V/s, output R "+OutputOhms+" ohm and smooth current compliance "+OutputLimitAmps+" A. Finite differential input resistance and explicit offset. Actual supply rails determine saturation and common-mode refusal. "+
                "Not an instrumentation amplifier, comparator or high-speed multipole model. No noise, CMRR, PSRR, input protection, phase reversal, thermal feedback, capacitive-load stability or recovery calibration. Internal signal-state voltage is a macro state, not a claimed physical stored-energy capacitor. "+Provenance;
        }
    }
}
