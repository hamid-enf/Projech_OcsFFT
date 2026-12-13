using System;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Accepted composite junction readback. Displacement current is
    /// separate from diode conduction, and neither is silently lost at the pins.</summary>
    public sealed class JunctionStorageEvidence
    {
        public ComponentInstanceId Owner { get; }
        public double PhysicalSeconds { get; }
        public double Voltage { get; }
        public double ConductionCurrentAmps { get; }
        public double? DisplacementCurrentAmps { get; }
        public double? TerminalCurrentAmps { get; }
        public double DifferentialFarads { get; }
        public double ChargeCoulombs { get; }
        public double StoredEnergyJoules { get; }
        public double ConductionElectricalPowerWatts { get; }
        public double? StorageElectricalPowerWatts { get; }
        public double? TerminalElectricalPowerWatts { get; }
        public double? LastStorageWorkJoules { get; }
        public double? LastStoredEnergyChangeJoules { get; }
        public double? LastStorageQuadratureDefectJoules { get; }
        private JunctionStorageEvidence(ComponentInstanceId owner,PartValue value,TransientResult run)
        {
            if(owner.IsEmpty||value?.Junction?.Depletion==null||run?.Time==null||run.Time.Length==0)
                throw new ArgumentException("Accepted depletion evidence needs a configured owner and retained endpoint.");
            if(run.BranchStates==null||run.NonlinearStorageByComponent==null)
                throw new ArgumentException("Accepted junction branch/storage inventories are missing.");
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Accepted junction clock is invalid.");
            var chargeId=JunctionStorageNetwork.Primitive(owner);
            TransientBranchState conduction=null,storage=null;
            foreach(var branch in run.BranchStates)
            {
                if(branch.Owner==owner)
                {
                    if(conduction!=null) throw new ArgumentException("Duplicated accepted junction branch.");
                    conduction=branch;
                }
                if(branch.Owner==chargeId)
                {
                    if(storage!=null) throw new ArgumentException("Duplicated accepted charge branch.");
                    storage=branch;
                }
            }
            if(conduction==null||storage==null||!conduction.IsDiode||!storage.IsStorage
                ||storage.Kind!=ElementKind.Capacitor||conduction.PhysicalSeconds!=time||storage.PhysicalSeconds!=time
                ||conduction.TerminalA!=storage.TerminalA||conduction.TerminalB!=storage.TerminalB
                ||conduction.VoltageAminusB!=storage.VoltageAminusB||!conduction.IsCurrentDetermined)
                throw new ArgumentException("Junction conduction/storage inventory is absent, stale or inconsistent.");
            if(!run.NonlinearStorageByComponent.TryGetValue(owner,out var material)||material.Kind!=ElementKind.Capacitor
                ||material.State!=storage.VoltageAminusB||material.StoredEnergyJoules!=storage.StoredEnergyJoules)
                throw new ArgumentException("Accepted charge readback differs from branch state.");
            value.Junction.CheckVoltage(storage.VoltageAminusB);
            var model=value.Junction.Depletion;
            double nominal=model.ZeroBiasCapacitance.Typ;
            if(material.DifferentialValue!=model.Differential(nominal,material.State)
                ||material.StoredChargeOrFlux!=model.Charge(nominal,material.State))
                throw new ArgumentException("Selected model differs from the model of the accepted charge state.");
            Owner=owner; PhysicalSeconds=time; Voltage=storage.VoltageAminusB;
            ConductionCurrentAmps=conduction.CurrentAtoBAmps;
            DifferentialFarads=material.DifferentialValue;
            ChargeCoulombs=material.StoredChargeOrFlux;
            StoredEnergyJoules=material.StoredEnergyJoules;
            ConductionElectricalPowerWatts=conduction.AbsorbedPowerWatts;
            if(storage.IsCurrentDetermined)
            {
                DisplacementCurrentAmps=storage.CurrentAtoBAmps;
                TerminalCurrentAmps=Finite(ConductionCurrentAmps+DisplacementCurrentAmps.Value);
                StorageElectricalPowerWatts=storage.AbsorbedPowerWatts;
                TerminalElectricalPowerWatts=Finite(Voltage*TerminalCurrentAmps.Value);
            }
            if(run.LastStepWork!=null&&run.LastStepWork.EndSeconds==time)
                foreach(var branch in run.LastStepWork.Branches) if(branch.Owner==chargeId)
                {
                    LastStorageWorkJoules=branch.AbsorbedWorkJoules;
                    LastStoredEnergyChangeJoules=branch.StoredEnergyChangeJoules;
                    LastStorageQuadratureDefectJoules=branch.StorageQuadratureDefectJoules;
                }
        }
        private static double Finite(double number)
        {
            if(!double.IsFinite(number)) throw new InvalidOperationException("Composite junction readback arithmetic overflow.");
            return number;
        }
        public static JunctionStorageEvidence Create(ComponentInstanceId owner,PartValue value,TransientResult run)
        {
            return new JunctionStorageEvidence(owner,value,run);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.AppendLine(Owner+" · ACCEPTED reverse depletion endpoint at "+N(PhysicalSeconds)+" s");
            text.AppendLine("V="+N(Voltage)+" V; conduction="+N(ConductionCurrentAmps)+" A");
            text.AppendLine("Displacement="+N(DisplacementCurrentAmps)+" A; terminal total="+N(TerminalCurrentAmps)+" A");
            text.AppendLine("Cdiff="+N(DifferentialFarads)+" F; Q="+N(ChargeCoulombs)+" C; field energy="+N(StoredEnergyJoules)+" J");
            text.AppendLine("Conduction electrical power="+N(ConductionElectricalPowerWatts)+" W; storage electrical power="+N(StorageElectricalPowerWatts)+" W");
            text.AppendLine("Last storage work="+N(LastStorageWorkJoules)+" J; energy change="+N(LastStoredEnergyChangeJoules)+" J; quadrature defect="+N(LastStorageQuadratureDefectJoules)+" J");
            text.AppendLine("Unavailable initial displacement current is not zero. Work quadrature defect is a numerical observation, not an added physical ESR loss. Electrical junction power is not an optical/thermal heat ledger.");
            return text.ToString();
        }
        public string ToCsv()
        {
            return "owner,physical_s,terminal_V,conduction_A,displacement_A,terminal_A,Cdiff_F,Q_C,field_energy_J,conduction_electrical_W,storage_electrical_W,terminal_electrical_W,last_storage_work_J,last_energy_change_J,last_quadrature_defect_J\n"
                +Owner.Value+","+N(PhysicalSeconds)+","+N(Voltage)+","+N(ConductionCurrentAmps)+","+Csv(DisplacementCurrentAmps)+","+Csv(TerminalCurrentAmps)
                +","+N(DifferentialFarads)+","+N(ChargeCoulombs)+","+N(StoredEnergyJoules)+","+N(ConductionElectricalPowerWatts)
                +","+Csv(StorageElectricalPowerWatts)+","+Csv(TerminalElectricalPowerWatts)+","+Csv(LastStorageWorkJoules)
                +","+Csv(LastStoredEnergyChangeJoules)+","+Csv(LastStorageQuadratureDefectJoules)+"\n";
        }
        private static string Csv(double? x) { return x.HasValue?N(x.Value):""; }
        private static string N(double? x) { return x.HasValue?N(x.Value):"unavailable"; }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
