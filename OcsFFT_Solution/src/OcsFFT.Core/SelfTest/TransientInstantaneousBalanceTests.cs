using System;
using System.Collections.Generic;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransientInstantaneousBalanceTests
    {
        private static readonly NetId G=new NetId("balance.g");
        private static readonly NetId A=new NetId("balance.a");
        private static readonly NetId B=new NetId("balance.b");
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"accepted instantaneous balance fixture")); }
        private static CircuitGraph Graph()
        { var graph=new CircuitGraph(); graph.AddNet(G,true); graph.AddNet(A,false); graph.AddNet(B,false); return graph; }

        internal static void Run()
        {
            CurrentSourcePowerSign();
            UnknownInitialCapacitorCurrent();
            DiodePowerClosure();
            ScaledCancellation();
            ImmutablePublicationAndExport();
        }

        private static void CurrentSourcePowerSign()
        {
            var graph=new CircuitGraph(); graph.AddNet(G,true); graph.AddNet(A,false);
            var elements=new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("balance.i"),ElementKind.CurrentSource,G,A,null,P("I","A",.001)),
                new LabElement(new ComponentInstanceId("balance.r"),ElementKind.Resistor,A,G,P("R","ohm",1000))
            };
            var session=new TransientSession(elements,graph,null,1e-4,.001,capacity:32);
            session.Play(); session.Advance(20); var run=session.Snapshot(); var audit=run.InstantaneousBalance;
            SelfTestHost.Check(run.Ok&&audit.AllBranchCurrentsDetermined&&audit.SourceTerminalAbsorbedPowerWatts.GetValueOrDefault()<0
                &&audit.ResistorAbsorbedPowerWatts.GetValueOrDefault()>0&&audit.RelativePowerResidual.HasValue&&audit.RelativePowerResidual.Value<1e-12,
                "transient balance: current-source terminal power is generating when its signed absorbed power is negative",run.FailureDetail);
            SelfTestHost.Check(run.EnergySupplied>0&&Math.Abs(run.EnergySupplied-run.EnergyDissipated)<1e-12,
                "transient balance: the current-source integrated supply sign agrees with A-to-B branch convention");
        }

        private static TransientSession Rc()
        {
            return new TransientSession(new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("balance.v"),ElementKind.VoltageSource,A,G,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("balance.r"),ElementKind.Resistor,A,B,P("R","ohm",1000)),
                new LabElement(new ComponentInstanceId("balance.c"),ElementKind.Capacitor,B,G,P("C","F",1e-6))
            },Graph(),null,1e-5,.001,capacity:128,initialState:TransientInitialState.UnenergizedStorage);
        }

        private static void UnknownInitialCapacitorCurrent()
        {
            var session=Rc(); var initial=session.Snapshot().InstantaneousBalance;
            SelfTestHost.Check(initial.UndeterminedCurrentBranchCount==1&&!initial.RelativePowerResidual.HasValue
                &&!initial.AllBranchCurrentsDetermined,
                "transient balance: an undetermined initial capacitor current does not become a fake closed KCL/power certificate");
            session.Play(); session.Advance(1); var run=session.Snapshot(); var accepted=run.InstantaneousBalance;
            SelfTestHost.Check(accepted.AllBranchCurrentsDetermined&&accepted.UndeterminedCurrentBranchCount==0
                &&accepted.RelativePowerResidual.HasValue&&accepted.RelativePowerResidual.Value<1e-8
                &&accepted.StorageAbsorbedPowerWatts.GetValueOrDefault()>0,
                "transient balance: accepted BE capacitor work is storage absorption, not classified as resistive heat",run.FailureDetail);
        }

        private static void DiodePowerClosure()
        {
            var elements=new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("balance.v"),ElementKind.VoltageSource,A,G,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("balance.r"),ElementKind.Resistor,A,B,P("R","ohm",100))
            };
            var model=new DiodeModel(P("Is","A",1e-12),P("n","",1),null,300);
            var diode=new DiodeElement(new ComponentInstanceId("balance.d"),B,G,model);
            var session=new TransientSession(elements,Graph(),null,1e-5,.001,diodes:new[]{diode},capacity:128);
            session.Play(); session.Advance(1); var run=session.Snapshot(); var audit=run.InstantaneousBalance;
            SelfTestHost.Check(run.Ok&&audit.DiodeAbsorbedPowerWatts.GetValueOrDefault()>0&&audit.RelativePowerResidual.HasValue
                &&audit.RelativePowerResidual.Value<1e-5,
                "transient balance: nonlinear diode terminal dissipation participates in instantaneous power closure",run.FailureDetail);
        }

        private static void ScaledCancellation()
        {
            var branches=new[]
            {
                new TransientBranchState(new ComponentInstanceId("balance.huge.r"),A,G,1,1e154,1e154,0,false,kind:ElementKind.Resistor),
                new TransientBranchState(new ComponentInstanceId("balance.huge.v"),A,G,1,1e154,-1e154,0,false,kind:ElementKind.VoltageSource)
            };
            var audit=new TransientInstantaneousBalance(branches);
            SelfTestHost.Check(audit.KnownTotalAbsorbedPowerWatts==0&&audit.RelativePowerResidual==0
                &&!audit.SumKnownPowerMagnitudesWatts.HasValue&&audit.MaximumRelativeKclResidual==0,
                "transient balance: finite opposite powers can cancel without overflowing the diagnostic absolute sum");
        }

        private static void ImmutablePublicationAndExport()
        {
            var session=Rc(); var initial=session.Snapshot();
            var initialFiles=TransientBalanceExport.Create(initial);
            SelfTestHost.Check(initialFiles["accepted-branches.csv"].Contains(",false,true,false\n")
                &&initialFiles["accepted-nodes.csv"].Contains("undetermined_terminals"),
                "transient balance export: initial unknown current/power cells are qualified rather than measured zero");
            session.Play(); session.Advance(5); var run=session.Snapshot();
            var files=TransientBalanceExport.Create(run);
            SelfTestHost.Check(run.WorkLedger!=null&&run.LastStepWork!=null&&run.WorkLedger.AcceptedIntervalCount==5
                &&files.ContainsKey("accepted-work-ledger.csv")&&files.ContainsKey("last-accepted-branch-work.csv")
                &&initial.WorkLedger==null&&initial.LastStepWork==null,
                "transient work publication: accepted interval ledger is exported without inventing startup work or rewriting initial snapshots");
            using(var metadata=JsonDocument.Parse(files["balance.json"]))
                SelfTestHost.Check(metadata.RootElement.GetProperty("simulated").GetBoolean()
                    &&metadata.RootElement.GetProperty("physicalSeconds").GetDouble()==run.Time[run.Time.Length-1],
                    "transient balance export: accepted physical time and simulated provenance accompany terminal/state tables");
            SelfTestHost.Check(initial.InstantaneousBalance.PhysicalSeconds==0&&initial.InstantaneousBalance.UndeterminedCurrentBranchCount==1,
                "transient balance publication: later accepted steps do not rewrite the initial diagnostic snapshot");
        }
    }
}
