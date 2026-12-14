using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MuxGateScale
    {
        public bool Commanded { get; }
        public double HighSiemens { get; }
        public double LowSiemens { get; }
        public double GroundedPlateFarads { get; }
        public double GroundedPlateSeconds => GroundedPlateFarads/(HighSiemens+LowSiemens);
        public double ConditionalDcGate { get; }
        public double StepOverScale { get; }
        public double BackwardEulerDecay { get; }
        public double ContinuousDecay { get; }
        public double DecayDifference => BackwardEulerDecay-ContinuousDecay;
        internal MuxGateScale(AnalogMultiplexerModel model,bool commanded,double supply,double step)
        {
            Commanded=commanded;
            HighSiemens=1/model.V(commanded?"gateOnOhms":"gateOffOhms");
            LowSiemens=1/model.V(commanded?"gateOffOhms":"gateOnOhms");
            GroundedPlateFarads=model.V("gateFarads")+2*model.V("feedthroughFarads");
            ConditionalDcGate=HighSiemens*supply/(HighSiemens+LowSiemens);
            StepOverScale=step/GroundedPlateSeconds;
            BackwardEulerDecay=1/(1+StepOverScale);
            ContinuousDecay=Math.Exp(-StepOverScale);
        }
    }
    public sealed class MuxGateTimeScales
    {
        public IReadOnlyList<MuxGateScale> Modes { get; }
        public double AssumedSupply { get; }
        public double AssumedStep { get; }
        public double BaseCapScale { get; }
        public MuxGateTimeScales(AnalogMultiplexerModel model,double supply,double step)
        {
            if(model==null||!double.IsFinite(supply)||supply<0||supply>model.V("maximumSupply")||!double.IsFinite(step)||step<=0||step>model.V("maximumStep")) throw new ArgumentException("Explicit supported supply and positive model-capped separate coefficient step required.");
            AssumedSupply=supply;
            AssumedStep=step;
            BaseCapScale=model.V("gateOnOhms")*model.V("gateFarads");
            Modes=Array.AsReadOnly(new[] {new MuxGateScale(model,false,supply,step),new MuxGateScale(model,true,supply,step)});
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate conditional scalar gate time coefficients\n");
            text.AppendLine("Explicit held supply "+N(AssumedSupply)+" V; step "+N(AssumedStep)+" s; base-cap/on-driver product "+N(BaseCapScale)+" s");
            foreach(var mode in Modes)
            {
                text.AppendLine("Commanded "+mode.Commanded);
                text.AppendLine("Rail high/low conductance "+N(mode.HighSiemens)+" / "+N(mode.LowSiemens)+" S");
                text.AppendLine("Grounded external-plate conditional total C "+N(mode.GroundedPlateFarads)+" F");
                text.AppendLine("Conditional time coefficient "+N(mode.GroundedPlateSeconds)+" s");
                text.AppendLine("Conditional steady gate "+N(mode.ConditionalDcGate)+" V");
                text.AppendLine("dt/tau "+N(mode.StepOverScale)+"; scalar BE/continuous decay "+N(mode.BackwardEulerDecay)+" / "+N(mode.ContinuousDecay)+"; difference "+N(mode.DecayDifference));
            }
            text.AppendLine("These coefficients assume all external capacitor plates held fixed, and supply held at the explicitly supplied value. They are not whole-network poles: finite external source/load impedance, COM storage, signal-dependent conduction and thermal feedback can alter coupled settling. The steady gate is a conditional resistor divider, not a state forced into the actual trajectory. BE decay comparison is an analytic discretization illustration for a fixed scalar RC; no runtime trajectory is generated, extrapolated or accepted here. Both gate-driver rail paths remain finite, so the conditional high gate is slightly below supply and conditional low gate slightly above zero.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("commanded,high_S,low_S,conditional_C_F,conditional_tau_s,conditional_DC_gate_V,dt_over_tau,BE_decay,continuous_decay,decay_difference\n");
            foreach(var p in Modes) text.AppendLine(string.Join(",",p.Commanded?"1":"0",N(p.HighSiemens),N(p.LowSiemens),N(p.GroundedPlateFarads),N(p.GroundedPlateSeconds),N(p.ConditionalDcGate),N(p.StepOverScale),N(p.BackwardEulerDecay),N(p.ContinuousDecay),N(p.DecayDifference)));
            return text.ToString();
        }
    }
}
