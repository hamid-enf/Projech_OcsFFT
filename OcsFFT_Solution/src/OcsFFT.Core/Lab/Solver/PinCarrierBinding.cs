using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Compiler-owned numerical state, never a physical electrical
    /// capacitor or a terminal current branch.</summary>
    public sealed class PinCarrierBinding
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public NetId StateNet { get; }
        public NetId Reference { get; }
        public NetId Anode { get; }
        public NetId Cathode { get; }
        public PinCarrierLaw Law { get; }
        public PinCarrierEvaluation AcBias { get; private set; }
        public PinCarrierBinding AtAcBias(double voltage,double charge)
        {
            Law.ValidateSmallSignalBias(voltage,charge);
            var copy=new PinCarrierBinding(Owner,Anode,Cathode,Reference,Law);
            copy.AcBias=Law.Accepted(voltage,charge);
            return copy;
        }
        public PinCarrierBinding(ComponentInstanceId owner,NetId anode,NetId cathode,NetId reference,PinCarrierLaw law)
        {
            if(owner.IsEmpty||anode.IsEmpty||cathode.IsEmpty||reference.IsEmpty||law==null)
                throw new ArgumentException("PIN state binding needs owner, physical terminals, numerical reference and law.");
            Owner=owner; Anode=anode; Cathode=cathode; Reference=reference; Law=law;
            Primitive=new ComponentInstanceId("$pin.carrier."+owner.Value);
            StateNet=new NetId("$pin.state."+owner.Value);
            if(StateNet==anode||StateNet==cathode||StateNet==reference) throw new ArgumentException("PIN private state collides with a physical/reference net.");
        }
        public LabElement StateElement()
        {
            var p=ParameterSpec.Exact("PIN_numerical_charge_scale","F",Law.Model.ChargeScale.Typ,Law.Model.ChargeScale.Provenance);
            return new LabElement(Primitive,ElementKind.Capacitor,StateNet,Reference,p,pinCarrier:this);
        }
        public double Charge(MnaSystem system,double[] x)
        {
            int row=DiodeElement.RowOf(system,StateNet);
            if(row<0) throw new ArgumentException("PIN independent carrier state is missing or incorrectly selected as a datum.");
            int reference=DiodeElement.RowOf(system,Reference);
            if(reference>=0) throw new ArgumentException("PIN numerical carrier reference must be a solver datum, not a physical terminal row.");
            return x[row]*Law.Model.ChargeScale.Typ;
        }
        internal void LimitPopulationStep(MnaSystem system,double[] x,double[] increment)
        {
            int row=DiodeElement.RowOf(system,StateNet);
            if(row<0) throw new ArgumentException("PIN carrier step has no independent state row.");
            if(x[row]>=0&&increment[row]< -x[row]) increment[row]= -x[row];
        }
        internal void Stamp(MnaSystem system,double[] x,double[] residual,double[,] jacobian)
        {
            int a=DiodeElement.RowOf(system,Anode),b=DiodeElement.RowOf(system,Cathode),s=DiodeElement.RowOf(system,StateNet);
            if(s<0||s==a||s==b) throw new ArgumentException("Invalid PIN numerical state row.");
            double v=(a<0?0:x[a])-(b<0?0:x[b]);
            var evaluation=Law.Evaluate(v,Charge(system,x));
            double scale=Law.Model.ChargeScale.Typ;
            if(a>=0) residual[a]+=evaluation.TerminalAmps;
            if(b>=0) residual[b]-=evaluation.TerminalAmps;
            residual[s]-=evaluation.ChargeRate;
            if(jacobian==null) return;
            double g=evaluation.TerminalVoltageDerivative,coupling=evaluation.TerminalChargeDerivative*scale;
            if(a>=0) { jacobian[a,a]+=g; jacobian[a,s]+=coupling; }
            if(b>=0) { jacobian[b,b]+=g; jacobian[b,s]-=coupling; }
            if(a>=0&&b>=0) { jacobian[a,b]-=g; jacobian[b,a]-=g; }
            if(a>=0) jacobian[s,a]-=evaluation.RateVoltageDerivative;
            if(b>=0) jacobian[s,b]+=evaluation.RateVoltageDerivative;
            jacobian[s,s]-=evaluation.RateChargeDerivative*scale;
        }
        internal static void StampAc(IList<LabElement> elements,AcSystem system,double frequency)
        {
            foreach(var e in elements) if(e!=null&&e.Owner.Value.StartsWith("$pin.carrier.",StringComparison.Ordinal)&&e.PinCarrier==null)
                throw new ArgumentException("PIN AC numerical state lost its required carrier marker.");
            var seen=new HashSet<ComponentInstanceId>();
            foreach(var e in elements) if(e?.PinCarrier!=null)
            {
                var pin=e.PinCarrier;
                if(!seen.Add(pin.Owner)) throw new ArgumentException("Duplicate PIN AC carrier state.");
                if(pin.AcBias==null) throw new ArgumentException("PIN AC assembly requires a solved and explicitly bound carrier operating point, never a raw numerical capacitor.");
                int terminalCount=0;
                foreach(var terminal in elements) if(terminal?.Owner==pin.Owner)
                {
                    terminalCount++;
                    if(terminal.Kind!=ElementKind.Resistor||terminal.NetA!=pin.Anode||terminal.NetB!=pin.Cathode
                        ||terminal.Primary.Typ!=1/pin.AcBias.TerminalVoltageDerivative)
                        throw new ArgumentException("PIN coupled AC physical fixed-Q conductance was lost or changed.");
                }
                if(terminalCount!=1) throw new ArgumentException("PIN AC needs exactly one matched physical conductance branch.");
                PinCarrierSamplingPolicy.CheckFrequency(pin,frequency);
                int Row(NetId net)
                {
                    for(int i=0;i<system.NodeRows;i++) if(system.RowNet[i]==net) return i;
                    return -1;
                }
                int a=Row(pin.Anode),b=Row(pin.Cathode),s=Row(pin.StateNet);
                if(s<0) throw new ArgumentException("PIN AC state is absent or selected as a datum.");
                void Add(int r,int c,double value)
                {
                    if(r>=0&&c>=0) system.Real[r*system.Order+c]+=value;
                }
                if(pin.AcBias.RateChargeDerivative>=0) throw new ArgumentException("PIN AC operating point has no stable carrier relaxation pole.");
                var law=pin.AcBias; double scale=pin.Law.Model.ChargeScale.Typ;
                // Physical fixed-Q conductance is a separate resistor emitted
                // by BiasedAcCircuit. Only cross/state real derivatives here;
                // the marked state capacitor already contributes j omega Qscale.
                Add(a,s,law.TerminalChargeDerivative*scale);
                Add(b,s,-law.TerminalChargeDerivative*scale);
                Add(s,a,-law.RateVoltageDerivative);
                Add(s,b,law.RateVoltageDerivative);
                Add(s,s,-law.RateChargeDerivative*scale);
            }
        }
        public static void ValidateInventory(IList<LabElement> elements,IList<DiodeElement> diodes)
        {
            var states=new Dictionary<ComponentInstanceId,PinCarrierBinding>();
            foreach(var e in elements) if(e!=null)
            {
                if(e.Owner.Value.StartsWith("$pin.carrier.",StringComparison.Ordinal)&&e.PinCarrier==null)
                    throw new ArgumentException("PIN carrier primitive lost its required model marker.");
                if(e.PinCarrier!=null&&!states.TryAdd(e.PinCarrier.Owner,e.PinCarrier)) throw new ArgumentException("Duplicate PIN numerical carrier state.");
            }
            if(diodes!=null) foreach(var d in diodes) if(d?.Pin!=null)
            {
                if(!states.TryGetValue(d.Owner,out var state)||!ReferenceEquals(state,d.Pin))
                    throw new ArgumentException("PIN terminal branch and numerical carrier state are not the same compiled binding.");
                states.Remove(d.Owner);
            }
            if(states.Count!=0) throw new ArgumentException("Orphan numerical PIN state without its terminal carrier law.");
        }
    }
}
