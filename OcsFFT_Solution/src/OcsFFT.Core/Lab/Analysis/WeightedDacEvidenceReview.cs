using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class WeightedDacEvidenceRow
    {
        public string Key { get; }
        public string Unit { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public bool Exact { get; }
        internal WeightedDacEvidenceRow(ParameterSpec scalar)
        {
            Key=scalar.Name;
            Unit=scalar.Unit;
            Source=scalar.Provenance.Source;
            Reference=scalar.Provenance.Reference;
            Exact=scalar.Min==scalar.Typ&&scalar.Typ==scalar.Max;
        }
    }
    public sealed class WeightedDacEvidenceReview
    {
        public IReadOnlyList<WeightedDacEvidenceRow> Scalars { get; }
        public Provenance PackageEvidence { get; }
        public string Component { get; }
        public WeightedDacEvidenceReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.WeightedDac??throw new ArgumentException("Independent weighted-dac evidence required.");
            Component=component;
            Scalars=Array.AsReadOnly(m.Inputs.Export().Select(p=>new WeightedDacEvidenceRow(p)).ToArray());
            PackageEvidence=part.Analog.Package.Evidence;
            if(Scalars.Count!=WeightedDacModel.Rules.Count) throw new ArgumentException("Complete actual weighted-dac coefficient provenance inventory required.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" explicit weighted-dac law/geometry assumption inventory\n");
            text.AppendLine("Law "+WeightedDacModel.Law);
            text.AppendLine("Fixed package evidence "+PackageEvidence.Source+": "+PackageEvidence.Reference);
            foreach(var row in Scalars) text.AppendLine(row.Key+" ["+row.Unit+"] | "+row.Source+" | exact retained coefficient "+row.Exact+" | "+row.Reference);
            text.AppendLine("An exact retained scalar means one explicitly selected numerical value, not zero uncertainty or physical truth. A provenance label alone does not establish datasheet linkage, manufacturer verification or measured calibration. Geometry provenance is separate from electrical coefficient provenance; explanatory gate graphics are not transistor layout evidence. Missing device phenomena include body/ESD diodes, rail clamps, backpower, breakdown, noise, distributed substrate coupling and a transistor-level transmission-gate fit. Neither full-conduction resistance nor gray-band thresholds should be silently presented as a named commercial part specification.");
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
