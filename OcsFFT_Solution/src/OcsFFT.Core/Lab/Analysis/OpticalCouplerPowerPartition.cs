using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerPowerPartitionRow
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double LedConductionPower { get; }
        public double SeriesHeat { get; }
        public double ShuntHeat { get; }
        public double SemiconductorHeat { get; }
        public double EmittedPower { get; }
        public double ActualLedHeat { get; }
        public double DarkOutputHeat { get; }
        public double PhotoOutputHeat { get; }
        public double ActualOutputHeat { get; }
        public double LedPartitionResidual => ActualLedHeat-SeriesHeat-ShuntHeat-SemiconductorHeat;
        public double OutputPartitionResidual => ActualOutputHeat-DarkOutputHeat-PhotoOutputHeat;
        public double LedCurrentResidualWorkRate { get; }
        internal OpticalCouplerPowerPartitionRow(PhysicalAssemblyRun run,string component,int index)
        {
            var p=new OpticalCouplerInterval(run,component,index);
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog.OpticalCoupler;
            Start=p.Start;
            End=p.End;
            LedConductionPower=p.InputVolts*p.LedCurrent;
            SeriesHeat=m.V("ledSeriesOhms")*p.LedCurrent*p.LedCurrent;
            ShuntHeat=p.JunctionVolts*p.JunctionVolts/m.V("ledShuntOhms");
            EmittedPower=p.Emitted;
            SemiconductorHeat=p.JunctionVolts*m.SemiconductorCurrent(p.JunctionVolts,p.LedKelvin)-EmittedPower;
            ActualLedHeat=p.LedHeat;
            DarkOutputHeat=p.OutputVolts*p.OutputVolts/m.DarkResistance(p.DetectorKelvin);
            PhotoOutputHeat=p.OutputVolts*p.OutputVolts*m.PhotoSiemens(p.Absorbed);
            ActualOutputHeat=p.OutputHeat;
            LedCurrentResidualWorkRate=p.JunctionVolts*p.CurrentLawResidual;
        }
    }
    public sealed class OpticalCouplerPowerPartition
    {
        public IReadOnlyList<OpticalCouplerPowerPartitionRow> Rows { get; }
        public double LedConductionJoules => Rows.Sum(p=>p.Step*p.LedConductionPower);
        public double EmittedJoules => Rows.Sum(p=>p.Step*p.EmittedPower);
        public double SeriesHeatJoules => Rows.Sum(p=>p.Step*p.SeriesHeat);
        public double ShuntHeatJoules => Rows.Sum(p=>p.Step*p.ShuntHeat);
        public double SemiconductorHeatJoules => Rows.Sum(p=>p.Step*p.SemiconductorHeat);
        public double DarkOutputJoules => Rows.Sum(p=>p.Step*p.DarkOutputHeat);
        public double PhotoOutputJoules => Rows.Sum(p=>p.Step*p.PhotoOutputHeat);
        public double? EmittedFraction => LedConductionJoules>0?EmittedJoules/LedConductionJoules:null;
        public double MaximumLedResidualIdentity { get; }
        public OpticalCouplerPowerPartition(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty LED/detector conduction-work window required.");
            var rows=Enumerable.Range(first+1,end-first).Select(i=>new OpticalCouplerPowerPartitionRow(run,component,i)).ToArray();
            MaximumLedResidualIdentity=rows.Max(p=>Math.Abs(p.LedPartitionResidual-p.LedCurrentResidualWorkRate));
            Rows=Array.AsReadOnly(rows);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual reconstructed LED and photoconductor power partitions\n");
            text.AppendLine("LED terminal CONDUCTION work "+N(LedConductionJoules)+" J; internal series/shunt/semiconductor heat work "+N(SeriesHeatJoules)+" / "+N(ShuntHeatJoules)+" / "+N(SemiconductorHeatJoules)+" J; emitted light "+N(EmittedJoules)+" J");
            text.AppendLine("Detector dark-path heat "+N(DarkOutputJoules)+" J; photo-induced conductance heat "+N(PhotoOutputJoules)+" J");
            text.AppendLine("Actual emitted/LED-conduction-work ratio "+(EmittedFraction.HasValue?N(EmittedFraction.Value):"NotAvailable: denominator is not positive"));
            text.AppendLine("Maximum LED partition residual minus junction-voltage*current-law residual "+N(MaximumLedResidualIdentity)+" W; maximum output partition residual "+N(Rows.Max(p=>Math.Abs(p.OutputPartitionResidual)))+" W");
            text.AppendLine("Input partition separates series resistance, junction shunt and semiconductor work; only positive forward semiconductor work emits the declared radiant fraction. Reverse leakage is dissipative, not light generation. The emitted/conduction ratio excludes input capacitance and barrier work and is NOT total enclosure efficiency. Photo-induced OUTPUT heat is actual detector electrical work supplied by its external circuit, not extra converted photon energy: absorbed optical heat is accounted separately in the detector thermal balance. No constant current-transfer ratio or commercial quantum efficiency is inferred from these algebraic partitions.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,LED_conduction_W,series_heat_W,shunt_heat_W,semiconductor_heat_W,emitted_W,actual_LED_heat_W,dark_output_heat_W,photo_output_heat_W,actual_output_heat_W,LED_partition_residual_W,current_residual_work_rate_W,output_partition_residual_W\n");
            foreach(var p in Rows)
                text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.LedConductionPower),N(p.SeriesHeat),N(p.ShuntHeat),N(p.SemiconductorHeat),N(p.EmittedPower),N(p.ActualLedHeat),N(p.DarkOutputHeat),N(p.PhotoOutputHeat),N(p.ActualOutputHeat),N(p.LedPartitionResidual),N(p.LedCurrentResidualWorkRate),N(p.OutputPartitionResidual)));
            return text.ToString();
        }
    }
}
