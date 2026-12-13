using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopePassiveRelaxationKind { CapacitorWithResistiveTheveninDrive, SeriesInductorLoop }

    /// <summary>User-declared ideal one-state comparison circuit. Values are
    /// independent assumptions, not read from a selected component or inferred
    /// from the waveform. The source must be constant over the decay interval.</summary>
    public sealed class ScopePassiveRelaxationRequest
    {
        public ScopePassiveRelaxationKind Kind { get; }
        public double SourceResistanceOhms { get; }
        public double? LoadResistanceOhms { get; }
        public double StorageValueSi { get; }
        public string StorageUnit { get { return Kind==ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive?"F":"H"; } }
        public string Topology { get; }
        public ScopePassiveRelaxationRequest(ScopePassiveRelaxationKind kind,double sourceResistanceOhms,double? loadResistanceOhms,double storageValueSi)
        {
            if(!Enum.IsDefined(typeof(ScopePassiveRelaxationKind),kind)) throw new ArgumentException("Select an explicit ideal RC or RL reference topology.");
            if(!double.IsFinite(sourceResistanceOhms)||sourceResistanceOhms<=0
                ||!double.IsFinite(storageValueSi)||storageValueSi<=0)
                throw new ArgumentException("Declared source/series resistance and capacitance/inductance must be positive finite SI values.");
            if(loadResistanceOhms.HasValue&&(!double.IsFinite(loadResistanceOhms.Value)||loadResistanceOhms.Value<=0))
                throw new ArgumentException("Declared load resistance must be positive finite ohms; blank means absent, not zero.");
            Kind=kind;
            SourceResistanceOhms=sourceResistanceOhms;
            LoadResistanceOhms=loadResistanceOhms;
            StorageValueSi=storageValueSi;
            Topology=kind==ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive
                ?"Ideal constant voltage source through Rs to ideal C; optional Rload in parallel with C. Receiver measures capacitor node without adding impedance or filtering. tau=(Rs parallel Rload)*C; absent Rload gives Rs*C."
                :"Ideal constant source drives one ideal L in a series loop with Rs and optional series Rload. Receiver observes a quantity with the same ideal homogeneous pole, without added dynamics. tau=L/(Rs+Rload); absent Rload gives L/Rs.";
        }
    }

    public sealed class ScopePassiveRelaxationReference
    {
        public ScopePassiveRelaxationRequest Request { get; }
        public bool TheoreticalTimeConstantAvailable { get; }
        public double? EffectiveResistanceOhms { get; }
        public double? TheoreticalTimeConstantSeconds { get; }
        public double? FittedToTheoreticalTimeConstantRatio { get; }
        public double? RelativeFittedTimeConstantDifference { get; }
        public double? ActualSelectedSpanInTheoreticalTimeConstants { get; }
        public double? LargestOriginalStepOverTheoreticalTimeConstant { get; }
        public double? TheoreticalLogChangeOverActualSpan { get; }
        public double? FittedMinusTheoreticalLogChange { get; }
        public string Availability { get; }
        public string Interpretation { get; }="Independent user-declared ideal RC/RL comparison only; NOT inferred topology, component value extraction or a manufacturer-calibrated reference. Source and load resistance values must include the intended effective circuit resistance; no hidden generator/probe/parasitic/winding resistance is added. RC load is shunt, RL load is series as explicitly labelled. Linear constant parameters, one energy-storage state, constant excitation and no extra receiver dynamics are assumptions, not verified circuit facts. Time-constant disagreement may reflect target choice, coupling, bandwidth, loading, additional poles, nonlinearities, noise or integration error. Agreement alone does not validate those assumptions. No pass/fail tolerance is invented.";

        public ScopePassiveRelaxationReference(ScopeExponentialFit fit,ScopePassiveRelaxationRequest request)
        {
            if(fit==null) throw new ArgumentNullException(nameof(fit));
            Request=request??throw new ArgumentNullException(nameof(request));
            double resistance=request.SourceResistanceOhms;
            if(request.LoadResistanceOhms.HasValue)
            {
                double load=request.LoadResistanceOhms.Value;
                if(request.Kind==ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive)
                {
                    double smaller=Math.Min(resistance,load),larger=Math.Max(resistance,load);
                    resistance=smaller/(1+smaller/larger);
                }
                else resistance+=load;
            }
            if(!double.IsFinite(resistance)||resistance<=0)
            { Availability="Declared effective resistance cannot be represented as finite positive ohms."; return; }
            EffectiveResistanceOhms=resistance;
            double tau=request.Kind==ScopePassiveRelaxationKind.CapacitorWithResistiveTheveninDrive
                ?resistance*request.StorageValueSi:request.StorageValueSi/resistance;
            if(!double.IsFinite(tau)||tau<=0)
            { Availability="Declared ideal relaxation time underflows or overflows finite positive seconds."; return; }
            TheoreticalTimeConstantSeconds=tau;
            TheoreticalTimeConstantAvailable=true;
            if(fit.ActualDurationSeconds>0)
            {
                double span=fit.ActualDurationSeconds/tau;
                if(double.IsFinite(span))
                {
                    ActualSelectedSpanInTheoreticalTimeConstants=span;
                    TheoreticalLogChangeOverActualSpan=-span;
                    if(fit.LogChangeOverActualSpan.HasValue)
                    {
                        double difference=fit.LogChangeOverActualSpan.Value+span;
                        if(double.IsFinite(difference)) FittedMinusTheoreticalLogChange=difference;
                    }
                }
            }
            if(fit.MaximumOriginalIntervalSeconds.HasValue)
            {
                double step=fit.MaximumOriginalIntervalSeconds.Value/tau;
                if(double.IsFinite(step)) LargestOriginalStepOverTheoreticalTimeConstant=step;
            }
            if(fit.Available)
            {
                double ratio=fit.TimeConstantSeconds.Value/tau;
                if(double.IsFinite(ratio))
                {
                    FittedToTheoreticalTimeConstantRatio=ratio;
                    RelativeFittedTimeConstantDifference=ratio-1;
                }
                Availability="Declared ideal time constant available; comparison is conditional on explicit topology/target/receiver assumptions, not a validation verdict.";
            }
            else Availability="Declared ideal time constant available, but the primary receiver decay fit is refused; no fitted/theoretical agreement is asserted.";
        }

        public string Describe()
        {
            var text=new System.Text.StringBuilder("DECLARED IDEAL PASSIVE REFERENCE · not circuit identification\n");
            text.AppendLine(Request.Topology);
            text.AppendLine("Rs="+Number(Request.SourceResistanceOhms)+" ohm; Rload="+Number(Request.LoadResistanceOhms)+" ohm (unavailable means absent)");
            text.AppendLine("Declared storage="+Number(Request.StorageValueSi)+" "+Request.StorageUnit+"; effective resistance="+Number(EffectiveResistanceOhms)+" ohm");
            text.AppendLine("Declared ideal tau="+Number(TheoreticalTimeConstantSeconds)+" s; fitted/theoretical tau="+Number(FittedToTheoreticalTimeConstantRatio));
            text.AppendLine("Relative fitted tau difference="+Number(RelativeFittedTimeConstantDifference)+"; not a calibrated relative error");
            text.AppendLine("Actual selected span/theoretical tau="+Number(ActualSelectedSpanInTheoreticalTimeConstants));
            text.AppendLine("Largest original interval/theoretical tau="+Number(LargestOriginalStepOverTheoreticalTimeConstant));
            text.AppendLine("Theoretical log-error change over selected span="+Number(TheoreticalLogChangeOverActualSpan));
            text.AppendLine("Fitted minus theoretical log-error change="+Number(FittedMinusTheoreticalLogChange));
            text.AppendLine(Availability);
            text.AppendLine(Interpretation);
            return text.ToString();
        }

        private static string Number(double? value)
        { return value.HasValue?value.Value.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"unavailable"; }
    }
}
