using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class LayeredCapacitorEndpoint
    {
        public ComponentInstanceId Owner { get; }
        public double PhysicalSeconds { get; }
        public double InternalVoltage { get; }
        public double? AcceptedMainCurrent { get; }
        public double? AcceptedMainPower { get; }
        public double AcceptedEnergy { get; }
        public double CompatibleCharge { get; }
        public double DifferentialFarads { get; }
        public double ConditionalFieldProxy { get; }
        public double AcceptedSeriesCurrent { get; }
        public double AcceptedSeriesPower { get; }
        public double AmbientCelsius { get; }
        public string GeometryReport { get; }
        private LayeredCapacitorEndpoint(ComponentInstanceId owner,PartTemplate template,PartValue value,double ambient,IList<LabElement> compiled,
            IReadOnlyList<NonlinearStorageBinding> bindings,TransientResult run)
        {
            if(owner.IsEmpty||template==null||value?.Passive?.Layered==null||compiled==null||bindings==null||run==null||!run.Ok
                ||run.Time==null||run.Time.Length==0||run.BranchStates==null) throw new ArgumentException("Accepted publication and current compiled layered construction required.");
            var passive=value.Passive;
            var model=passive.Layered;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePackage(template.Footprint);
            model.ValidatePrimary(value.Primary);
            model.RequireMaterial(passive.Temperature,passive.NonlinearStorage);
            model.CheckAmbient(ambient);
            var expected=passive.Temperature?.AtAmbient(value.Primary,ambient)??value.Primary;
            var mainId=new ComponentInstanceId("$passive."+owner.Value+".main");
            var seriesId=new ComponentInstanceId("$passive."+owner.Value+".rs");
            var main=FindPrimitive(compiled,mainId,ElementKind.Capacitor);
            var series=FindPrimitive(compiled,seriesId,ElementKind.Resistor);
            RequireParameter(main.Primary,expected);
            model.RequireResistance(series.Primary);
            NonlinearStorageBinding binding=null;
            foreach(var candidate in bindings)
            {
                if(candidate.Owner!=owner&&candidate.Primitive!=mainId) continue;
                if(binding!=null||candidate.Owner!=owner||candidate.Primitive!=mainId) throw new ArgumentException("Duplicate or conflicting layered storage binding.");
                binding=candidate;
            }
            var law=passive.NonlinearStorage;
            if((law==null)!=(binding==null)) throw new ArgumentException("Compiled dielectric binding differs from retained material law.");
            if(binding!=null)
            {
                RequireParameter(binding.Nominal,expected);
                model.RequireMaterial(passive.Temperature,binding.Model);
            }
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Invalid accepted layered clock.");
            var state=FindState(run.BranchStates,main,time,true);
            var loss=FindState(run.BranchStates,series,time,false);
            if(!loss.IsCurrentDetermined) throw new ArgumentException("Undetermined accepted series current.");
            law?.ValidateState(state.VoltageAminusB);
            double charge=law?.Storage(expected.Typ,state.VoltageAminusB)??expected.Typ*state.VoltageAminusB;
            double differential=law?.Differential(expected.Typ,state.VoltageAminusB)??expected.Typ;
            double energy=law?.Energy(expected.Typ,state.VoltageAminusB)??.5*expected.Typ*state.VoltageAminusB*state.VoltageAminusB;
            Close(state.StoredEnergyJoules,energy,1e-20,"Accepted field energy does not match current geometry/material/ambient.");
            Close(loss.VoltageAminusB,loss.CurrentAtoBAmps*model.ResistanceOhms,1e-12,"Accepted sheet/contact branch violates V=IR.");
            Close(loss.AbsorbedPowerWatts,loss.CurrentAtoBAmps*loss.CurrentAtoBAmps*model.ResistanceOhms,1e-20,"Accepted sheet/contact branch violates I-squared-R dissipation.");
            NonlinearStorageReadback readback=null;
            run.NonlinearStorageByComponent?.TryGetValue(owner,out readback);
            if((law==null)!=(readback==null)) throw new ArgumentException("Accepted material readback differs from current nonlinear ownership.");
            if(readback!=null)
            {
                if(readback.Kind!=ElementKind.Capacitor) throw new ArgumentException("Accepted storage kind is not capacitive.");
                Close(readback.State,state.VoltageAminusB,1e-12,"Accepted nonlinear voltage does not match main branch.");
                Close(readback.StoredChargeOrFlux,charge,1e-20,"Accepted charge law is incompatible.");
                Close(readback.DifferentialValue,differential,1e-20,"Accepted differential capacitance is incompatible.");
                Close(readback.StoredEnergyJoules,energy,1e-20,"Accepted material energy is incompatible.");
            }
            Owner=owner;
            PhysicalSeconds=time;
            InternalVoltage=state.VoltageAminusB;
            AcceptedMainCurrent=state.IsCurrentDetermined?(double?)state.CurrentAtoBAmps:null;
            AcceptedMainPower=state.IsCurrentDetermined?(double?)state.AbsorbedPowerWatts:null;
            AcceptedEnergy=state.StoredEnergyJoules;
            CompatibleCharge=charge;
            DifferentialFarads=differential;
            ConditionalFieldProxy=InternalVoltage/model["dielectricThickness"].Typ;
            AcceptedSeriesCurrent=loss.CurrentAtoBAmps;
            AcceptedSeriesPower=loss.AbsorbedPowerWatts;
            AmbientCelsius=ambient;
            GeometryReport=model.Describe();
        }
        public static LayeredCapacitorEndpoint Inspect(ComponentInstanceId owner,PartTemplate template,PartValue value,double ambient,IList<LabElement> compiled,
            IReadOnlyList<NonlinearStorageBinding> bindings,TransientResult run)
        {
            return new LayeredCapacitorEndpoint(owner,template,value,ambient,compiled,bindings,run);
        }
        private static LabElement FindPrimitive(IList<LabElement> elements,ComponentInstanceId owner,ElementKind kind)
        {
            LabElement found=null;
            foreach(var element in elements)
            {
                if(element.Owner!=owner) continue;
                if(found!=null) throw new ArgumentException("Duplicate compiled layered primitive.");
                found=element;
            }
            if(found==null||found.Kind!=kind||found.Primary==null||found.Source!=null||found.SeriesResistance!=null||found.Magnetic!=null
                ||found.PinCarrier!=null||found.RequiredStorageLaw!=null) throw new ArgumentException("Missing or incompatible compiled layered primitive.");
            return found;
        }
        private static TransientBranchState FindState(IReadOnlyList<TransientBranchState> states,LabElement element,double time,bool storage)
        {
            TransientBranchState found=null;
            foreach(var state in states)
            {
                if(state.Owner!=element.Owner) continue;
                if(found!=null) throw new ArgumentException("Duplicate accepted layered branch.");
                found=state;
            }
            if(found==null||found.PhysicalSeconds!=time||found.TerminalA!=element.NetA||found.TerminalB!=element.NetB||found.Kind!=element.Kind
                ||found.IsStorage!=storage||found.IsDiode||found.StorageDissipationWatts.HasValue||!storage&&found.StoredEnergyJoules!=0)
                throw new ArgumentException("Accepted layered branch is stale, differently oriented or incompatible with the compiled primitive.");
            return found;
        }
        private static void RequireParameter(ParameterSpec actual,ParameterSpec expected)
        {
            if(actual==null||actual.Name!=expected.Name||actual.Unit!=expected.Unit||actual.Min!=expected.Min||actual.Typ!=expected.Typ||actual.Max!=expected.Max
                ||actual.FrequencyValidity==null||actual.FrequencyValidity.Min!=expected.FrequencyValidity.Min||actual.FrequencyValidity.Max!=expected.FrequencyValidity.Max)
                throw new ArgumentException("Compiled layered reference-at-ambient parameter differs from retained geometry/material.");
        }
        private static void Close(double actual,double expected,double floor,string detail)
        {
            if(!double.IsFinite(actual)||!double.IsFinite(expected)||Math.Abs(actual-expected)>floor+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected))) throw new ArgumentException(detail);
        }
        public string Describe()
        {
            var text=new StringBuilder("ACCEPTED ELECTRICAL LAYERED-CAPACITOR ENDPOINT\n");
            text.Append("Owner ").Append(Owner.Value).Append("; accepted clock ").Append(N(PhysicalSeconds)).Append(" s; imposed ambient ").Append(N(AmbientCelsius)).AppendLine(" C");
            text.Append("Internal voltage ").Append(N(InternalVoltage)).Append(" V; determined main current ").Append(Optional(AcceptedMainCurrent)).AppendLine(" A");
            text.Append("Accepted main absorbed power ").Append(Optional(AcceptedMainPower)).Append(" W; accepted field energy ").Append(N(AcceptedEnergy)).AppendLine(" J");
            text.Append("Compatible charge ").Append(N(CompatibleCharge)).Append(" C; differential capacitance ").Append(N(DifferentialFarads)).AppendLine(" F");
            text.Append("Actual ESR current ").Append(N(AcceptedSeriesCurrent)).Append(" A; actual ESR dissipation ").Append(N(AcceptedSeriesPower)).AppendLine(" W");
            text.Append("Conditional V/d field proxy ").Append(N(ConditionalFieldProxy)).AppendLine(" V/m, not an edge field or a breakdown margin");
            text.AppendLine("Accepted main and ESR currents are independent: other network branches may carry current. Undetermined initial main current/power remains unavailable. Compatibility with current geometry/ambient/law is not proof of unchanged historical inputs, a frequency-qualified transient spectrum, thermal equilibrium or interval energy balance.");
            text.AppendLine(GeometryReport);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# accepted electrical endpoint; compatible charge and uniform-field proxy derived from current geometry/material\nowner,time_s,ambient_C,internal_V,determined_main_A,determined_main_W,accepted_field_J,compatible_charge_C,differential_F,series_A,series_loss_W,conditional_field_V_per_m\n");
            text.Append('"').Append(Owner.Value.Replace("\"","\"\"")).Append("\",").Append(N(PhysicalSeconds)).Append(',').Append(N(AmbientCelsius)).Append(',')
                .Append(N(InternalVoltage)).Append(',').Append(Optional(AcceptedMainCurrent)).Append(',').Append(Optional(AcceptedMainPower)).Append(',')
                .Append(N(AcceptedEnergy)).Append(',').Append(N(CompatibleCharge)).Append(',').Append(N(DifferentialFarads)).Append(',')
                .Append(N(AcceptedSeriesCurrent)).Append(',').Append(N(AcceptedSeriesPower)).Append(',').Append(N(ConditionalFieldProxy)).AppendLine();
            return text.ToString();
        }
        private static string Optional(double? value) => value.HasValue?N(value.Value):"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
