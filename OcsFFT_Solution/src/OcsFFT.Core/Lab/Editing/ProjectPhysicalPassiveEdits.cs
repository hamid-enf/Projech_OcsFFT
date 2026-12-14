using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ProjectPhysicalPassiveEdits
    {
        private static PartValue Value(LabProject project,ComponentInstanceId id)
        {
            if(project?.Graph.Component(id)==null||!project.Values.TryGet(id,out var value)||value.Passive==null)
                throw new ArgumentException("Existing authoritative main passive construction required.");
            if(project.PhysicalParts.TryGet(id,out _)) throw new ArgumentException("Independent catalog construction cannot be rewritten as a legacy passive equivalent.");
            return value;
        }
        private static ParameterSpec UserValue(ParameterSpec original,double scalar,string reference)
        {
            if(original==null||!double.IsFinite(scalar)||string.IsNullOrWhiteSpace(reference)||reference.Length>2000)
                throw new ArgumentException("Explicit finite SI value and bounded human evidence/assumption text required.");
            // Never retain the original manufacturer's tier/page after a user
            // changes a number. The original remains in undo history.
            return ParameterSpec.Exact(original.Name,original.Unit,scalar,new Provenance(SourceKind.UserDefined,reference));
        }
        private static PassiveModel Rebuild(PassiveModel old,IDictionary<string,ParameterSpec> equivalent,ResistorThermalModel thermal,NonlinearStorageModel storage,PassiveTemperatureModel temperature)
        {
            return new PassiveModel(old.Kind,old.Technology,old.Ideal,equivalent,thermal,temperature,storage,old.LeakageAcrossPrimary,old.Tuning,old.Winding,old.FilmRoll,old.Layered,old.Oxide,old.DoubleLayer,old.Construction);
        }
        private static LabProject Finish(LabProject source,ComponentInstanceId id,ParameterSpec primary,PassiveModel model)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            next.Values.Set(id,new PartValue(primary,passive:model));
            var component=next.Graph.Component(id);
            var template=PartLibrary.Resolve(component,next.Values)??throw new ArgumentException("Edited model no longer resolves an independent physical package.");
            if(model.FilmRoll!=null) FilmRollGeometry.Create(model.FilmRoll,template.Footprint);
            if(model.Layered!=null) LayeredCapacitorGeometry.Create(model.Layered,template.Footprint);
            if(model.Oxide!=null) OxideCapacitorGeometry.Create(model.Oxide,template.Footprint);
            if(model.DoubleLayer!=null) DoubleLayerCapacitorGeometry.Create(model.DoubleLayer,template.Footprint);
            if(model.Winding!=null) WoundInductorGeometry.Create(model.Winding,template.Footprint);
            if(model.Construction!=null) ConstructedInductorGeometry.Create(model.Construction,template.Footprint);
            next.State=null;
            next.Scope.Invalidate();
            next.DcSupply.InvalidateReadbacks();
            return ProjectPhysicalEdits.Copy(next);
        }
        public static LabProject Coefficient(LabProject source,ComponentInstanceId id,string inventory,string name,double scalar,string evidence)
        {
            var value=Value(source,id);
            var old=value.Passive;
            var equivalent=old.Parameters.ToDictionary(p=>p.Name,StringComparer.Ordinal);
            var thermal=old.Thermal;
            var storage=old.NonlinearStorage;
            var temperature=old.Temperature;
            var primary=value.Primary;
            var selected=ProjectPhysicalPassiveInputs.Enumerate(value).SingleOrDefault(i=>i.Inventory==inventory&&i.Parameter.Name==name)
                ??throw new ArgumentException("Select an exact retained input identity, not a display label or another family's coefficient.");
            var replacement=UserValue(selected.Parameter,scalar,evidence);
            switch(inventory)
            {
                case "primary":
                    if(old.Tuning!=null||old.Winding!=null||old.Construction!=null||old.FilmRoll!=null||old.Layered!=null||old.Oxide!=null||old.DoubleLayer!=null)
                        throw new ArgumentException("This primary is derived from retained material/geometry. Editing a scalar would conflict with physical authority; use the corresponding complete construction editor.");
                    primary=replacement;
                    break;
                case "equivalent":
                    equivalent[name]=replacement;
                    break;
                case "thermal":
                    if(thermal==null) throw new ArgumentException("No retained thermal mass exists.");
                    thermal=new ResistorThermalModel(name==thermal.Resistance.Name?replacement:thermal.Resistance,name==thermal.Capacity.Name?replacement:thermal.Capacity,name==thermal.MaximumCelsius.Name?replacement:thermal.MaximumCelsius);
                    break;
                case "reversible-storage":
                    if(storage==null||storage.Depletion!=null||storage.Diffusion!=null) throw new ArgumentException("Independent passive reversible-storage construction required.");
                    storage=new NonlinearStorageModel(storage.Kind,name==storage.Knee.Name?replacement:storage.Knee,name==storage.ResidualFraction.Name?replacement:storage.ResidualFraction,name==storage.MaximumAbsoluteState.Name?replacement:storage.MaximumAbsoluteState);
                    break;
                case "ambient-material":
                    if(temperature==null) throw new ArgumentException("No retained ambient coefficient exists.");
                    temperature=new PassiveTemperatureModel(replacement,temperature.MinimumCelsius,temperature.MaximumCelsius);
                    break;
                default:
                    throw new ArgumentException("Geometry-owned input requires its complete dedicated editor; no primary/ESR/material consistency law is bypassed.");
            }
            return Finish(source,id,primary,Rebuild(old,equivalent,thermal,storage,temperature));
        }
        public static LabProject ThermalModel(LabProject source,ComponentInstanceId id,double resistanceKelvinPerWatt,double capacityJoulesPerKelvin,double maximumCelsius,string evidence)
        {
            var value=Value(source,id);
            var old=value.Passive;
            if(old.Kind!=ElementKind.Resistor||old.Ideal||old.Thermal==null) throw new ArgumentException("Explicit existing nonideal resistor thermal construction required; a new thermal mass cannot be inferred from body size.");
            var thermal=new ResistorThermalModel(UserValue(old.Thermal.Resistance,resistanceKelvinPerWatt,evidence),UserValue(old.Thermal.Capacity,capacityJoulesPerKelvin,evidence),UserValue(old.Thermal.MaximumCelsius,maximumCelsius,evidence));
            return Finish(source,id,value.Primary,Rebuild(old,old.Parameters.ToDictionary(p=>p.Name,StringComparer.Ordinal),thermal,old.NonlinearStorage,old.Temperature));
        }
        public static LabProject StorageModel(LabProject source,ComponentInstanceId id,double knee,double residualFraction,double maximumState,string evidence)
        {
            var value=Value(source,id);
            var old=value.Passive;
            var law=old.NonlinearStorage??throw new ArgumentException("An explicit retained nonlinear material law is required; no saturation/bias law is inferred from family names.");
            if(law.Depletion!=null||law.Diffusion!=null) throw new ArgumentException("Junction-specific charge laws are independent constructions.");
            var storage=new NonlinearStorageModel(law.Kind,UserValue(law.Knee,knee,evidence),UserValue(law.ResidualFraction,residualFraction,evidence),UserValue(law.MaximumAbsoluteState,maximumState,evidence));
            return Finish(source,id,value.Primary,Rebuild(old,old.Parameters.ToDictionary(p=>p.Name,StringComparer.Ordinal),old.Thermal,storage,old.Temperature));
        }
        public static IReadOnlyList<(string Inventory,string Name,double Value,string Unit)> Editable(LabProject project,ComponentInstanceId id)
        {
            var value=Value(project,id);
            var allowed=new HashSet<string>(new[] {"primary","equivalent","thermal","reversible-storage","ambient-material"},StringComparer.Ordinal);
            return Array.AsReadOnly(ProjectPhysicalPassiveInputs.Enumerate(value).Where(i=>allowed.Contains(i.Inventory)).Select(i=>(i.Inventory,i.Parameter.Name,i.Parameter.Typ,i.Parameter.Unit)).ToArray());
        }
        public static string Explain(LabProject project,ComponentInstanceId id)
        {
            var value=Value(project,id);
            var text=new System.Text.StringBuilder("Atomic actual passive coefficient editing\n");
            text.Append(id).Append(" | ").AppendLine(value.Passive.Technology);
            foreach(var entry in Editable(project,id))
                text.Append(entry.Inventory).Append('/').Append(entry.Name).Append(" = ").Append(entry.Value.ToString("G17",CultureInfo.InvariantCulture)).Append(' ').AppendLine(entry.Unit);
            text.AppendLine("Every changed coefficient becomes explicitly user-defined with the supplied evidence text. Manufacturer provenance is not copied onto altered values. Complete model constructors, material consistency, geometry validation and main-document roundtrip run before adoption. A rejected edit changes nothing.");
            text.AppendLine("Frequency-qualified or uncertain components may remain honestly unsupported by shared unrestricted-transient analysis after a valid document edit. Editing is not manufacturer calibration or permission to remove validity limits from an unchanged original coefficient.");
            return text.ToString();
        }
    }
}
