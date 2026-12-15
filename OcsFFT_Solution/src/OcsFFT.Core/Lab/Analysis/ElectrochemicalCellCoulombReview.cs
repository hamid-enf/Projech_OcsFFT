using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellCoulombRow
    {
        public double Seconds { get; }
        public double RemainingChange { get; }
        public double DeliveredCharge { get; }
        public double TerminalEnteringCharge { get; }
        public double PinChargeChange { get; }
        public double InsulationCharge { get; }
        public double ChemicalResidual => RemainingChange+DeliveredCharge;
        public double PortResidual => TerminalEnteringCharge+DeliveredCharge-PinChargeChange-InsulationCharge;
        public double DischargedCharge { get; }
        public double ChargedCharge { get; }
        internal ElectrochemicalCellCoulombRow(double seconds,double remaining,double delivered,double terminal,double pin,double insulation,double discharged,double charged)
        {
            Seconds=seconds;
            RemainingChange=remaining;
            DeliveredCharge=delivered;
            TerminalEnteringCharge=terminal;
            PinChargeChange=pin;
            InsulationCharge=insulation;
            DischargedCharge=discharged;
            ChargedCharge=charged;
        }
    }
    public sealed class ElectrochemicalCellCoulombReview
    {
        public IReadOnlyList<ElectrochemicalCellCoulombRow> Rows { get; }
        public ElectrochemicalCellCoulombReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual noninitial cell coulomb window required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            double initial=run.Samples[first].State(run.Layout,part,ElectrochemicalCellModel.Charge);
            var rows=new List<ElectrochemicalCellCoulombRow>();
            double delivered=0,terminal=0,pin=0,leak=0,discharged=0,charged=0;
            for(int i=first+1;i<=end;i++)
            {
                var p=new ElectrochemicalCellInterval(run,component,i).Reconstructed;
                double dc=p.Step*p.DeliveredAmps;
                delivered+=dc;
                terminal+=p.Step*run.Samples[i].TerminalCurrents[component+":P"];
                pin+=p.Step*p.PinChargeAmps;
                leak+=p.Step*p.InsulationAmps;
                discharged+=Math.Max(0,dc);
                charged+=Math.Max(0,-dc);
                double remaining=m.V("capacityCoulombs")*(p.Fraction-initial);
                rows.Add(new ElectrochemicalCellCoulombRow(run.Samples[i].Seconds,remaining,delivered,terminal,pin,leak,discharged,charged));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var p=Rows.Last();
            var text=new StringBuilder("Actual electrochemical versus terminal coulomb inventory\n");
            text.AppendLine("Remaining charge change / signed delivered charge "+N(p.RemainingChange)+" / "+N(p.DeliveredCharge)+" C");
            text.AppendLine("Terminal entering / pin store change / insulation flow "+N(p.TerminalEnteringCharge)+" / "+N(p.PinChargeChange)+" / "+N(p.InsulationCharge)+" C");
            text.AppendLine("Electrochemical discharged / charged throughput "+N(p.DischargedCharge)+" / "+N(p.ChargedCharge)+" C; corresponding Ah "+N(p.DischargedCharge/3600)+" / "+N(p.ChargedCharge/3600));
            text.AppendLine("Maximum chemical / port cumulative balance "+N(Rows.Max(r=>Math.Abs(r.ChemicalResidual)))+" / "+N(Rows.Max(r=>Math.Abs(r.PortResidual)))+" C");
            text.AppendLine("Terminal current is not blindly integrated into SOC: explicit terminal capacitance and insulation leakage are separate. This model assumes unity reversible coulomb transfer in the electrochemical branch; it does not establish measured coulombic efficiency, capacity fade, state-of-health, usable charge beyond support, cycle count or charger termination. Signed throughput can mix charge/discharge reversals within one selected window.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,remaining_change_C,delivered_C,terminal_entering_C,pin_change_C,insulation_C,discharged_C,charged_C,chemical_balance_C,port_balance_C\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),N(p.RemainingChange),N(p.DeliveredCharge),N(p.TerminalEnteringCharge),N(p.PinChargeChange),N(p.InsulationCharge),N(p.DischargedCharge),N(p.ChargedCharge),N(p.ChemicalResidual),N(p.PortResidual)));
            return text.ToString();
        }
    }
}
