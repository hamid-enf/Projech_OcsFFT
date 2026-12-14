using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricEvidenceRow
    {
        public string Key { get; }
        public string Unit { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public bool Exact { get; }
        internal ThermoelectricEvidenceRow(ParameterSpec scalar)
        {
            Key=scalar.Name;
            Unit=scalar.Unit;
            Source=scalar.Provenance.Source;
            Reference=scalar.Provenance.Reference;
            Exact=scalar.Min==scalar.Typ&&scalar.Typ==scalar.Max;
        }
    }
    public sealed class ThermoelectricEvidenceReview
    {
        public IReadOnlyList<ThermoelectricEvidenceRow> Scalars { get; }
        public Provenance PackageEvidence { get; }
        public string Component { get; }
        public ThermoelectricEvidenceReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent thermoelectric evidence required.");
            Component=component;
            Scalars=Array.AsReadOnly(m.Inputs.Export().Select(p=>new ThermoelectricEvidenceRow(p)).ToArray());
            PackageEvidence=part.Analog.Package.Evidence;
            if(Scalars.Count!=ThermoelectricModel.Rules.Count) throw new ArgumentException("Complete actual thermoelectric coefficient provenance inventory required.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" explicit thermoelectric law/geometry assumption inventory\n");
            text.AppendLine("Law "+ThermoelectricModel.Law);
            text.AppendLine("Fixed package evidence "+PackageEvidence.Source+": "+PackageEvidence.Reference);
            foreach(var row in Scalars) text.AppendLine(row.Key+" ["+row.Unit+"] | "+row.Source+" | exact retained coefficient "+row.Exact+" | "+row.Reference);
            text.AppendLine("An exact retained coefficient is a selected assumption, not zero uncertainty or experimental truth. Package evidence is separate from alpha, electrical resistance, heat capacities and contact conductance. No commercial module rating, leg material identity or calibrated cooling curve follows from an attribution label. Constant alpha omits Thomson heating; distributed temperature profiles, radiation, stress, degradation and temperature-dependent material transport are not inferred. Two lumped faces and prescribed reservoirs are explicit approximations.");
            return text.ToString();
        }
        public string Csv()
        {
            string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("key,unit,source,reference,exact_selected_scalar\n");
            foreach(var row in Scalars) text.AppendLine(string.Join(",",Q(row.Key),Q(row.Unit),row.Source,Q(row.Reference),row.Exact?"1":"0"));
            return text.ToString();
        }
    }
}
