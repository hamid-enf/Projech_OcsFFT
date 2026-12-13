using System;
using System.Collections.Generic;
using System.Threading;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransientThermalEvidenceTests
    {
        private static readonly ComponentInstanceId R=new ComponentInstanceId("thermal.evidence.r");
        private static readonly ComponentInstanceId V=new ComponentInstanceId("thermal.evidence.v");
        private static readonly NetId G=new NetId("thermal.evidence.g");
        private static readonly NetId A=new NetId("thermal.evidence.a");
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"accepted split thermal analytic fixture; not calibration")); }
        private static ResistorThermalBinding Binding(double tcr=0,double ceiling=200)
        {
            var model=new ResistorThermalModel(P("theta","K/W",100),P("capacity","J/K",.01),P("ceiling","degC",ceiling));
            return new ResistorThermalBinding(R,R,P("R","ohm",100),P("tcr","1/K",tcr),model,25);
        }
        private static TransientSession Session(double tcr=0,int capacity=256,double ceiling=200)
        {
            var graph=new CircuitGraph(); graph.AddNet(G,true); graph.AddNet(A,false);
            var elements=new List<LabElement>
            {
                new LabElement(V,ElementKind.VoltageSource,A,G,null,P("V","V",10)),
                new LabElement(R,ElementKind.Resistor,A,G,P("R","ohm",100))
            };
            return new TransientSession(elements,graph,null,.01,1,capacity:capacity,thermal:new[]{Binding(tcr,ceiling)});
        }
        private static bool Near(double value,double expected,double tolerance=1e-11)
        { return double.IsFinite(value)&&Math.Abs(value-expected)<tolerance; }
        internal static void Run()
        {
            ConstantInputAccounting(); SplitTemperatureLaw(); PauseCancellationAndFault();
            RecentHistoryAndQuery(); PinnedArchives(); StableThermalKernels(); RoundingDisclosure(); SignedAmbientTransfer(); UnrepresentableHeatAndEquilibrium();
        }
        private static void ConstantInputAccounting()
        {
            var session=Session(); var initial=session.Snapshot();
            SelfTestHost.Check(initial.ThermalStates.Count==1&&initial.LastThermalStep==null&&initial.ThermalLedger==null
                &&initial.ThermalHistory.Records.Count==1&&initial.ThermalStates[0].ThermalEnergyRelativeToAmbientJoules==0,
                "thermal evidence: ambient initial mass has state/provenance but no invented preparation energy or accepted interval");
            SelfTestHost.Check(initial.ThermalStates[0].ElectricalEndpointPowerWatts==1,
                "thermal evidence: resistor initial held heat comes from solved V squared over R, not a nonexistent MNA branch unknown");
            session.Play(); session.Advance(100); var run=session.Snapshot();
            var mass=run.ThermalLedger.Masses[0];
            double storage=1-Math.Exp(-1);
            SelfTestHost.Check(run.Ok&&run.ThermalLedger.AcceptedIntervalCount==100&&Near(mass.KnownHeldInputEnergyJoules.Value,1)
                &&Near(mass.KnownAnalyticStorageChangeJoules.Value,storage)
                &&Near(mass.KnownAmbientHeatJoules.Value,1-storage)&&mass.AllHeatTermsAvailable,
                "thermal evidence: held constant power separates input energy, thermal storage and signed ambient transfer without adding them as independent electrical losses",run.FailureDetail);
            SelfTestHost.Check(Near(run.LastThermalStep.Masses[0].HeldInputMinusElectricalQuadratureJoules.Value,0)
                &&Near(run.ThermalStates[0].TemperatureCelsius,25+100*storage,1e-9),
                "thermal evidence: backward-Euler resistor endpoint work matches the disclosed held thermal input while physical time, not display time, heats the mass");
        }
        private static void SplitTemperatureLaw()
        {
            var session=Session(.001); session.Play(); session.Advance(1); var run=session.Snapshot(); var state=run.ThermalStates[0];
            SelfTestHost.Check(state.ElectricalAndAcceptedTemperatureResistanceDiffer
                &&state.ElectricalResistanceUsedAtThisEndpointOhms==100&&state.ResistanceAtAcceptedTemperatureOhms>100
                &&run.LastThermalStep.Masses[0].ElectricalResistanceUsedOhms==100,
                "thermal evidence: solved electrical resistance uses previous accepted temperature; the new temperature is not falsely presented as a simultaneous electrical re-solve");
            var pinned=run.ThermalLedger;
            session.Advance(1);
            SelfTestHost.Check(pinned.AcceptedIntervalCount==1&&run.ThermalHistory.Records.Count==2
                &&session.Snapshot().ThermalLedger.AcceptedIntervalCount==2,
                "thermal evidence: prior ledger and thermal history snapshots remain immutable as later intervals commit");
        }
        private static void PauseCancellationAndFault()
        {
            var session=Session(); session.Play();
            using(var cancel=new CancellationTokenSource()) { cancel.Cancel(); session.Advance(10,cancel.Token); }
            SelfTestHost.Check(session.Time==0&&session.Snapshot().ThermalLedger==null&&session.Snapshot().ThermalHistory.Records.Count==1,
                "thermal evidence: cancellation cannot append heat, temperature or a recent-history record");
            session.Advance(10); session.Pause(); var before=session.Snapshot(); session.Advance(10); var after=session.Snapshot();
            SelfTestHost.Check(before.ThermalLedger.AcceptedIntervalCount==after.ThermalLedger.AcceptedIntervalCount
                &&before.ThermalStates[0].TemperatureCelsius==after.ThermalStates[0].TemperatureCelsius,
                "thermal evidence: paused wall time does not cool, heat or advance the accepted thermal ledger");
            var fault=Session(ceiling:25.5); fault.Play(); fault.Advance(1); var failed=fault.Snapshot();
            SelfTestHost.Check(!failed.Ok&&fault.Time==0&&failed.LastThermalStep==null&&failed.ThermalLedger==null
                &&failed.ThermalStates[0].TemperatureCelsius==25&&failed.ThermalHistory.Records.Count==1,
                "thermal evidence: failed candidate beyond model ceiling cannot leak its unaccepted heat or temperature into evidence");
        }
        private static void RecentHistoryAndQuery()
        {
            var session=Session(capacity:8); session.Play(); session.Advance(20); var run=session.Snapshot(); var history=run.ThermalHistory;
            SelfTestHost.Check(history.RetainedRecordCount==8&&history.TotalAcceptedRecordCount==21&&history.DroppedOldestRecordCount==13
                &&!history.IncludesInitialState&&run.ThermalLedger.AcceptedIntervalCount==20,
                "thermal evidence: recent bounded endpoints explicitly drop oldest samples while qualified complete-session sums remain separate");
            double start=history.Records[1].PhysicalSeconds+.001,end=history.Records[6].PhysicalSeconds-.001;
            var query=new TransientThermalHistoryQuery(history,start,end);
            SelfTestHost.Check(query.SelectedOriginalRecordCount==4&&query.CompleteIncludedIntervalCount==3
                &&query.OverlappingButNotWhollyIncludedIntervalCount==2&&query.Masses.Count==1
                &&Near(query.Masses[0].KnownHeldInputEnergyJoules.Value,.03),
                "thermal query: only complete retained held-input intervals enter heat sums; partial boundary intervals are counted, never prorated");
            var outside=new TransientThermalHistoryQuery(history,1,2);
            SelfTestHost.Check(outside.SelectedOriginalRecordCount==0&&outside.Masses.Count==0&&!outside.WholeRequestedTimeRetained,
                "thermal query: discarded/out-of-window temperatures and heat are not fabricated");
        }
        private static void PinnedArchives()
        {
            var session=Session(); session.Play(); session.Advance(3); var run=session.Snapshot();
            var files=TransientThermalExport.Create(run);
            using(var json=JsonDocument.Parse(files["accepted-thermal.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("includesFullyCoupledErrorEstimate").GetBoolean()
                    &&files.ContainsKey("thermal-parameter-provenance.csv")
                    &&TransientBalanceExport.Create(run).ContainsKey("accepted-thermal-ledger.csv"),
                    "thermal archive: thermal evidence/provenance is distinct from electrical work and disclaims fully coupled accuracy");
            var query=new TransientThermalHistoryQuery(run.ThermalHistory,0,run.Time[run.Time.Length-1]);
            session.Advance(3);
            var archive=TransientThermalHistoryExport.Create(query);
            using(var json=JsonDocument.Parse(archive["thermal-history-query.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("includesProratedBoundaryHeat").GetBoolean()
                    &&query.SelectedOriginalRecordCount==4&&query.CompleteIncludedIntervalCount==3,
                    "thermal query archive: pinned history retains original endpoint evidence after the live recorder advances");
            run.TemperatureCelsiusByComponent[R]=999;
            bool refused=false; try { TransientThermalExport.Create(run); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"thermal archive: mutated snapshot readbacks cannot silently disagree with immutable accepted thermal states");
        }
        private static void StableThermalKernels()
        {
            var extreme=new ResistorThermalModel(P("theta","K/W",1e300),P("capacity","J/K",1e-200),P("ceiling","degC",2000));
            double next=extreme.Advance(25,25,1e100,1e-310);
            SelfTestHost.Check(double.IsFinite(next)&&next>25&&next<26,
                "thermal kernel: overflowing hypothetical steady P*R does not destroy a finite short-time heating increment");
            var ordinary=Binding().Model;
            SelfTestHost.Check(ordinary.Advance(25,25,1,0)==25&&Near(ordinary.Advance(125,25,0,1),25+100/Math.E),
                "thermal kernel: zero physical duration changes no temperature and unpowered mass cools toward its ambient datum");
        }
        private static void UnrepresentableHeatAndEquilibrium()
        {
            var model=new ResistorThermalModel(P("theta","K/W",1e-300),P("capacity","J/K",1e300),P("ceiling","degC",200));
            var binding=new ResistorThermalBinding(R,R,P("R","ohm",100),P("tcr","1/K",0),model,25);
            double end=1e100,after=model.Advance(25,25,1e300,end);
            var interval=new TransientThermalInterval(binding,0,end,25,after,1e300,100,null);
            var step=new TransientThermalStep(0,end,new[]{interval});
            var ledger=new TransientThermalLedger(null,step);
            SelfTestHost.Check(!interval.HeldInputEnergyJoules.HasValue&&interval.AnalyticHeldInputStorageChangeJoules.HasValue
                &&!step.HeldInputEnergyJoules.HasValue&&!ledger.KnownHeldInputEnergyJoules.HasValue
                &&ledger.IncompleteMassIntervalCount==1&&ledger.Masses[0].UnavailableInputTermCount==1,
                "thermal evidence: unrepresentable input heat remains unavailable with counters, never a zero-energy term or fabricated finite total");
            var ordinary=Binding();
            double steady=ordinary.Model.Advance(125,25,1,.1);
            var equilibrium=new TransientThermalInterval(ordinary,0,.1,125,steady,1,100,.1);
            SelfTestHost.Check(steady==125&&equilibrium.AnalyticHeldInputStorageChangeJoules==0
                &&Near(equilibrium.AnalyticAmbientHeatJoules.Value,.1)&&!equilibrium.AnalyticIncrementSurvivesButTemperatureUnchanged,
                "thermal kernel: exact declared constant-power equilibrium neither drifts from separately rounded increments nor invents stored heating");
        }

        private static void SignedAmbientTransfer()
        {
            var binding=Binding();
            double after=binding.Model.Advance(15,25,0,.1);
            var interval=new TransientThermalInterval(binding,0,.1,15,after,0,99,0);
            SelfTestHost.Check(interval.HeldInputEnergyJoules==0&&interval.AnalyticAmbientHeatJoules<0
                &&interval.AnalyticHeldInputStorageChangeJoules>0
                &&Near(interval.AnalyticHeldInputStorageChangeJoules.Value+interval.AnalyticAmbientHeatJoules.Value,0),
                "thermal evidence: a colder-than-ambient mass gains thermal storage from negative signed mass-to-environment transfer, not negative electrical loss");
        }

        private static void RoundingDisclosure()
        {
            var binding=Binding();
            double h=1e-20;
            double next=binding.Model.Advance(25,25,1,h);
            var interval=new TransientThermalInterval(binding,0,h,25,next,1,100,h);
            SelfTestHost.Check(next==25&&interval.AnalyticIncrementSurvivesButTemperatureUnchanged
                &&interval.AnalyticHeldInputStorageChangeJoules>0&&interval.RoundedEndpointStorageChangeJoules==0,
                "thermal evidence: sub-ULP temperature updates disclose analytic held-law energy separately from rounded accepted endpoint storage");
        }
    }
}
