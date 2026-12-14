using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceEvaluation
    {
        private readonly DeviceDual[] _currents;
        private readonly DeviceDual[] _charges;
        private readonly DeviceDual[] _auxiliary;
        public IReadOnlyList<DeviceDual> Currents => Array.AsReadOnly(_currents);
        public IReadOnlyList<DeviceDual> Charges => Array.AsReadOnly(_charges);
        public IReadOnlyList<DeviceDual> AuxiliaryResiduals => Array.AsReadOnly(_auxiliary);
        public string Region { get; }
        public bool UsesExponentialContinuation { get; }
        public double ConductionPowerWatts { get; }
        public double ChargeSumCoulombs => _charges.Sum(q=>q.Value);
        internal DeviceEvaluation(DeviceDual[] voltage,DeviceDual[] currents,DeviceDual[] charges,DeviceDual[] auxiliary,string region,bool continuation)
        {
            if(voltage.Length!=3||currents.Length!=3||charges.Length!=3) throw new ArgumentException("Three external terminals required.");
            _currents=(DeviceDual[])currents.Clone();
            _charges=(DeviceDual[])charges.Clone();
            _auxiliary=(DeviceDual[])auxiliary.Clone();
            Region=region;
            UsesExponentialContinuation=continuation;
            ConductionPowerWatts=Enumerable.Range(0,3).Sum(i=>voltage[i].Value*currents[i].Value);
            CheckConservation(_currents,"current");
            CheckConservation(_charges,"charge");
            if(!double.IsFinite(ConductionPowerWatts)) throw new ArithmeticException("Nonfinite device terminal power.");
        }
        private static void CheckConservation(DeviceDual[] values,string name)
        {
            double sum=values.Sum(v=>v.Value),scale=values.Sum(v=>Math.Abs(v.Value));
            if(Math.Abs(sum)>1e-24+scale*1e-12) throw new ArithmeticException("Constitutive terminal "+name+" does not conserve.");
            for(int j=0;j<values[0].Dimension;j++)
            {
                double derivative=values.Sum(v=>v.Derivative(j));
                double norm=values.Sum(v=>Math.Abs(v.Derivative(j)));
                if(Math.Abs(derivative)>1e-24+norm*1e-12) throw new ArithmeticException("Constitutive differential "+name+" does not conserve.");
            }
        }
        public double[] CurrentValues() => _currents.Select(c=>c.Value).ToArray();
        public double[] ChargeValues() => _charges.Select(c=>c.Value).ToArray();
    }
    public static partial class DeviceLaws
    {
        public static DeviceEvaluation Evaluate(DeviceDefinition model,double[] terminalVolts,double[] auxiliary,double[] priorAuxiliary,double stepSeconds,bool dc)
        {
            if(model==null||terminalVolts==null||terminalVolts.Length!=3||terminalVolts.Any(v=>!double.IsFinite(v)))
                throw new ArgumentException("Finite three-terminal device voltage vector required.");
            if(auxiliary==null||auxiliary.Length!=model.AuxiliaryCount||priorAuxiliary==null||priorAuxiliary.Length!=model.AuxiliaryCount)
                throw new ArgumentException("Complete retained auxiliary transport state required.");
            if(auxiliary.Any(v=>!double.IsFinite(v))||priorAuxiliary.Any(v=>!double.IsFinite(v))) throw new ArgumentException("Finite carrier state required.");
            if(!dc) DeviceRules.Range(stepSeconds,"accepted step",1e-12,10);
            int dimension=3+model.AuxiliaryCount;
            var v=Enumerable.Range(0,3).Select(i=>DeviceDual.Variable(terminalVolts[i],i,dimension)).ToArray();
            var state=Enumerable.Range(0,auxiliary.Length).Select(i=>DeviceDual.Variable(auxiliary[i],3+i,dimension)).ToArray();
            switch(model.Family)
            {
                case DeviceFamily.Bipolar: return Bipolar(model,v);
                case DeviceFamily.Mosfet: return Mosfet(model,v);
                case DeviceFamily.Igbt: return Igbt(model,v,state,priorAuxiliary,stepSeconds,dc);
                default: throw new ArgumentException("No executable constitutive law for this family.");
            }
        }
        internal static DeviceDual Junction(DeviceDefinition model,DeviceDual voltage)
        {
            double thermal=8.617333262145e-5*model.Value("temperatureK")*model.Value("junctionEmission");
            return DeviceDual.JunctionExpm1(voltage/thermal,model.Value("junctionContinuation"))*model.Value("junctionSaturationA");
        }
        internal static bool Continued(DeviceDefinition model,params DeviceDual[] voltage)
        {
            double thermal=8.617333262145e-5*model.Value("temperatureK")*model.Value("junctionEmission");
            return voltage.Any(v=>v.Value/thermal>model.Value("junctionContinuation"));
        }
        internal static DeviceDual[] Zeros(int dimension)
        {
            return Enumerable.Range(0,3).Select(i=>DeviceDual.Constant(0,dimension)).ToArray();
        }
        internal static void Pair(DeviceDual[] entries,int a,int b,DeviceDual value)
        {
            entries[a]=entries[a]+value;
            entries[b]=entries[b]-value;
        }
        internal static DeviceDual Channel(DeviceDual gateOverdrive,DeviceDual channelVolts,double beta)
        {
            if(gateOverdrive.Value<=0||channelVolts.Value<=0) return DeviceDual.Constant(0,gateOverdrive.Dimension);
            if(channelVolts.Value<gateOverdrive.Value)
                return beta*(gateOverdrive*channelVolts-.5*channelVolts*channelVolts);
            return .5*beta*gateOverdrive*gateOverdrive;
        }
        public static void RequireAcceptedValidity(DeviceDefinition model,double[] terminalVolts,DeviceEvaluation evaluation,double[] auxiliary)
        {
            double span=terminalVolts.Max()-terminalVolts.Min();
            if(span>model.Value("maximumAbsTerminalVolts")) throw new InvalidOperationException("Accepted device terminal span exceeds declared model validity, not a breakdown calculation.");
            if(evaluation.Currents.Any(c=>Math.Abs(c.Value)>model.Value("maximumAbsCurrent")))
                throw new InvalidOperationException("Accepted conduction current exceeds declared model validity; no safe operating area inferred.");
            if(auxiliary.Any(q=>q< -1e-10)) throw new InvalidOperationException("Negative accepted stored-carrier state refused.");
            if(evaluation.UsesExponentialContinuation)
                throw new InvalidOperationException("Newton converged only on the exponential numerical continuation; physical junction law publication refused.");
        }
    }
}
