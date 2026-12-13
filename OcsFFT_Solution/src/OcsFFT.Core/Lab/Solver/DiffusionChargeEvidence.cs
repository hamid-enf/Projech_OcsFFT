using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiffusionChargeEvidence
    {
        public ComponentInstanceId Owner { get; }
        public DiffusionChargeLaw Law { get; }
        public double PhysicalSeconds { get; }
        public double Voltage { get; }
        public double ConductionAmps { get; }
        public double? StorageAmps { get; }
        public double? TerminalAmps { get; }
        public double DifferentialFarads { get; }
        public double ZeroReferencedCoulombs { get; }
        public double MobileCarrierCoulombs { get; }
        public double ConstitutiveElectricalJoules { get; }
        private DiffusionChargeEvidence(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes)
        {
            if(owner.IsEmpty||value?.Junction?.Diffusion==null||run?.Time==null||run.Time.Length==0||run.BranchStates==null||elements==null||diodes==null)
                throw new ArgumentException("Diffusion evidence requires configured owner, compiled law and accepted branch inventory.");
            DiffusionChargeLaw law=null; DiodeElement diode=null; LabElement charge=null;
            foreach(var e in elements) if(e?.Owner==JunctionStorageNetwork.Primitive(owner))
            {
                if(charge!=null||e.RequiredStorageLaw?.Diffusion==null) throw new ArgumentException("Missing/duplicate intrinsic diffusion marker.");
                charge=e; law=e.RequiredStorageLaw.Diffusion;
            }
            foreach(var d in diodes) if(d?.Owner==owner)
            {
                if(diode!=null) throw new ArgumentException("Duplicate compiled diffusion conduction branch.");
                diode=d;
            }
            if(law==null||!law.Matches(value)||diode==null||!ReferenceEquals(law.Conduction,diode.Model)||charge.NetA!=diode.Anode||charge.NetB!=diode.Cathode)
                throw new ArgumentException("Diffusion evidence law, conduction model or physical terminals differ from selected coefficients.");
            double time=run.Time[run.Time.Length-1];
            TransientBranchState conduction=null,storage=null;
            foreach(var state in run.BranchStates)
            {
                if(state.Owner==owner)
                { if(conduction!=null) throw new ArgumentException("Duplicate accepted diffusion conduction state."); conduction=state; }
                if(state.Owner==charge.Owner)
                { if(storage!=null) throw new ArgumentException("Duplicate accepted diffusion charge state."); storage=state; }
            }
            if(conduction==null||storage==null||!conduction.IsDiode||!conduction.IsCurrentDetermined||storage.Kind!=ElementKind.Capacitor
                ||conduction.PhysicalSeconds!=time||storage.PhysicalSeconds!=time||conduction.TerminalA!=charge.NetA||conduction.TerminalB!=charge.NetB
                ||storage.TerminalA!=charge.NetA||storage.TerminalB!=charge.NetB||conduction.VoltageAminusB!=storage.VoltageAminusB)
                throw new ArgumentException("Accepted diffusion conduction/storage inventory is missing, stale or inconsistent.");
            law.ValidateState(storage.VoltageAminusB);
            if(run.NonlinearStorageByComponent==null||!run.NonlinearStorageByComponent.TryGetValue(owner,out var material)
                ||material.State!=storage.VoltageAminusB||material.StoredEnergyJoules!=storage.StoredEnergyJoules)
                throw new ArgumentException("Accepted diffusion storage readback differs from branch state.");
            Owner=owner; Law=law; PhysicalSeconds=time; Voltage=storage.VoltageAminusB;
            ConductionAmps=conduction.CurrentAtoBAmps;
            double expectedConduction=law.Conduction.Current(Voltage,out _);
            if(Math.Abs(ConductionAmps-expectedConduction)>1e-10*Math.Max(Math.Abs(ConductionAmps),Math.Abs(expectedConduction))+1e-18)
                throw new ArgumentException("Accepted conduction current differs from its bound diffusion/conduction law.");
            if(storage.IsCurrentDetermined)
            {
                StorageAmps=storage.CurrentAtoBAmps; TerminalAmps=ConductionAmps+StorageAmps.Value;
                if(!double.IsFinite(TerminalAmps.Value)) throw new ArgumentException("Diffusion total-current overflow.");
            }
            double nominal=law.Model.BaseCapacitance.Typ;
            DifferentialFarads=law.Differential(nominal,Voltage);
            ZeroReferencedCoulombs=law.Charge(nominal,Voltage);
            MobileCarrierCoulombs=law.StoredCarrierCharge(Voltage);
            ConstitutiveElectricalJoules=law.Energy(nominal,Voltage);
            if(material.DifferentialValue!=DifferentialFarads||material.StoredChargeOrFlux!=ZeroReferencedCoulombs||material.StoredEnergyJoules!=ConstitutiveElectricalJoules)
                throw new ArgumentException("Accepted diffusion material state is not the configured charge law.");
        }
        public static DiffusionChargeEvidence Create(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes)
        {
            return new DiffusionChargeEvidence(owner,value,run,elements,diodes);
        }
        public string Describe()
        {
            var text=new StringBuilder(Owner+" · accepted quasi-static PN charge at "+N(PhysicalSeconds)+" s\n");
            text.Append("V=").Append(N(Voltage)).Append(" V; conduction=").Append(N(ConductionAmps)).Append(" A; dQ/dt=").Append(Cell(StorageAmps)).Append(" A; total=").Append(Cell(TerminalAmps)).AppendLine(" A");
            text.Append("Cdiff=").Append(N(DifferentialFarads)).Append(" F; signed zero-referenced Q=").Append(N(ZeroReferencedCoulombs)).AppendLine(" C");
            text.Append("Absolute mobile carrier charge=").Append(N(MobileCarrierCoulombs)).Append(" C; constitutive electrical storage=").Append(N(ConstitutiveElectricalJoules)).AppendLine(" J");
            text.Append("Fixed electrical model temperature=").Append(N(Law.TemperatureKelvin)).Append(" K; true-exponential forward ceiling=").Append(N(Law.AcceptedForwardCeiling)).AppendLine(" V");
            text.AppendLine("Negative terminal current can include removal of stored forward-injection charge; the background capacitance also contributes. Initial undetermined displacement current is unavailable, not zero. These are simulated electrical states, not measured carrier density, calibrated recovery time, PIN conductivity modulation, damage, optical output or junction heat.");
            return text.ToString();
        }
        public string ToCsv()
        {
            return "owner,physical_s,voltage_V,conduction_A,storage_A,total_A,Cdiff_F,zero_referenced_C,mobile_carrier_C,constitutive_electrical_J,temperature_K\n"
                +Owner.Value+","+N(PhysicalSeconds)+","+N(Voltage)+","+N(ConductionAmps)+","+Cell(StorageAmps)+","+Cell(TerminalAmps)+","+N(DifferentialFarads)
                +","+N(ZeroReferencedCoulombs)+","+N(MobileCarrierCoulombs)+","+N(ConstitutiveElectricalJoules)+","+N(Law.TemperatureKelvin)+"\n";
        }
        private static string Cell(double? x) { return x.HasValue?N(x.Value):"unavailable"; }
        private static string N(double x) { return x.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
