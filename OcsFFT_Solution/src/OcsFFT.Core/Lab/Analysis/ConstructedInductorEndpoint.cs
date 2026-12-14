using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ConstructedInductorEndpoint
    {
        public ComponentInstanceId Owner { get; }
        public double PhysicalSeconds { get; }
        public double AcceptedStorageCurrent { get; }
        public double AcceptedStorageVoltage { get; }
        public double AcceptedFieldEnergy { get; }
        public double AcceptedStoragePower { get; }
        public double AcceptedCopperCurrent { get; }
        public double AcceptedCopperVoltage { get; }
        public double AcceptedCopperPower { get; }
        public double ReferenceResistance { get; }
        public double AmbientResistance { get; }
        public double AmbientCelsius { get; }
        public double DifferentialHenries { get; }
        public double FluxLinkage { get; }
        public string GeometryReport { get; }
        private ConstructedInductorEndpoint(ComponentInstanceId owner,PartTemplate template,PartValue value,double ambient,
            IList<LabElement> compiled,IReadOnlyList<NonlinearStorageBinding> bindings,TransientResult run)
        {
            if(owner.IsEmpty||template==null||value?.Passive?.Construction==null||compiled==null||bindings==null
                ||run==null||!run.Ok||run.Time==null||run.Time.Length==0||run.BranchStates==null)
                throw new ArgumentException("Winding evidence needs a configured geometry, compiled branches and successful accepted electrical endpoint.");
            var model=value.Passive.Construction;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePackage(template.Footprint);
            model.ValidatePrimary(value.Primary);
            var mainId=new ComponentInstanceId("$passive."+owner.Value+".main");
            var copperId=new ComponentInstanceId("$passive."+owner.Value+".rs");
            var main=Find(compiled,mainId);
            var copper=Find(compiled,copperId);
            var primary=value.Passive.Temperature==null?value.Primary:value.Passive.Temperature.AtAmbient(value.Primary,ambient);
            if(main==null||main.Kind!=ElementKind.Inductor||main.Primary==null||main.Primary.Unit!="H"
                ||main.Primary.Min!=primary.Min||main.Primary.Typ!=primary.Typ||main.Primary.Max!=primary.Max
                ||main.Source!=null||main.SeriesResistance!=null||main.Magnetic!=null||main.PinCarrier!=null||main.RequiredStorageLaw!=null
                ||copper==null||copper.Kind!=ElementKind.Resistor||copper.Primary==null||copper.Source!=null||copper.SeriesResistance!=null
                ||copper.Magnetic!=null||copper.PinCarrier!=null||copper.RequiredStorageLaw!=null)
                throw new ArgumentException("Compiled winding storage or copper branch differs from the current geometry/ambient model.");
            model.RequireAmbientResistance(copper.Primary,ambient);
            RequireTopology(owner,value.Passive,compiled,main,copper);
            NonlinearStorageBinding selectedBinding=null;
            foreach(var binding in bindings)
            {
                if(binding.Owner!=owner) continue;
                if(selectedBinding!=null) throw new ArgumentException("Duplicate winding nonlinear-storage binding.");
                selectedBinding=binding;
            }
            if(value.Passive.NonlinearStorage==null&&selectedBinding!=null
                ||value.Passive.NonlinearStorage!=null&&(selectedBinding==null||selectedBinding.Primitive!=mainId
                    ||!ReferenceEquals(selectedBinding.Model,value.Passive.NonlinearStorage)||selectedBinding.Nominal.Typ!=primary.Typ))
                throw new ArgumentException("Compiled winding nonlinear law is not the selected reversible storage law.");
            double time=run.Time[run.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Invalid accepted winding timestamp.");
            var field=Find(run.BranchStates,mainId);
            var resistance=Find(run.BranchStates,copperId);
            RequireAccepted(field,main,time,true);
            RequireAccepted(resistance,copper,time,false);
            double current=field.CurrentAtoBAmps;
            var law=value.Passive.NonlinearStorage;
            law?.ValidateState(current);
            double energy=law==null?.5*primary.Typ*current*current:law.Energy(primary.Typ,current);
            double flux=law==null?primary.Typ*current:law.Storage(primary.Typ,current);
            double differential=law==null?primary.Typ:law.Differential(primary.Typ,current);
            Close(field.StoredEnergyJoules,energy,1e-18,"Accepted winding field energy does not match the selected geometry/storage law.");
            Close(resistance.VoltageAminusB,resistance.CurrentAtoBAmps*model.ResistanceOhmsAtAmbient(ambient),1e-12,"Accepted copper branch does not satisfy the geometry-derived ambient resistance.");
            Close(resistance.AbsorbedPowerWatts,resistance.CurrentAtoBAmps*resistance.CurrentAtoBAmps*model.ResistanceOhmsAtAmbient(ambient),1e-18,"Accepted copper power does not close to I^2R.");
            if(law!=null)
            {
                if(run.NonlinearStorageByComponent==null||!run.NonlinearStorageByComponent.TryGetValue(owner,out var state)
                    ||state.Kind!=ElementKind.Inductor||state.State!=current)
                    throw new ArgumentException("Accepted winding nonlinear-storage inventory is missing or has another state.");
                Close(state.StoredChargeOrFlux,flux,1e-24,"Accepted winding flux linkage differs from the current law.");
                Close(state.DifferentialValue,differential,1e-24,"Accepted winding differential L differs from the current law.");
                Close(state.StoredEnergyJoules,energy,1e-18,"Accepted nonlinear winding inventory has inconsistent energy.");
            }
            Owner=owner;
            PhysicalSeconds=time;
            AcceptedStorageCurrent=current;
            AcceptedStorageVoltage=field.VoltageAminusB;
            AcceptedFieldEnergy=field.StoredEnergyJoules;
            AcceptedStoragePower=field.AbsorbedPowerWatts;
            AcceptedCopperCurrent=resistance.CurrentAtoBAmps;
            AcceptedCopperVoltage=resistance.VoltageAminusB;
            AcceptedCopperPower=resistance.AbsorbedPowerWatts;
            ReferenceResistance=model.ResistanceOhms();
            AmbientResistance=model.ResistanceOhmsAtAmbient(ambient);
            AmbientCelsius=ambient;
            DifferentialHenries=differential;
            FluxLinkage=flux;
            GeometryReport=model.Describe();
        }
        public static ConstructedInductorEndpoint Inspect(ComponentInstanceId owner,PartTemplate template,PartValue value,double ambient,
            IList<LabElement> compiled,IReadOnlyList<NonlinearStorageBinding> bindings,TransientResult run)
        {
            return new ConstructedInductorEndpoint(owner,template,value,ambient,compiled,bindings,run);
        }
        private static void RequireTopology(ComponentInstanceId owner,PassiveModel model,IList<LabElement> compiled,LabElement main,LabElement copper)
        {
            var terminal=Find(compiled,owner);
            if(terminal==null||terminal.Kind!=ElementKind.CurrentSource||terminal.Primary!=null||terminal.Source==null||terminal.Source.Typ!=0
                ||terminal.Source.Min!=0||terminal.Source.Max!=0||terminal.Source.Unit!="A"||terminal.SeriesResistance!=null
                ||terminal.Magnetic!=null||terminal.PinCarrier!=null||terminal.RequiredStorageLaw!=null||terminal.NetA==terminal.NetB)
                throw new ArgumentException("Constructed inductor needs its exact zero-current terminal readout, not an unrelated published component.");
            if(copper.NetA!=terminal.NetA||main.NetB!=terminal.NetB)
                throw new ArgumentException("Constructed copper/storage primitive orientation differs from the owning terminal pair.");
            var lead=Find(compiled,new ComponentInstanceId("$passive."+owner.Value+".ls"));
            if(model["seriesL"].Typ==0)
            {
                if(lead!=null||copper.NetB!=main.NetA)
                    throw new ArgumentException("Unexpected lead-inductance branch or disconnected copper-to-storage path.");
            }
            else
            {
                var expected=model["seriesL"];
                if(lead==null||lead.Kind!=ElementKind.Inductor||lead.Primary==null||lead.Primary.Unit!="H"||lead.Primary.Min!=expected.Min
                    ||lead.Primary.Typ!=expected.Typ||lead.Primary.Max!=expected.Max||lead.NetA!=copper.NetB||lead.NetB!=main.NetA
                    ||lead.Source!=null||lead.SeriesResistance!=null||lead.Magnetic!=null||lead.PinCarrier!=null||lead.RequiredStorageLaw!=null)
                    throw new ArgumentException("Explicit independent lead inductance differs from the retained copper-to-storage series path.");
            }
        }
        private static LabElement Find(IList<LabElement> elements,ComponentInstanceId owner)
        {
            LabElement found=null;
            foreach(var element in elements)
            {
                if(element==null) throw new ArgumentException("Null compiled constructed-inductor primitive.");
                if(element.Owner!=owner) continue;
                if(found!=null) throw new ArgumentException("Duplicate compiled winding primitive.");
                found=element;
            }
            return found;
        }
        private static TransientBranchState Find(IReadOnlyList<TransientBranchState> states,ComponentInstanceId owner)
        {
            TransientBranchState found=null;
            foreach(var state in states)
            {
                if(state==null) throw new ArgumentException("Null accepted constructed-inductor primitive.");
                if(state.Owner!=owner) continue;
                if(found!=null) throw new ArgumentException("Duplicate accepted winding primitive.");
                found=state;
            }
            return found;
        }
        private static void RequireAccepted(TransientBranchState state,LabElement element,double time,bool storage)
        {
            if(state==null||state.PhysicalSeconds!=time||state.TerminalA!=element.NetA||state.TerminalB!=element.NetB
                ||!storage&&state.StoredEnergyJoules!=0
                ||state.Kind!=element.Kind||state.IsStorage!=storage||state.IsDiode||!state.IsCurrentDetermined||state.StorageDissipationWatts.HasValue)
                throw new ArgumentException("Accepted winding branch is absent, stale, undetermined or has another physical orientation/kind.");
        }
        private static void Close(double actual,double expected,double floor,string detail)
        {
            if(!double.IsFinite(actual)||!double.IsFinite(expected)||Math.Abs(actual-expected)>floor+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected)))
                throw new ArgumentException(detail);
        }
        public string Describe()
        {
            var text=new StringBuilder("ACCEPTED PHYSICAL WINDING ELECTRICAL ENDPOINT\n");
            text.Append("Owner ").Append(Owner.Value).Append("; accepted physical time ").Append(N(PhysicalSeconds)).AppendLine(" s");
            text.Append("Storage branch current ").Append(N(AcceptedStorageCurrent)).Append(" A; voltage ").Append(N(AcceptedStorageVoltage)).Append(" V; absorbed power ").Append(N(AcceptedStoragePower)).AppendLine(" W");
            text.Append("Accepted field energy ").Append(N(AcceptedFieldEnergy)).Append(" J; compatible flux linkage ").Append(N(FluxLinkage)).Append(" Wb turn; differential L ").Append(N(DifferentialHenries)).AppendLine(" H");
            text.Append("Copper branch current ").Append(N(AcceptedCopperCurrent)).Append(" A; voltage ").Append(N(AcceptedCopperVoltage)).Append(" V; accepted copper absorbed power ").Append(N(AcceptedCopperPower)).AppendLine(" W");
            text.AppendLine("Storage and series-copper currents are reported independently, not inferred from a terminal animation or assumed equal when additional branches exist. DCR follows the imposed ambient resistivity law; its accepted power is not a simulated conductor temperature. Compatible flux/tangent is derived from the current selected law and checked against retained nonlinear evidence when present; it is not a field measurement or proof of unchanged historical parameters.");
            text.Append("Imposed conductor ambient ").Append(N(AmbientCelsius)).Append(" C; R ambient ").Append(N(AmbientResistance)).Append(" ohm; R25 ").Append(N(ReferenceResistance)).AppendLine(" ohm");
            text.AppendLine(GeometryReport);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# accepted electrical winding endpoint, not a measured field or temperature\nowner,time_s,storage_A,storage_V,storage_W,field_J,copper_A,copper_V,copper_W,R25_ohm,ambient_c,R_ambient_ohm,differential_L_H,compatible_flux_Wb_turn\n");
            text.Append('"').Append(Owner.Value.Replace("\"","\"\"")).Append("\",").Append(N(PhysicalSeconds)).Append(',').Append(N(AcceptedStorageCurrent)).Append(',')
                .Append(N(AcceptedStorageVoltage)).Append(',').Append(N(AcceptedStoragePower)).Append(',').Append(N(AcceptedFieldEnergy)).Append(',')
                .Append(N(AcceptedCopperCurrent)).Append(',').Append(N(AcceptedCopperVoltage)).Append(',').Append(N(AcceptedCopperPower)).Append(',')
                .Append(N(ReferenceResistance)).Append(',').Append(N(AmbientCelsius)).Append(',').Append(N(AmbientResistance)).Append(',').Append(N(DifferentialHenries)).Append(',').Append(N(FluxLinkage)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
