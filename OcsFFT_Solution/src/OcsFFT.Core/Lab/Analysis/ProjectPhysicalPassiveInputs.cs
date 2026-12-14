using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhysicalPassiveInput
    {
        public string Inventory { get; }
        public ParameterSpec Parameter { get; }
        internal PhysicalPassiveInput(string inventory,ParameterSpec parameter)
        {
            Inventory=inventory;
            Parameter=parameter??throw new ArgumentNullException(nameof(parameter));
        }
    }
    public static class ProjectPhysicalPassiveInputs
    {
        public static IEnumerable<PhysicalPassiveInput> Enumerate(PartValue value)
        {
            var model=value?.Passive??throw new ArgumentException("Complete actual passive construction required.");
            yield return new PhysicalPassiveInput("primary",value.Primary);
            foreach(var parameter in model.Parameters) yield return new PhysicalPassiveInput("equivalent",parameter);
            if(model.Thermal!=null)
                foreach(var parameter in model.Thermal.Parameters) yield return new PhysicalPassiveInput("thermal",parameter);
            if(model.NonlinearStorage!=null)
                foreach(var parameter in model.NonlinearStorage.Parameters) yield return new PhysicalPassiveInput("reversible-storage",parameter);
            if(model.Temperature!=null) yield return new PhysicalPassiveInput("ambient-material",model.Temperature.Coefficient);
            if(model.Tuning!=null)
                foreach(var parameter in model.Tuning.Parameters) yield return new PhysicalPassiveInput("mechanical-setting",parameter);
            if(model.Winding!=null)
                foreach(var parameter in model.Winding.Parameters) yield return new PhysicalPassiveInput("winding-material",parameter);
            if(model.Construction!=null)
                foreach(var parameter in model.Construction.Parameters) yield return new PhysicalPassiveInput("magnetic-construction",parameter);
            if(model.FilmRoll!=null)
                foreach(var parameter in model.FilmRoll.Parameters) yield return new PhysicalPassiveInput("film-roll",parameter);
            if(model.Layered!=null)
                foreach(var parameter in model.Layered.Parameters) yield return new PhysicalPassiveInput("layer-stack",parameter);
            if(model.Oxide!=null)
                foreach(var parameter in model.Oxide.Parameters) yield return new PhysicalPassiveInput("oxide-electrode",parameter);
            if(model.DoubleLayer!=null)
                foreach(var parameter in model.DoubleLayer.Parameters) yield return new PhysicalPassiveInput("double-layer",parameter);
        }
        public static void RequireExact(PartValue value)
        {
            foreach(var input in Enumerate(value))
            {
                try { RetainedPhysicalScalar.Exact(input.Parameter); }
                catch(ArgumentException ex) { throw new ArgumentException(input.Inventory+"/"+input.Parameter.Name+": "+ex.Message,ex); }
            }
        }
        public static string Describe(LabProject project,ComponentInstanceId id)
        {
            if(!project.Values.TryGet(id,out var value)||value.Passive==null) throw new ArgumentException("Actual retained legacy passive required.");
            var part=project.Graph.Component(id)??throw new ArgumentException("Missing authoritative main part.");
            var template=PartLibrary.Resolve(part,project.Values)??throw new ArgumentException("Missing independent physical package.");
            var text=new StringBuilder(id+" | "+value.Passive.Technology+"\n");
            text.Append("Actual definition: ").AppendLine(part.Definition.Value);
            text.Append("Independent physical package: ").AppendLine(template.Footprint.PackageId);
            text.AppendLine("Electrical and physical inputs remain independently retained. Source labels below are original evidence tiers, not a claim of manufacturer validation.");
            foreach(var input in Enumerate(value))
            {
                var p=input.Parameter;
                text.Append(input.Inventory).Append('/').Append(p.Name).Append(" | ").Append(p.Unit).Append(" | ").Append(N(p.Min)).Append(" / ").Append(N(p.Typ)).Append(" / ").AppendLine(N(p.Max));
                text.Append("  ").Append(p.Provenance.Source).Append(" | ").Append(p.Provenance.Reference).Append(" | ").Append(p.Provenance.PageOrFigure).Append(" | ").AppendLine(p.Provenance.Revision);
                if(p.FrequencyValidity!=null) text.AppendLine("  FREQUENCY-QUALIFIED: unrestricted transient adaptation is refused; no spectral certification is invented.");
                if(!p.IsExact) text.AppendLine("  INTERVAL: component model cannot silently select typical values through nominal-infrastructure permission.");
            }
            text.AppendLine("Thermal resistor operation is a simultaneous one-mass backward-Euler energy balance with actual primary Joule heating, TCR and ambient exchange. Storage operation uses differences of Q(V) or flux(I), not C(V)*dV or an L(I)*I substitution.");
            text.AppendLine("Static material/geometry validation is delegated to the original equivalent compiler. Mechanical position is retained configuration, not a time-dependent variable-capacitance or moving-core electromechanical energy solve.");
            return text.ToString();
        }
        public static string Csv(LabProject project,ComponentInstanceId id)
        {
            if(!project.Values.TryGet(id,out var value)||value.Passive==null) throw new ArgumentException("Actual retained passive required.");
            var text=new StringBuilder("component,inventory,name,unit,min,typ,max,source,reference,page,revision,uncertainty_percent,frequency_qualified\n");
            foreach(var input in Enumerate(value))
            {
                var p=input.Parameter;
                text.Append(Q(id.Value)).Append(',').Append(Q(input.Inventory)).Append(',').Append(Q(p.Name)).Append(',').Append(Q(p.Unit)).Append(',')
                    .Append(N(p.Min)).Append(',').Append(N(p.Typ)).Append(',').Append(N(p.Max)).Append(',').Append(p.Provenance.Source).Append(',').Append(Q(p.Provenance.Reference)).Append(',')
                    .Append(Q(p.Provenance.PageOrFigure)).Append(',').Append(Q(p.Provenance.Revision)).Append(',').Append(p.Provenance.UncertaintyPct.HasValue?N(p.Provenance.UncertaintyPct.Value):"").Append(',').Append(p.FrequencyValidity!=null).AppendLine();
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
    }
}
