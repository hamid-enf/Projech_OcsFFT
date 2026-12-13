using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FilmRollEndpoint
    {
        public ComponentInstanceId Owner { get; }
        public double PhysicalSeconds { get; }
        public double MainVoltage { get; }
        public double? MainCurrent { get; }
        public double? MainAbsorbedPower { get; }
        public double AcceptedFieldEnergy { get; }
        public double CompatibleCharge { get; }
        public double ThinFilmFieldProxy { get; }
        public double SeriesCurrent { get; }
        public double SeriesVoltage { get; }
        public double SeriesLossPower { get; }
        public string GeometryReport { get; }
        private FilmRollEndpoint(ComponentInstanceId owner,PartTemplate template,PartValue value,IList<LabElement> compiled,TransientResult run)
        {
            if(owner.IsEmpty||template==null||value?.Passive?.FilmRoll==null||compiled==null||run==null||!run.Ok
                ||run.Time==null||run.Time.Length==0||run.BranchStates==null)
                throw new ArgumentException("Film endpoint needs configured geometry, compiled branches and a successful accepted electrical publication.");
            var model=value.Passive.FilmRoll;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePackage(template.Footprint);
            model.ValidatePrimary(value.Primary);
            var mainId=new ComponentInstanceId("$passive."+owner.Value+".main");
            var seriesId=new ComponentInstanceId("$passive."+owner.Value+".rs");
            LabElement main=null,series=null;
            foreach(var element in compiled)
            {
                if(element.Owner==mainId)
                {
                    if(main!=null) throw new ArgumentException("Duplicate compiled main film capacitor.");
                    main=element;
                }
                if(element.Owner==seriesId)
                {
                    if(series!=null) throw new ArgumentException("Duplicate compiled film ESR branch.");
                    series=element;
                }
            }
            RequirePrimitive(main,ElementKind.Capacitor);
            RequirePrimitive(series,ElementKind.Resistor);
            model.ValidatePrimary(main.Primary);
            model.RequireResistance(series.Primary);
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Invalid accepted film clock.");
            var field=Find(run.BranchStates,mainId);
            var loss=Find(run.BranchStates,seriesId);
            RequireState(field,main,time,true);
            RequireState(loss,series,time,false);
            if(!loss.IsCurrentDetermined) throw new ArgumentException("Accepted film ESR current is undetermined.");
            double expectedEnergy=.5*model.CapacitanceFarads()*field.VoltageAminusB*field.VoltageAminusB;
            Close(field.StoredEnergyJoules,expectedEnergy,1e-18,"Accepted film energy differs from current geometry-owned capacitance.");
            Close(loss.VoltageAminusB,loss.CurrentAtoBAmps*model.ResistanceOhms(),1e-12,"Accepted film ESR branch does not satisfy V=IR.");
            Close(loss.AbsorbedPowerWatts,loss.CurrentAtoBAmps*loss.CurrentAtoBAmps*model.ResistanceOhms(),1e-18,"Accepted film series dissipation does not close to I^2R.");
            if(run.NonlinearStorageByComponent!=null&&run.NonlinearStorageByComponent.ContainsKey(owner))
                throw new ArgumentException("Linear film geometry cannot be relabeled with a retained nonlinear-storage publication.");
            Owner=owner;
            PhysicalSeconds=time;
            MainVoltage=field.VoltageAminusB;
            MainCurrent=field.IsCurrentDetermined?(double?)field.CurrentAtoBAmps:null;
            MainAbsorbedPower=field.IsCurrentDetermined?(double?)field.AbsorbedPowerWatts:null;
            AcceptedFieldEnergy=field.StoredEnergyJoules;
            CompatibleCharge=model.CapacitanceFarads()*MainVoltage;
            ThinFilmFieldProxy=MainVoltage/model["filmThickness"].Typ;
            SeriesCurrent=loss.CurrentAtoBAmps;
            SeriesVoltage=loss.VoltageAminusB;
            SeriesLossPower=loss.AbsorbedPowerWatts;
            GeometryReport=model.Describe();
        }
        public static FilmRollEndpoint Inspect(ComponentInstanceId owner,PartTemplate template,PartValue value,IList<LabElement> compiled,TransientResult run)
        {
            return new FilmRollEndpoint(owner,template,value,compiled,run);
        }
        private static void RequirePrimitive(LabElement element,ElementKind kind)
        {
            if(element==null||element.Kind!=kind||element.Primary==null||element.Source!=null||element.SeriesResistance!=null
                ||element.Magnetic!=null||element.PinCarrier!=null||element.RequiredStorageLaw!=null)
                throw new ArgumentException("Missing or incompatible compiled physical film primitive.");
        }
        private static TransientBranchState Find(IReadOnlyList<TransientBranchState> states,ComponentInstanceId owner)
        {
            TransientBranchState found=null;
            foreach(var state in states)
            {
                if(state.Owner!=owner) continue;
                if(found!=null) throw new ArgumentException("Duplicate accepted film branch.");
                found=state;
            }
            return found;
        }
        private static void RequireState(TransientBranchState state,LabElement element,double time,bool storage)
        {
            if(state==null||state.PhysicalSeconds!=time||state.TerminalA!=element.NetA||state.TerminalB!=element.NetB
                ||state.Kind!=element.Kind||state.IsStorage!=storage||state.IsDiode||state.StorageDissipationWatts.HasValue
                ||!storage&&state.StoredEnergyJoules!=0)
                throw new ArgumentException("Film accepted branch is stale, differently oriented or incompatible with the compiled primitive.");
        }
        private static void Close(double actual,double expected,double floor,string detail)
        {
            if(!double.IsFinite(actual)||!double.IsFinite(expected)||Math.Abs(actual-expected)>floor+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected)))
                throw new ArgumentException(detail);
        }
        public string Describe()
        {
            var text=new StringBuilder("ACCEPTED ELECTRICAL FILM-ROLL ENDPOINT\n");
            text.Append("Owner ").Append(Owner.Value).Append("; accepted clock ").Append(N(PhysicalSeconds)).AppendLine(" s");
            text.Append("Internal main V ").Append(N(MainVoltage)).Append(" V; determined main current ").Append(MainCurrent.HasValue?N(MainCurrent.Value):"unavailable").AppendLine(" A");
            text.Append("Accepted field energy ").Append(N(AcceptedFieldEnergy)).Append(" J; compatible main charge ").Append(N(CompatibleCharge)).AppendLine(" C");
            text.Append("Actual ESR branch current ").Append(N(SeriesCurrent)).Append(" A; voltage ").Append(N(SeriesVoltage)).Append(" V; accepted dissipation ").Append(N(SeriesLossPower)).AppendLine(" W");
            text.Append("Conditional V/d field proxy ").Append(N(ThinFilmFieldProxy)).AppendLine(" V/m (not a measured peak edge field or breakdown margin)");
            text.AppendLine("Main and ESR currents are retained independently because absorption/other branches can carry additional current. An undetermined initial main current is left unavailable, not replaced by zero or by the ESR current. Accepted voltage/energy/current compatibility with the current law is not proof of unchanged historical inputs or a frequency-qualified transient spectrum. No foil temperature, heat balance, lifetime or manufacturer rating is inferred.");
            text.AppendLine(GeometryReport);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# accepted electrical endpoint; charge/field proxy derived from the current geometry\nowner,time_s,main_V,determined_main_A,main_absorbed_W,accepted_field_J,compatible_charge_C,series_A,series_V,series_loss_W,conditional_field_V_per_m\n");
            text.Append('"').Append(Owner.Value.Replace("\"","\"\"")).Append("\",").Append(N(PhysicalSeconds)).Append(',').Append(N(MainVoltage)).Append(',')
                .Append(MainCurrent.HasValue?N(MainCurrent.Value):"").Append(',').Append(MainAbsorbedPower.HasValue?N(MainAbsorbedPower.Value):"").Append(',').Append(N(AcceptedFieldEnergy)).Append(',')
                .Append(N(CompatibleCharge)).Append(',').Append(N(SeriesCurrent)).Append(',').Append(N(SeriesVoltage)).Append(',').Append(N(SeriesLossPower)).Append(',').Append(N(ThinFilmFieldProxy)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
