using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OperationalAmplifierSample
    {
        public double Seconds { get; internal set; }
        public double InputSourceVolts { get; internal set; }
        public double PlusVolts { get; internal set; }
        public double MinusVolts { get; internal set; }
        public double OutputVolts { get; internal set; }
        public double InternalVolts { get; internal set; }
        public double OutputAmps { get; internal set; }
        public double PositiveSupplyAmps { get; internal set; }
        public double NegativeSupplyAmps { get; internal set; }
        public double DifferentialInputAmps { get; internal set; }
        public double SupplyDeliveredWatts { get; internal set; }
        public double InputDeliveredWatts { get; internal set; }
        public double ExternalResistorWatts { get; internal set; }
        public double MacroDissipationWatts { get; internal set; }
        public double CircuitPowerResidualWatts { get; internal set; }
        public double OutputKclResidualAmps { get; internal set; }
        public double StateEquationResidualVolts { get; internal set; }
        public bool SlewLimited { get; internal set; }
        public bool NearCurrentCompliance { get; internal set; }
    }
    public sealed class OperationalAmplifierFixture
    {
        public OperationalAmplifierModel Model { get; }
        public double PositiveRail { get; }
        public double NegativeRail { get; }
        public double SourceOhms { get; }
        public double FeedbackOhms { get; }
        public double GroundOhms { get; }
        public double LoadOhms { get; }
        public double OffsetVolts { get; }
        public double PeakVolts { get; }
        public double FrequencyHz { get; }
        public OperationalAmplifierFixture(OperationalAmplifierModel model,double positiveRail,double negativeRail,double sourceOhms,double feedbackOhms,double groundOhms,double loadOhms,double offsetVolts,double peakVolts,double frequencyHz)
        {
            Model=model??throw new ArgumentNullException(nameof(model));
            model.RequireRails(positiveRail,negativeRail);
            foreach(double r in new[] {sourceOhms,feedbackOhms,groundOhms,loadOhms}) if(!double.IsFinite(r)||r<.001||r>1e12) throw new ArgumentException("Explicit finite bounded op-amp fixture resistances required.");
            if(!double.IsFinite(offsetVolts)||!double.IsFinite(peakVolts)||peakVolts<0||Math.Abs(offsetVolts)+peakVolts>100
                ||!double.IsFinite(frequencyHz)||frequencyHz<=0||frequencyHz>1e8) throw new ArgumentException("Bounded sinusoidal op-amp source required.");
            if(negativeRail>=0||positiveRail<=0) throw new ArgumentException("This explicit grounded feedback/load fixture requires rails that straddle 0 V; no hidden virtual midrail supplied.");
            PositiveRail=positiveRail;
            NegativeRail=negativeRail;
            SourceOhms=sourceOhms;
            FeedbackOhms=feedbackOhms;
            GroundOhms=groundOhms;
            LoadOhms=loadOhms;
            OffsetVolts=offsetVolts;
            PeakVolts=peakVolts;
            FrequencyHz=frequencyHz;
        }
        public double InputAt(double seconds) => OffsetVolts+PeakVolts*Math.Sin(2*Math.PI*FrequencyHz*seconds);
        private readonly struct InputNodes
        {
            public double Plus { get; }
            public double Minus { get; }
            public InputNodes(double plus,double minus)
            {
                Plus=plus;
                Minus=minus;
            }
        }
        private InputNodes Inputs(double source,double output)
        {
            double gs=1/SourceOhms,gd=1/Model.InputDifferentialOhms,gf=1/FeedbackOhms,gg=1/GroundOhms;
            double a=gs+gd,b=gd+gf+gg,det=a*b-gd*gd;
            return new InputNodes((gs*source*b+gd*gf*output)/det,(a*gf*output+gd*gs*source)/det);
        }
        private double OutputFor(double source,double state)
        {
            double lo=NegativeRail,hi=PositiveRail;
            double Residual(double output)
            {
                var input=Inputs(source,output);
                return output/LoadOhms+(output-input.Minus)/FeedbackOhms-Model.OutputCurrent(state,output);
            }
            if(Residual(lo)>0||Residual(hi)<0) throw new InvalidOperationException("No supported output equilibrium inside actual supply rails; external overdrive is outside this macro.");
            for(int iteration=0;iteration<80;iteration++)
            {
                double mid=lo+(hi-lo)*.5;
                if(Residual(mid)>0) hi=mid; else lo=mid;
            }
            return lo+(hi-lo)*.5;
        }
        private OperationalAmplifierSample Solve(double time,double previous,double step,bool equilibrium)
        {
            double source=InputAt(time),lo=NegativeRail+Model.OutputHeadroomVolts,hi=PositiveRail-Model.OutputHeadroomVolts;
            double Residual(double state)
            {
                double output=OutputFor(source,state);
                var input=Inputs(source,output);
                return equilibrium?state-Model.Target(input.Plus,input.Minus,PositiveRail,NegativeRail):
                    state-previous-step*Model.StateRate(state,input.Plus,input.Minus,PositiveRail,NegativeRail);
            }
            if(Residual(lo)>1e-10||Residual(hi)<-1e-10) throw new InvalidOperationException("Op-amp internal state residual not bracketed.");
            for(int iteration=0;iteration<75;iteration++)
            {
                double mid=lo+(hi-lo)*.5;
                if(Residual(mid)>0) hi=mid; else lo=mid;
            }
            double u=lo+(hi-lo)*.5,v=OutputFor(source,u);
            var nodes=Inputs(source,v);
            if(nodes.Plus<NegativeRail+Model.InputHeadroomVolts||nodes.Plus>PositiveRail-Model.InputHeadroomVolts
                ||nodes.Minus<NegativeRail+Model.InputHeadroomVolts||nodes.Minus>PositiveRail-Model.InputHeadroomVolts)
                throw new InvalidOperationException("Actual input common-mode exceeds macro support; phase reversal/clamp behavior is Unknown.");
            double current=Model.OutputCurrent(u,v),inputCurrent=(nodes.Plus-nodes.Minus)/Model.InputDifferentialOhms;
            double pos=Model.QuiescentAmps+Math.Max(current,0),neg=-Model.QuiescentAmps+Math.Min(current,0);
            double supplies=PositiveRail*pos+NegativeRail*neg;
            double inputPower=source*(source-nodes.Plus)/SourceOhms;
            double external=(source-nodes.Plus)*(source-nodes.Plus)/SourceOhms+(v-nodes.Minus)*(v-nodes.Minus)/FeedbackOhms+
                nodes.Minus*nodes.Minus/GroundOhms+v*v/LoadOhms;
            double inputHeat=inputCurrent*inputCurrent*Model.InputDifferentialOhms;
            double dissipation=supplies+inputHeat-v*current;
            double kcl=current-v/LoadOhms-(v-nodes.Minus)/FeedbackOhms;
            double powerResidual=supplies+inputPower-external-dissipation;
            if(dissipation< -1e-12||Math.Abs(powerResidual)>1e-10+1e-7*(Math.Abs(supplies)+Math.Abs(inputPower)))
                throw new InvalidOperationException("Op-amp supply/input/output circuit power bookkeeping failed.");
            double unrestricted=2*Math.PI*Model.DominantPoleHz*(Model.Target(nodes.Plus,nodes.Minus,PositiveRail,NegativeRail)-u);
            return new OperationalAmplifierSample {
                Seconds=time,InputSourceVolts=source,PlusVolts=nodes.Plus,MinusVolts=nodes.Minus,OutputVolts=v,InternalVolts=u,OutputAmps=current,
                PositiveSupplyAmps=pos,NegativeSupplyAmps=neg,DifferentialInputAmps=inputCurrent,SupplyDeliveredWatts=supplies,InputDeliveredWatts=inputPower,
                ExternalResistorWatts=external,MacroDissipationWatts=dissipation,CircuitPowerResidualWatts=powerResidual,OutputKclResidualAmps=kcl,
                StateEquationResidualVolts=Residual(u),SlewLimited=Math.Abs(unrestricted)>=Model.SlewVoltsPerSecond,NearCurrentCompliance=Math.Abs(current)>=.95*Model.OutputLimitAmps
            };
        }
        public OperationalAmplifierRun Run(double maximumStep,double duration,CancellationToken cancellation=default(CancellationToken))
        {
            if(!double.IsFinite(maximumStep)||!double.IsFinite(duration)||maximumStep<=0||duration<maximumStep||duration>10||maximumStep>1/FrequencyHz/32
                ||Math.Ceiling(duration/maximumStep)>8000) throw new ArgumentException("Supported op-amp fixture step <= source period/32, positive duration and at most 8000 intervals required.");
            var samples=new List<OperationalAmplifierSample> {Solve(0,0,0,true)};
            double t=0,state=samples[0].InternalVolts;
            while(t<duration)
            {
                cancellation.ThrowIfCancellationRequested();
                if(samples.Count>8001) throw new InvalidOperationException("Op-amp accepted sample budget exhausted.");
                double next=Math.Min(duration,t+maximumStep);
                var sample=Solve(next,state,next-t,false);
                samples.Add(sample);
                state=sample.InternalVolts;
                t=next;
            }
            return new OperationalAmplifierRun(this,maximumStep,samples);
        }
    }
    public sealed class OperationalAmplifierRun
    {
        public OperationalAmplifierFixture Fixture { get; }
        public double MaximumStep { get; }
        public IReadOnlyList<OperationalAmplifierSample> Samples { get; }
        internal OperationalAmplifierRun(OperationalAmplifierFixture fixture,double step,List<OperationalAmplifierSample> samples)
        {
            Fixture=fixture;
            MaximumStep=step;
            Samples=samples.AsReadOnly();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Noninverting resistive-feedback fixture; one implicit BE internal macro state. No claimed physical state-capacitor energy.\ntime_s,input_source_V,plus_V,minus_V,output_V,internal_V,output_A,Vpos_A,Vneg_A,differential_input_A,supply_W,input_W,external_heat_W,macro_heat_W,power_residual_W,output_KCL_A,state_residual_V,slew_limited,near_current_compliance\n");
            foreach(var s in Samples)
                text.Append(string.Join(",",new[] {s.Seconds,s.InputSourceVolts,s.PlusVolts,s.MinusVolts,s.OutputVolts,s.InternalVolts,s.OutputAmps,s.PositiveSupplyAmps,s.NegativeSupplyAmps,
                    s.DifferentialInputAmps,s.SupplyDeliveredWatts,s.InputDeliveredWatts,s.ExternalResistorWatts,s.MacroDissipationWatts,s.CircuitPowerResidualWatts,s.OutputKclResidualAmps,s.StateEquationResidualVolts}.Select(N)))
                    .Append(',').Append(s.SlewLimited?"true":"false").Append(',').Append(s.NearCurrentCompliance?"true":"false").AppendLine();
            return text.ToString();
        }
        public string Describe()
        {
            return Fixture.Model.Describe()+"\nActual closed-loop resistive source/feedback/load solve at "+Samples.Count+" accepted endpoints. Ideal infinite-gain nominal feedback factor suggests gain "+
                N(1+Fixture.FeedbackOhms/Fixture.GroundOhms)+", but all outputs use the finite input/output and dynamic nonlinear macro. Peak sampled |output| "+N(Samples.Max(s=>Math.Abs(s.OutputVolts)))+
                " V; slew-limited endpoints "+Samples.Count(s=>s.SlewLimited)+"; endpoints near current compliance "+Samples.Count(s=>s.NearCurrentCompliance)+
                "; maximum circuit power residual "+N(Samples.Max(s=>Math.Abs(s.CircuitPowerResidualWatts)))+" W. Supply current uses explicit class-B load sourcing/sinking plus quiescent rail current; macro heat is bookkeeping for this assumed stage, not thermally calibrated silicon loss. Model remains standalone workbench-only, not a generic two-pin project substitution.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
