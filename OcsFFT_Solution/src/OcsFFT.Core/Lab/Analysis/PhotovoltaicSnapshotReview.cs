using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicSnapshotReview
    {
        public string Component { get; }
        public double Seconds { get; }
        public double TerminalVolts { get; }
        public double JunctionVolts { get; }
        public double Kelvin { get; }
        public double CarrierCharge { get; }
        public double CarrierEnergy { get; }
        public double CollectedAmps { get; }
        public double KneeVolts { get; }
        public double JunctionCharge { get; }
        public double JunctionEnergy { get; }
        public double PinEnergy { get; }
        public double SensibleEnergy { get; }
        public double LeadAmps { get; }
        public double AvalancheAmps { get; }
        public double ForwardAmps { get; }
        public double JunctionLeakAmps { get; }
        public double InsulationAmps { get; }
        public double ConductiveAmps => AvalancheAmps+ForwardAmps+JunctionLeakAmps+CollectedAmps;
        public double StaticJunctionKcl => LeadAmps-ConductiveAmps;
        public bool IsInitialization { get; }
        public PhotovoltaicSnapshotReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained reference snapshot required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent finite-carrier illuminated junction required.");
            var sample=run.Samples[endpoint];
            Component=component;
            Seconds=sample.Seconds;
            TerminalVolts=sample.NodeVolts[part.Node("P")]-sample.NodeVolts[part.Node("N")];
            JunctionVolts=sample.State(run.Layout,part,PhotovoltaicModel.Junction);
            Kelvin=sample.State(run.Layout,part,PhotovoltaicModel.Temperature);
            KneeVolts=m.Knee(Kelvin);
            CarrierCharge=sample.State(run.Layout,part,PhotovoltaicModel.Carrier);
            CarrierEnergy=m.CarrierEnergy(CarrierCharge);
            CollectedAmps=m.CollectedAmps(CarrierCharge);
            JunctionCharge=m.Charge(JunctionVolts);
            JunctionEnergy=m.Energy(JunctionVolts);
            PinEnergy=.5*m.V("pinFarads")*TerminalVolts*TerminalVolts;
            SensibleEnergy=m.V("thermalCapacity")*(Kelvin-m.V("referenceKelvin"));
            LeadAmps=(TerminalVolts-JunctionVolts)/m.LeadResistance(Kelvin);
            AvalancheAmps=m.Avalanche(JunctionVolts,Kelvin);
            ForwardAmps=m.Forward(JunctionVolts,Kelvin);
            JunctionLeakAmps=JunctionVolts/m.V("junctionLeakOhms");
            InsulationAmps=TerminalVolts/m.V("pinLeakOhms");
            IsInitialization=endpoint==0;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual retained field/thermal snapshot at "+N(Seconds)+" s\n");
            text.AppendLine("Initialization: "+IsInitialization+"; terminal / junction / thermal knee "+N(TerminalVolts)+" / "+N(JunctionVolts)+" / "+N(KneeVolts)+" V");
            text.AppendLine("Die "+N(Kelvin)+" K; depletion junction charge "+N(JunctionCharge)+" C; distinct excess-pair reservoir "+N(CarrierCharge)+" C / "+N(CarrierEnergy)+" J; collected current "+N(CollectedAmps)+" A");
            text.AppendLine("Junction / pin field store "+N(JunctionEnergy)+" / "+N(PinEnergy)+" J; sensible store relative to declared origin "+N(SensibleEnergy)+" J");
            text.AppendLine("Instantaneous constitutive lead / avalanche / forward / junction-leak / pin-insulation "+N(LeadAmps)+" / "+N(AvalancheAmps)+" / "+N(ForwardAmps)+" / "+N(JunctionLeakAmps)+" / "+N(InsulationAmps)+" A");
            text.AppendLine("Static internal junction imbalance "+N(StaticJunctionKcl)+" A; in a transient this can be actual charging current, not a failed DC solve.");
            text.AppendLine("Snapshot constitutive flows are not accepted interval receipts. At initialization the model declares stored fields and temperature, not a pre-solved DC state or energy supplied by the visible source. Negative sensible energy merely uses an arbitrary thermal origin. Charge and field stores are temperature independent by this model contract; no hidden electrocaloric work or initial charging history is inferred.");
            return text.ToString();
        }
    }
    public sealed class PhotovoltaicStoreInventory
    {
        public PhotovoltaicSnapshotReview Initial { get; }
        public PhotovoltaicSnapshotReview Final { get; }
        public double CarrierEnergyChange => Final.CarrierEnergy-Initial.CarrierEnergy;
        public double SummedCarrierIncrement { get; }
        public double CarrierTelescopingResidual => CarrierEnergyChange-SummedCarrierIncrement;
        public double FieldChange => Final.JunctionEnergy+Final.PinEnergy-Initial.JunctionEnergy-Initial.PinEnergy;
        public double SensibleChange => Final.SensibleEnergy-Initial.SensibleEnergy;
        public double JunctionChargeChange => Final.JunctionCharge-Initial.JunctionCharge;
        public double IntegratedChargeCurrent { get; }
        public double ChargeTelescopingResidual => JunctionChargeChange-IntegratedChargeCurrent;
        public double SummedFieldIncrement { get; }
        public double SummedThermalIncrement { get; }
        public double FieldTelescopingResidual => FieldChange-SummedFieldIncrement;
        public double ThermalTelescopingResidual => SensibleChange-SummedThermalIncrement;
        public PhotovoltaicStoreInventory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty retained store window required.");
            Initial=new PhotovoltaicSnapshotReview(run,component,first);
            Final=new PhotovoltaicSnapshotReview(run,component,end);
            var history=new PhotovoltaicHistory(run,component,first,end);
            IntegratedChargeCurrent=history.Intervals.Sum(interval=>interval.Step*interval.Reconstructed.ChargeAmps);
            SummedCarrierIncrement=history.CarrierIncrement;
            SummedFieldIncrement=history.FieldIncrement;
            SummedThermalIncrement=history.ThermalIncrement;
        }
        public string CarrierCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("initial_s,final_s,initial_carrier_C,final_carrier_C,initial_carrier_J,final_carrier_J,endpoint_carrier_increment_J,summed_carrier_increment_J,telescoping_residual_J\n");
            text.AppendLine(string.Join(",",N(Initial.Seconds),N(Final.Seconds),N(Initial.CarrierCharge),N(Final.CarrierCharge),N(Initial.CarrierEnergy),N(Final.CarrierEnergy),N(CarrierEnergyChange),N(SummedCarrierIncrement),N(CarrierTelescopingResidual)));
            return text.ToString();
        }
        public string ChargeCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("initial_s,final_s,initial_junction_charge_C,final_junction_charge_C,charge_change_C,integrated_charge_current_C,telescoping_residual_C\n");
            text.AppendLine(string.Join(",",N(Initial.Seconds),N(Final.Seconds),N(Initial.JunctionCharge),N(Final.JunctionCharge),N(JunctionChargeChange),N(IntegratedChargeCurrent),N(ChargeTelescopingResidual)));
            return text.ToString();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual photovoltaic endpoint inventory / interval telescoping\n"+Initial.Describe()+"\n"+Final.Describe()+"\nEndpoint field / sensible change "+N(FieldChange)+" / "+N(SensibleChange)+" J\nSummed interval field / sensible change "+N(SummedFieldIncrement)+" / "+N(SummedThermalIncrement)+" J\nCarrier endpoint/summed increment "+N(CarrierEnergyChange)+" / "+N(SummedCarrierIncrement)+" J; telescoping difference "+N(CarrierTelescopingResidual)+" J\nField / thermal telescoping difference "+N(FieldTelescopingResidual)+" / "+N(ThermalTelescopingResidual)+" J\nThis checks that stored inventories and interval accounting use the same retained boundaries, not that the trajectory is experimentally correct. Numerical charge defects and physical heat are flows, not extra endpoint stores.";
        }
    }
}
