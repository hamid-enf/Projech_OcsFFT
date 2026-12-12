using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Static single-quadrant CV/CC model. Enumerates the at most 3^4
    /// regulator active sets; each candidate uses the ordinary diode Newton
    /// solver and must satisfy the source's complementarity inequalities.
    /// No post-solve clipping, automatic ground, or hidden ideal-net union.</summary>
    public static class DcSupplyNetwork
    {
        public static NetId Terminal(int number,bool positive)
        { return new NetId(BreadboardPhysicalNetworkBuilder.CopperNetPrefix+"supply."+number+(positive?".p":".n")); }
        private static ParameterSpec Parameter(string name,string unit,double value,bool modelAssumption=false)
        {
            return ParameterSpec.Exact(name,unit,value,new Provenance(modelAssumption?SourceKind.Estimated:SourceKind.UserDefined,
                "Circuit Laboratory four-channel DC supply","idealized static regulator settings; not hardware accuracy",modelAssumption?100:0));
        }
        public static bool HasAttachedTips(DcPowerSupply supply)
        {
            foreach(var c in supply.Channels) if(c.Positive.HasValue||c.Negative.HasValue) return true;
            return false;
        }
        private static void AddChannel(List<LabElement> elements,CircuitGraph graph,DcSupplyChannel channel,int state,double timeSeconds)
        {
            NetId p=Terminal(channel.Number,true), n=Terminal(channel.Number,false);
            string id="$supply."+channel.Number;
            if(channel.Settings.BondNegativeToGround&&channel.Negative.HasValue)
            {
                if(graph.Ground==null) throw new InvalidOperationException("Explicit supply bond requires an existing reference net.");
                elements.Add(new LabElement(new ComponentInstanceId(id+".bond"),ElementKind.Resistor,n,graph.Ground.Id,
                    Parameter("Rbond","ohm",0.001,true)));
            }
            if(!channel.Connected) return;
            if(channel.Settings.OutputCapacitanceFarads>0)
                elements.Add(new LabElement(new ComponentInstanceId(id+".cout"),ElementKind.Capacitor,p,n,
                    Parameter("Cout","F",channel.Settings.OutputCapacitanceFarads)));
            // Finite, disclosed 1 Tohm output leakage also in OFF/reverse block.
            elements.Add(new LabElement(new ComponentInstanceId(id+".leak"),ElementKind.Resistor,p,n,Parameter("Roff","ohm",1e12,true)));
            if(state==0)
                elements.Add(new LabElement(new ComponentInstanceId(id),ElementKind.VoltageSource,p,n,null,
                    Parameter("Vset","V",channel.Settings.SetpointAt(timeSeconds)),Parameter("Rout","ohm",channel.Settings.OutputResistance)));
            else if(state==1)
                elements.Add(new LabElement(new ComponentInstanceId(id),ElementKind.CurrentSource,n,p,null,
                    Parameter("Ilimit","A",channel.Settings.CurrentLimit)));
        }
        public static OperatingPointResult Solve(CircuitGraph graph,IList<LabElement> elements,
            IList<DiodeElement> diodes,DcPowerSupply supply,Func<IList<LabElement>,OperatingPointResult> solveCandidate=null,double timeSeconds=0)
        {
            if(graph==null||elements==null||supply==null) throw new ArgumentNullException();
            if(!double.IsFinite(timeSeconds)||timeSeconds<0) throw new ArgumentException("Supply solve time must be finite and nonnegative.");
            supply.InvalidateReadbacks();
            var active=new List<DcSupplyChannel>();
            foreach(var c in supply.Channels)
            {
                if((c.Positive.HasValue&&graph.Net(Terminal(c.Number,true))==null)
                    ||(c.Negative.HasValue&&graph.Net(Terminal(c.Number,false))==null))
                    return new OperatingPointResult { FailureDetail="Supply contacts must be compiled into the physical network before solving." };
                if(c.Settings.Enabled&&c.Connected&&c.Settings.SetpointAt(timeSeconds)>c.Settings.OverVoltage)
                    c.Trip=DcSupplyTrip.OverVoltage;
                if(c.Connected&&c.Settings.Enabled&&c.Trip==DcSupplyTrip.None) active.Add(c);
            }
            // Protection can remove at most four outputs. Re-solve the actual
            // post-trip network, never label the pre-trip answer as a readback.
            for(int protectionPass=0;protectionPass<5;protectionPass++)
            {
                int combinations=1; foreach(var c in active) combinations*=3;
                OperatingPointResult accepted=null;
                int[] chosen=null;
                string lastFailure="No physically consistent regulator state.";
                for(int candidate=0;candidate<combinations;candidate++)
                {
                    int code=candidate; var states=new int[4];
                    for(int j=0;j<4;j++) states[j]=2;
                    foreach(var c in active) { states[c.Number-1]=code%3; code/=3; }
                    var work=new List<LabElement>(elements);
                    try { foreach(var c in supply.Channels) AddChannel(work,graph,c,states[c.Number-1],timeSeconds); }
                    catch(InvalidOperationException ex) { return new OperatingPointResult { FailureDetail=ex.Message }; }
                    var op=solveCandidate==null?DcAnalysis.OperatingPoint(graph,work,diodes):solveCandidate(work);
                    if(!op.Ok) { lastFailure=op.FailureDetail; continue; }
                    bool valid=true;
                    foreach(var c in active)
                    {
                        double v=op.VoltsAt(Terminal(c.Number,true))-op.VoltsAt(Terminal(c.Number,false));
                        double i=(c.Settings.SetpointAt(timeSeconds)-v)/c.Settings.OutputResistance;
                        const double tolerance=1e-7;
                        int state=states[c.Number-1];
                        if(double.IsNaN(v)||double.IsInfinity(v)
                            || (state==0&&(i < -tolerance||i>c.Settings.CurrentLimit+tolerance))
                            || (state==1&&v>c.Settings.SetpointAt(timeSeconds)-c.Settings.CurrentLimit*c.Settings.OutputResistance+tolerance)
                            || (state==2&&v<c.Settings.SetpointAt(timeSeconds)-tolerance)) { valid=false; break; }
                    }
                    if(valid) { accepted=op; chosen=states; break; }
                }
                if(accepted==null) return new OperatingPointResult { FailureDetail="DC supply active-set solve failed: "+lastFailure
                    +" A floating island needs an explicit circuit reference; outputs are not automatically grounded." };
                bool tripped=false;
                foreach(var c in active)
                {
                    double v=accepted.VoltsAt(Terminal(c.Number,true))-accepted.VoltsAt(Terminal(c.Number,false));
                    if(v < -1e-7)
                        return new OperatingPointResult { FailureDetail="Reverse-polarity drive at CH "+c.Number
                            +" is outside this single-quadrant model. No reverse clamp or damage model is implemented." };
                    if(v>c.Settings.OverVoltage+1e-7) { c.Trip=DcSupplyTrip.OverVoltage; tripped=true; }
                    else if(chosen[c.Number-1]==1&&c.Settings.TripOnOverCurrent)
                    { c.Trip=DcSupplyTrip.OverCurrent; tripped=true; }
                }
                if(tripped) { active.RemoveAll(c=>c.Trip!=DcSupplyTrip.None); continue; }
                foreach(var c in supply.Channels)
                {
                    if(!c.Connected) { c.Mode=DcSupplyMode.Disconnected; continue; }
                    c.MeasuredVoltage=accepted.VoltsAt(Terminal(c.Number,true))-accepted.VoltsAt(Terminal(c.Number,false));
                    int state=chosen[c.Number-1];
                    c.Mode=c.Trip!=DcSupplyTrip.None ? DcSupplyMode.Tripped : !c.Settings.Enabled ? DcSupplyMode.Off
                        : state==0 ? DcSupplyMode.CV : state==1 ? DcSupplyMode.CC : DcSupplyMode.ReverseBlocked;
                    c.MeasuredCurrent=(c.Mode==DcSupplyMode.CV ? (c.Settings.SetpointAt(timeSeconds)-c.MeasuredVoltage)/c.Settings.OutputResistance
                        : c.Mode==DcSupplyMode.CC ? c.Settings.CurrentLimit : 0)-c.MeasuredVoltage/1e12;
                    c.HasReadback=true;
                }
                return accepted;
            }
            return new OperatingPointResult { FailureDetail="Supply protection did not settle." };
        }
    }
}
