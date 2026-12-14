using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpTransferReceipt
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public ChargePumpPhase Phase { get; }
        public double FlyingVolts { get; }
        public double FlyingCharge { get; }
        public double FlyingChargeChange { get; }
        public double FlyingTerminalCharge { get; }
        public double FlyingEsrHeat { get; }
        public double FlyingEnergyChange { get; }
        public double FlyingMethodDefect { get; }
        public double FlyingPinWork { get; }
        public double FlyingBranchClosure => FlyingPinWork-FlyingEsrHeat-FlyingEnergyChange-FlyingMethodDefect;
        public double OutputVolts { get; }
        public double OutputFieldVolts { get; }
        public double OutputChargeChange { get; }
        public double OutputTerminalCharge { get; }
        public double OutputEsrHeat { get; }
        public double OutputEnergyChange { get; }
        public double OutputMethodDefect { get; }
        public double OutputBranchWork { get; }
        public double OutputBranchClosure => OutputBranchWork-OutputEsrHeat-OutputEnergyChange-OutputMethodDefect;
        public double LoadHeat { get; }
        public double MaximumChargeResidual { get; }
        public double MaximumSeriesCurrentResidual { get; }
        internal PumpTransferReceipt(PhysicalAssemblyRun run,ChargePumpSelection selected,int index)
        {
            var point=run.Samples[index];
            var before=run.Samples[index-1];
            Start=before.Seconds;
            End=point.Seconds;
            AssemblyComponent Part(string id) => run.Document.Components.Single(p=>p.Id==id);
            var pump=Part(selected.Pump);
            var flying=Part(selected.FlyingCapacitor);
            var flyingEsr=Part(selected.FlyingEsr);
            var output=Part(selected.OutputCapacitor);
            var outputEsr=Part(selected.OutputEsr);
            var load=Part(selected.Load);
            double V(PhysicalAssemblySnapshot s,AssemblyComponent p,string positive,string negative) => s.NodeVolts[p.Node(positive)]-s.NodeVolts[p.Node(negative)];
            double I(AssemblyComponent p) => point.TerminalCurrents[p.Id+":P"];
            Phase=ChargePumpHybrid.Phase(pump.Analog.ChargePump,pump.Id,before.NextMemory,(Start+End)*.5);
            double fv=V(point,flying,"P","N"),oldFv=V(before,flying,"P","N"),fc=flying.Value.Typ;
            double ov=V(point,output,"P","N"),oldOv=V(before,output,"P","N"),oc=output.Value.Typ;
            double fi=I(flying),oi=I(output);
            FlyingVolts=fv;
            FlyingCharge=fc*fv;
            FlyingChargeChange=fc*(fv-oldFv);
            FlyingTerminalCharge=fi*Step;
            FlyingEsrHeat=Step*I(flyingEsr)*I(flyingEsr)*flyingEsr.Value.Typ;
            FlyingEnergyChange=.5*fc*(fv*fv-oldFv*oldFv);
            FlyingMethodDefect=.5*fc*(fv-oldFv)*(fv-oldFv);
            FlyingPinWork=Step*V(point,pump,"CP","CN")*I(flyingEsr);
            OutputVolts=V(point,pump,"OUT","VSS");
            OutputFieldVolts=ov;
            OutputChargeChange=oc*(ov-oldOv);
            OutputTerminalCharge=oi*Step;
            OutputEsrHeat=Step*I(outputEsr)*I(outputEsr)*outputEsr.Value.Typ;
            OutputEnergyChange=.5*oc*(ov*ov-oldOv*oldOv);
            OutputMethodDefect=.5*oc*(ov-oldOv)*(ov-oldOv);
            OutputBranchWork=Step*OutputVolts*I(outputEsr);
            LoadHeat=Step*V(point,load,"P","N")*I(load);
            MaximumChargeResidual=Math.Max(Math.Abs(FlyingChargeChange-FlyingTerminalCharge),Math.Abs(OutputChargeChange-OutputTerminalCharge));
            MaximumSeriesCurrentResidual=Math.Max(Math.Abs(fi-I(flyingEsr)),Math.Abs(oi-I(outputEsr)));
        }
    }
    public sealed class PumpPhaseTransfer
    {
        public ChargePumpPhase Phase { get; }
        public int Intervals { get; internal set; }
        public double Seconds { get; internal set; }
        public double SignedFlyingChargeChange { get; internal set; }
        public double AbsoluteFlyingTerminalCharge { get; internal set; }
        public double FlyingEsrHeat { get; internal set; }
        public double FlyingFieldIncrement { get; internal set; }
        public double FlyingMethodDefect { get; internal set; }
        public double OutputFieldIncrement { get; internal set; }
        public double OutputEsrHeat { get; internal set; }
        public double LoadHeat { get; internal set; }
        internal PumpPhaseTransfer(ChargePumpPhase phase) {Phase=phase;}
    }
    public sealed class ChargePumpTransferReview
    {
        public IReadOnlyList<PumpTransferReceipt> Points { get; }
        public IReadOnlyList<PumpPhaseTransfer> Phases { get; }
        public double MaximumChargeResidual { get; }
        public double MaximumSeriesCurrentResidual { get; }
        public double MaximumFlyingWorkResidual { get; }
        public double MaximumOutputWorkResidual { get; }
        public double InitialFlyingEnergy { get; }
        public double InitialOutputEnergy { get; }
        public double OutputMinimum { get; }
        public double OutputMaximum { get; }
        public ChargePumpTransferReview(PhysicalAssemblyRun run,ChargePumpSelection selected)
        {
            if(run==null||selected==null) throw new ArgumentNullException();
            var rows=Enumerable.Range(selected.First+1,selected.Last-selected.First).Select(index=>new PumpTransferReceipt(run,selected,index)).ToArray();
            var phaseRows=Enum.GetValues<ChargePumpPhase>().Select(p=>new PumpPhaseTransfer(p)).ToArray();
            foreach(var row in rows)
            {
                var phase=phaseRows.Single(p=>p.Phase==row.Phase);
                phase.Intervals++;
                phase.Seconds+=row.Step;
                phase.SignedFlyingChargeChange+=row.FlyingChargeChange;
                phase.AbsoluteFlyingTerminalCharge+=Math.Abs(row.FlyingTerminalCharge);
                phase.FlyingEsrHeat+=row.FlyingEsrHeat;
                phase.FlyingFieldIncrement+=row.FlyingEnergyChange;
                phase.FlyingMethodDefect+=row.FlyingMethodDefect;
                phase.OutputFieldIncrement+=row.OutputEnergyChange;
                phase.OutputEsrHeat+=row.OutputEsrHeat;
                phase.LoadHeat+=row.LoadHeat;
            }
            double Energy(string id)
            {
                var p=run.Document.Components.Single(c=>c.Id==id);
                var s=run.Samples[selected.First];
                double v=s.NodeVolts[p.Node("P")]-s.NodeVolts[p.Node("N")];
                return .5*p.Value.Typ*v*v;
            }
            InitialFlyingEnergy=Energy(selected.FlyingCapacitor);
            InitialOutputEnergy=Energy(selected.OutputCapacitor);
            Points=Array.AsReadOnly(rows);
            Phases=Array.AsReadOnly(phaseRows);
            MaximumChargeResidual=rows.Max(p=>p.MaximumChargeResidual);
            MaximumSeriesCurrentResidual=rows.Max(p=>p.MaximumSeriesCurrentResidual);
            MaximumFlyingWorkResidual=rows.Max(p=>Math.Abs(p.FlyingBranchClosure));
            MaximumOutputWorkResidual=rows.Max(p=>Math.Abs(p.OutputBranchClosure));
            OutputMinimum=rows.Min(p=>p.OutputVolts);
            OutputMaximum=rows.Max(p=>p.OutputVolts);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual external flying/output capacitor charge transfer / phase exposure\n");
            text.AppendLine("Initial selected flying/output field energy "+N(InitialFlyingEnergy)+" / "+N(InitialOutputEnergy)+" J; these are explicit stored initial conditions, not source work.");
            text.AppendLine("Accepted output minimum/maximum "+N(OutputMinimum)+" / "+N(OutputMaximum)+" V; peak-to-peak "+N(OutputMaximum-OutputMinimum)+" V within selected window, not settled ripple certification.");
            text.AppendLine("Maximum Q law residual "+N(MaximumChargeResidual)+" C; series-current residual "+N(MaximumSeriesCurrentResidual)+" A; flying/output branch work residual "+N(MaximumFlyingWorkResidual)+" / "+N(MaximumOutputWorkResidual)+" J");
            foreach(var p in Phases)
                text.AppendLine(p.Phase+" | "+p.Intervals+" intervals / "+N(p.Seconds)+" s | signed flying dQ "+N(p.SignedFlyingChargeChange)+" C | sum |terminal Q| "+N(p.AbsoluteFlyingTerminalCharge)+" C | flying ESR heat "+N(p.FlyingEsrHeat)+" J | flying dE/defect "+N(p.FlyingFieldIncrement)+" / "+N(p.FlyingMethodDefect)+" J | output dE/ESR heat "+N(p.OutputFieldIncrement)+" / "+N(p.OutputEsrHeat)+" J | selected load heat "+N(p.LoadHeat)+" J");
            text.AppendLine("C*dV is reconstructed from actual field endpoints and compared to actual accepted terminal I*dt. The flying capacitor's signed charge change can cancel over a cycle while large alternating terminal charge and heat remain. No charge magnitude is relabelled useful delivered output charge. Extra branches at selected ESR/field junctions are refused rather than silently assigning serial current. All accepted phases, including startup, dead intervals and shutdown leakage, remain visible. Ideal -VIN/2VIN, 1/(f*C) output resistance and settled efficiency are not substituted for actual graph behavior.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,phase,flying_V,flying_Q_C,flying_delta_Q_C,flying_terminal_Q_C,flying_esr_J,flying_delta_E_J,flying_defect_J,flying_pin_work_J,flying_work_residual_J,output_V,output_field_V,output_delta_Q_C,output_terminal_Q_C,output_esr_J,output_delta_E_J,output_defect_J,output_branch_work_J,output_work_residual_J,load_heat_J,max_charge_residual_C,max_series_current_residual_A\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),p.Phase.ToString(),N(p.FlyingVolts),N(p.FlyingCharge),N(p.FlyingChargeChange),N(p.FlyingTerminalCharge),N(p.FlyingEsrHeat),N(p.FlyingEnergyChange),N(p.FlyingMethodDefect),N(p.FlyingPinWork),N(p.FlyingBranchClosure),N(p.OutputVolts),N(p.OutputFieldVolts),N(p.OutputChargeChange),N(p.OutputTerminalCharge),N(p.OutputEsrHeat),N(p.OutputEnergyChange),N(p.OutputMethodDefect),N(p.OutputBranchWork),N(p.OutputBranchClosure),N(p.LoadHeat),N(p.MaximumChargeResidual),N(p.MaximumSeriesCurrentResidual)));
            return text.ToString();
        }
    }
}
