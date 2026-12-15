using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PiezoelectricSnapshotReview
    {
        public string Component { get; }
        public double Seconds { get; }
        public bool Initial { get; }
        public double Volts { get; }
        public double Position { get; }
        public double Velocity { get; }
        public double Absorption { get; }
        public double Kelvin { get; }
        public double TerminalCharge { get; }
        public double FieldEnergy { get; }
        public double KineticEnergy { get; }
        public double PotentialEnergy { get; }
        public double SensibleEnergy { get; }
        public double Acceleration { get; }
        public double AbsorptionRate { get; }
        public double ThermalRate { get; }
        public PiezoelectricSnapshotReview(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<0||endpoint>=run.Samples.Count) throw new ArgumentException("Actual retained piezo snapshot required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Piezoelectric??throw new ArgumentException("Independent reciprocal piezoelectric construction required.");
            var p=run.Samples[endpoint];
            Component=component;
            Seconds=p.Seconds;
            Initial=endpoint==0;
            Volts=p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")];
            Position=p.State(run.Layout,part,PiezoelectricModel.Position);
            Velocity=p.State(run.Layout,part,PiezoelectricModel.Velocity);
            Absorption=p.State(run.Layout,part,PiezoelectricModel.Absorption);
            Kelvin=p.State(run.Layout,part,PiezoelectricModel.Temperature);
            TerminalCharge=m.Charge(Volts,Position);
            FieldEnergy=m.FieldEnergy(Volts,Absorption);
            KineticEnergy=m.KineticEnergy(Velocity);
            PotentialEnergy=m.SpringEnergy(Position);
            SensibleEnergy=m.V("thermalCapacity")*(Kelvin-m.V("referenceKelvin"));
            double dielectric=(Volts-Absorption)/m.AbsorptionResistance(Kelvin);
            AbsorptionRate=dielectric/m.V("absorptionFarads");
            Acceleration=(m.Force(Volts)-m.SpringForce(Position)-m.TotalDamping*Velocity-part.Drive.At(Seconds))/m.V("mass");
            double heat=(Volts-Absorption)*dielectric+Volts*Volts/m.V("leakOhms")+m.V("internalDamping")*Velocity*Velocity;
            ThermalRate=(heat-m.V("ambientConductance")*(Kelvin-part.Environment.At(Seconds)))/m.V("thermalCapacity");
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual piezo snapshot at "+N(Seconds)+" s; initial inventory: "+Initial+"\n");
            text.AppendLine("Terminal / absorption "+N(Volts)+" / "+N(Absorption)+" V; position / velocity "+N(Position)+" m / "+N(Velocity)+" m/s; ceramic "+N(Kelvin)+" K");
            text.AppendLine("Clamped plus motion terminal charge "+N(TerminalCharge)+" C; field / kinetic / spring / relative sensible stores "+N(FieldEnergy)+" / "+N(KineticEnergy)+" / "+N(PotentialEnergy)+" / "+N(SensibleEnergy)+" J");
            text.AppendLine("Implied acceleration "+N(Acceleration)+" m/s²; dielectric rate "+N(AbsorptionRate)+" V/s; thermal rate "+N(ThermalRate)+" K/s");
            text.AppendLine("Snapshot constitutive rates are not accepted interval receipts. Terminal-voltage derivative and total terminal current are deliberately not guessed. Initial displacement/field can be out of equilibrium. The coordinate is a lumped tip displacement; a rendered cantilever shape is explanatory and not a finite-element strain solution. No microscopic domain motion, initial charging history or manufacturer calibration is inferred.");
            return text.ToString();
        }
    }
    public sealed class PiezoelectricStoreInventory
    {
        public PiezoelectricSnapshotReview Initial { get; }
        public PiezoelectricSnapshotReview Final { get; }
        public double FieldDifference { get; }
        public double KineticDifference { get; }
        public double PotentialDifference { get; }
        public double ThermalDifference { get; }
        public PiezoelectricStoreInventory(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained nonempty piezo store window required.");
            Initial=new PiezoelectricSnapshotReview(run,component,first);
            Final=new PiezoelectricSnapshotReview(run,component,end);
            var history=new PiezoelectricHistory(run,component,first,end);
            FieldDifference=Final.FieldEnergy-Initial.FieldEnergy-history.FieldIncrement;
            KineticDifference=Final.KineticEnergy-Initial.KineticEnergy-history.KineticIncrement;
            PotentialDifference=Final.PotentialEnergy-Initial.PotentialEnergy-history.PotentialIncrement;
            ThermalDifference=Final.SensibleEnergy-Initial.SensibleEnergy-history.ThermalIncrement;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual piezo endpoint stores versus accepted interval telescoping\n"+Initial.Describe()+"\n"+Final.Describe()+"\nField / kinetic / spring / sensible telescoping differences "+N(FieldDifference)+" / "+N(KineticDifference)+" / "+N(PotentialDifference)+" / "+N(ThermalDifference)+" J\nNumerical defects and physical loss flows are not added as extra endpoint stores. Small telescoping differences establish boundary-accounting consistency, not ceramic calibration or transient convergence.";
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("initial_s,final_s,initial_field_J,final_field_J,initial_kinetic_J,final_kinetic_J,initial_spring_J,final_spring_J,field_telescoping_J,kinetic_telescoping_J,spring_telescoping_J,thermal_telescoping_J\n");
            text.AppendLine(string.Join(",",N(Initial.Seconds),N(Final.Seconds),N(Initial.FieldEnergy),N(Final.FieldEnergy),N(Initial.KineticEnergy),N(Final.KineticEnergy),N(Initial.PotentialEnergy),N(Final.PotentialEnergy),N(FieldDifference),N(KineticDifference),N(PotentialDifference),N(ThermalDifference)));
            return text.ToString();
        }
    }
}
