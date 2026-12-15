using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellSnapshotReview
    {
        public string Component { get; }
        public double Seconds { get; }
        public bool Initial { get; }
        public double Volts { get; }
        public double Fraction { get; }
        public double Fast { get; }
        public double Slow { get; }
        public double Kelvin { get; }
        public double OpenCircuit { get; }
        public double RemainingCoulombs { get; }
        public double ChemicalEnergy { get; }
        public double FastEnergy { get; }
        public double SlowEnergy { get; }
        public double PinEnergy { get; }
        public double SensibleEnergy { get; }
        public double DeliveredAmps { get; }
        public double FractionRate { get; }
        public double FastRate { get; }
        public double SlowRate { get; }
        public double ThermalRate { get; }
        public ElectrochemicalCellSnapshotReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained cell snapshot required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var p=run.Samples[endpoint];
            Component=component;
            Seconds=p.Seconds;
            Initial=endpoint==0;
            Volts=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
            Fraction=p.State(run.Layout,part,ElectrochemicalCellModel.Charge);
            Fast=p.State(run.Layout,part,ElectrochemicalCellModel.Fast);
            Slow=p.State(run.Layout,part,ElectrochemicalCellModel.Slow);
            Kelvin=p.State(run.Layout,part,ElectrochemicalCellModel.Temperature);
            OpenCircuit=m.OpenCircuitVolts(Fraction);
            RemainingCoulombs=m.V("capacityCoulombs")*Fraction;
            ChemicalEnergy=m.ChemicalEnergy(Fraction);
            FastEnergy=.5*m.V("fastFarads")*Fast*Fast;
            SlowEnergy=.5*m.V("slowFarads")*Slow*Slow;
            PinEnergy=.5*m.V("pinFarads")*Volts*Volts;
            SensibleEnergy=m.V("thermalCapacity")*(Kelvin-m.V("referenceKelvin"));
            DeliveredAmps=m.DeliveredAmps(Volts,Fraction,Fast,Slow,Kelvin);
            FractionRate=-DeliveredAmps/m.V("capacityCoulombs");
            FastRate=(DeliveredAmps-Fast/m.V("fastOhms"))/m.V("fastFarads");
            SlowRate=(DeliveredAmps-Slow/m.V("slowOhms"))/m.V("slowFarads");
            double heat=m.SeriesResistance(Kelvin)*DeliveredAmps*DeliveredAmps+m.PolarizationHeat(Fast,Slow)+Volts*Volts/m.V("pinLeakOhms");
            ThermalRate=(heat-m.V("ambientConductance")*(Kelvin-part.Environment.At(Seconds)))/m.V("thermalCapacity");
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual cell snapshot at "+N(Seconds)+" s; initial inventory: "+Initial+"\n");
            text.AppendLine("Terminal / reversible OCV "+N(Volts)+" / "+N(OpenCircuit)+" V; remaining fraction / coulombs "+N(Fraction)+" / "+N(RemainingCoulombs));
            text.AppendLine("Fast / slow polarization "+N(Fast)+" / "+N(Slow)+" V; temperature "+N(Kelvin)+" K");
            text.AppendLine("Chemical / fast / slow / terminal-pin stores "+N(ChemicalEnergy)+" / "+N(FastEnergy)+" / "+N(SlowEnergy)+" / "+N(PinEnergy)+" J; sensible relative to declared origin "+N(SensibleEnergy)+" J");
            text.AppendLine("Instantaneous delivered current "+N(DeliveredAmps)+" A; implied charge-fraction rate "+N(FractionRate)+" 1/s; fast / slow rates "+N(FastRate)+" / "+N(SlowRate)+" V/s; thermal rate "+N(ThermalRate)+" K/s");
            text.AppendLine("Constitutive snapshot flows are not accepted interval current/work receipts. External pin-voltage derivatives are not guessed. Initial chemical/polarization fields may be out of equilibrium; no hidden charging history is assigned to visible sources. Chemical zero is a reference at zero mathematical charge, outside the actual supported operation if minimumFraction>0. This is not a usable-energy, capacity, state-of-health, safety or chemistry certificate.");
            return text.ToString();
        }
    }
    public sealed class ElectrochemicalCellStoreInventory
    {
        public ElectrochemicalCellSnapshotReview Initial { get; }
        public ElectrochemicalCellSnapshotReview Final { get; }
        public double ChemicalDifference { get; }
        public double FieldDifference { get; }
        public double ThermalDifference { get; }
        public double ChargeDifference { get; }
        public ElectrochemicalCellStoreInventory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty cell store window required.");
            Initial=new ElectrochemicalCellSnapshotReview(run,component,first);
            Final=new ElectrochemicalCellSnapshotReview(run,component,end);
            var history=new ElectrochemicalCellHistory(run,component,first,end);
            ChemicalDifference=Final.ChemicalEnergy-Initial.ChemicalEnergy-history.ChemicalIncrement;
            FieldDifference=Final.FastEnergy+Final.SlowEnergy+Final.PinEnergy-Initial.FastEnergy-Initial.SlowEnergy-Initial.PinEnergy-history.PolarizationIncrement-history.PinIncrement;
            ThermalDifference=Final.SensibleEnergy-Initial.SensibleEnergy-history.ThermalIncrement;
            ChargeDifference=Final.RemainingCoulombs-Initial.RemainingCoulombs+history.Intervals.Sum(p=>p.Step*p.Reconstructed.DeliveredAmps);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual endpoint inventory versus accepted interval telescoping\n"+Initial.Describe()+"\n"+Final.Describe()+"\nChemical / field / sensible telescoping differences "+N(ChemicalDifference)+" / "+N(FieldDifference)+" / "+N(ThermalDifference)+" J\nRemaining-charge change plus delivered coulombs "+N(ChargeDifference)+" C\nThese compare identical retained boundaries. Physical heat and numerical method defects are not extra endpoint stores. Small telescoping residuals cannot validate the chemical law, loss calibration, measurement accuracy or continuous trajectory.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("initial_s,final_s,initial_charge_C,final_charge_C,initial_chemical_J,final_chemical_J,chemical_telescoping_J,field_telescoping_J,thermal_telescoping_J,charge_balance_C\n");
            text.AppendLine(string.Join(",",N(Initial.Seconds),N(Final.Seconds),N(Initial.RemainingCoulombs),N(Final.RemainingCoulombs),N(Initial.ChemicalEnergy),N(Final.ChemicalEnergy),N(ChemicalDifference),N(FieldDifference),N(ThermalDifference),N(ChargeDifference)));
            return text.ToString();
        }
    }
}
