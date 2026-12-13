using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Accepted electrical observables at a prescribed static setting.
    /// The coenergy effort is a conditional model diagnostic, not an accepted
    /// mechanical force sample or proof of source-law continuity over history.</summary>
    public sealed class MechanicalTuningEndpoint
    {
        public ComponentInstanceId Owner { get; }
        public ComponentInstanceId Primitive { get; }
        public double PhysicalSeconds { get; }
        public double AcceptedVoltage { get; }
        public double AcceptedCurrent { get; }
        public double AcceptedPowerWatts { get; }
        public double AcceptedFieldEnergyJoules { get; }
        public MechanicalTuningPoint Conditional { get; }
        public string GeometryReport { get; }
        public string EffortUnit { get; }
        private MechanicalTuningEndpoint(ComponentInstanceId owner,PartTemplate template,PartValue value,double ambient,
            IList<LabElement> elements,IReadOnlyList<NonlinearStorageBinding> bindings,TransientResult publication)
        {
            if(owner.IsEmpty||template==null||value?.Passive?.Tuning==null||elements==null||bindings==null
                ||publication?.Time==null||publication.Time.Length==0||publication.BranchStates==null||!publication.Ok)
                throw new ArgumentException("Mechanical endpoint needs a configured static tuning law, compiled circuit and successful accepted electrical publication.");
            var model=value.Passive.Tuning;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePackage(template.Footprint); model.ValidatePrimary(value.Primary);
            // This is the existing compiler's one physical main storage branch,
            // never the zero-current user-owner voltage readout.
            var primitive=new ComponentInstanceId("$passive."+owner.Value+".main");
            LabElement selected=null;
            foreach(var e in elements)
            {
                if(e?.Owner!=primitive) continue;
                if(selected!=null) throw new ArgumentException("Duplicate compiled main storage primitive.");
                selected=e;
            }
            var expected=value.Passive.Temperature==null?value.Primary:value.Passive.Temperature.AtAmbient(value.Primary,ambient);
            if(selected==null||selected.Kind!=model.Kind||selected.Primary==null||selected.Primary.Unit!=expected.Unit
                ||selected.Primary.Min!=expected.Min||selected.Primary.Typ!=expected.Typ||selected.Primary.Max!=expected.Max
                ||selected.Source!=null||selected.SeriesResistance!=null||selected.Magnetic!=null||selected.PinCarrier!=null||selected.RequiredStorageLaw!=null)
                throw new ArgumentException("Compiled main C/L differs from the current geometry/ambient setting; no endpoint is relabeled.");
            NonlinearStorageBinding currentBinding=null;
            foreach(var b in bindings)
            {
                if(b.Owner!=owner) continue;
                if(currentBinding!=null) throw new ArgumentException("Duplicate current nonlinear storage binding for the tuned owner.");
                currentBinding=b;
            }
            if(value.Passive.NonlinearStorage==null&&currentBinding!=null
                ||value.Passive.NonlinearStorage!=null&&(currentBinding==null||currentBinding.Primitive!=primitive
                    ||!ReferenceEquals(currentBinding.Model,value.Passive.NonlinearStorage)||currentBinding.Nominal.Typ!=expected.Typ))
                throw new ArgumentException("Current reversible storage binding does not match the tuned geometry's compiled main branch.");
            double time=publication.Time[publication.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Accepted electrical endpoint has no finite nonnegative timestamp.");
            TransientBranchState accepted=null;
            foreach(var state in publication.BranchStates)
            {
                if(state?.Owner!=primitive) continue;
                if(accepted!=null) throw new ArgumentException("Duplicate accepted tuned storage endpoint.");
                accepted=state;
            }
            if(accepted==null||accepted.PhysicalSeconds!=time||accepted.TerminalA!=selected.NetA||accepted.TerminalB!=selected.NetB
                ||accepted.Kind!=model.Kind||!accepted.IsStorage||accepted.IsDiode||!accepted.IsCurrentDetermined||accepted.StorageDissipationWatts.HasValue)
                throw new ArgumentException("Tuned storage state is missing, undetermined, stale or incompatible with the current compiled terminals.");
            double stateValue=model.Kind==ElementKind.Capacitor?accepted.VoltageAminusB:accepted.CurrentAtoBAmps;
            var conditional=MechanicalTuningSweep.Create(template,value,stateValue,ambient,3).Current;
            Close(accepted.StoredEnergyJoules,conditional.FieldEnergyJoules,1e-18,"Accepted field energy differs from the current prescribed-geometry storage law.");
            if(currentBinding!=null)
            {
                if(publication.NonlinearStorageByComponent==null||!publication.NonlinearStorageByComponent.TryGetValue(owner,out var readback)||readback.Kind!=model.Kind||readback.State!=stateValue)
                    throw new ArgumentException("Accepted nonlinear storage readback does not match the physical tuned branch endpoint.");
                Close(readback.StoredEnergyJoules,conditional.FieldEnergyJoules,1e-18,"Nonlinear readback energy differs from accepted physical tuned branch.");
                Close(readback.DifferentialValue,conditional.DifferentialPrimarySi,1e-24,"Nonlinear differential storage differs from the current geometry's conditional tangent.");
                Close(readback.StoredChargeOrFlux,conditional.StoredChargeOrFlux,1e-24,"Nonlinear charge/flux readback differs from the current geometry's conditional law.");
            }
            Owner=owner; Primitive=primitive; PhysicalSeconds=time;
            AcceptedVoltage=accepted.VoltageAminusB; AcceptedCurrent=accepted.CurrentAtoBAmps;
            AcceptedPowerWatts=accepted.AbsorbedPowerWatts; AcceptedFieldEnergyJoules=accepted.StoredEnergyJoules;
            Conditional=conditional; GeometryReport=model.Describe(); EffortUnit=model.Kind==ElementKind.Capacitor?"N m":"N";
        }
        public static MechanicalTuningEndpoint Inspect(ComponentInstanceId owner,PartTemplate template,PartValue value,double ambient,
            IList<LabElement> compiled,IReadOnlyList<NonlinearStorageBinding> storage,TransientResult publication)
        { return new MechanicalTuningEndpoint(owner,template,value,ambient,compiled,storage,publication); }
        private static void Close(double actual,double expected,double floor,string detail)
        {
            if(!double.IsFinite(actual)||!double.IsFinite(expected)||Math.Abs(actual-expected)>floor+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected)))
                throw new ArgumentException(detail);
        }
        public string Describe()
        {
            var text=new StringBuilder("ACCEPTED ELECTRICAL ENDPOINT AT A PRESCRIBED MECHANICAL SETTING\n");
            text.Append("Owner ").Append(Owner).Append("; physical storage primitive ").Append(Primitive).AppendLine();
            text.Append("Accepted time ").Append(N(PhysicalSeconds)).Append(" s; internal voltage ").Append(N(AcceptedVoltage)).Append(" V; internal current ").Append(N(AcceptedCurrent)).AppendLine(" A");
            text.Append("Accepted absorbed electrical power ").Append(N(AcceptedPowerWatts)).Append(" W; accepted field energy ").Append(N(AcceptedFieldEnergyJoules)).AppendLine(" J");
            text.Append("Current prescribed position ").Append(N(Conditional.Position)).Append("; geometry/ambient primary ").Append(N(Conditional.AmbientPrimarySi)).AppendLine(" SI");
            text.Append("CONDITIONAL static coenergy effort at this electrical state: ").Append(N(Conditional.StaticTorqueNmOrForceN)).Append(' ').AppendLine(EffortUnit);
            text.AppendLine("The conditional effort is NOT an accepted mechanical sample. The solver integrates electrical storage at a fixed setting only. Endpoint compatibility does not prove unchanged geometry or material coefficients over earlier history, mechanical work, rotor motion, actuator power or manufacturer force/torque ratings. ESR/DCR and other parasitics remain separate physical circuit branches.");
            text.AppendLine(GeometryReport); return text.ToString();
        }
        public string Csv()
        {
            return "time_s,position,angle_rad,insertion_m,accepted_internal_voltage_v,accepted_internal_current_a,accepted_absorbed_power_w,accepted_field_energy_j,conditional_static_effort,conditional_effort_unit\r\n"
                +N(PhysicalSeconds)+","+N(Conditional.Position)+","+N(Conditional.AngleRadians)+","+N(Conditional.InsertionMetres)+","+N(AcceptedVoltage)+","+N(AcceptedCurrent)+","+N(AcceptedPowerWatts)+","+N(AcceptedFieldEnergyJoules)+","+N(Conditional.StaticTorqueNmOrForceN)+","+EffortUnit+"\r\n";
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
