using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceEvidenceRow
    {
        public string Key { get; }
        public string Unit { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public bool Exact { get; }
        internal ShuntReferenceEvidenceRow(ParameterSpec scalar)
        {
            Key=scalar.Name;
            Unit=scalar.Unit;
            Source=scalar.Provenance.Source;
            Reference=scalar.Provenance.Reference;
            Exact=scalar.Min==scalar.Typ&&scalar.Typ==scalar.Max;
        }
    }
    public sealed class ShuntReferenceEvidenceReview
    {
        public IReadOnlyList<ShuntReferenceEvidenceRow> Scalars { get; }
        public Provenance PackageEvidence { get; }
        public string Component { get; }
        public ShuntReferenceEvidenceReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt-reference evidence required.");
            Component=component;
            Scalars=Array.AsReadOnly(m.Inputs.Export().Select(p=>new ShuntReferenceEvidenceRow(p)).ToArray());
            PackageEvidence=part.Analog.Package.Evidence;
            if(Scalars.Count!=ShuntReferenceModel.Rules.Count) throw new ArgumentException("Complete actual shunt-reference coefficient provenance inventory required.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" explicit shunt-reference law/geometry assumption inventory\n");
            text.AppendLine("Law "+ShuntReferenceModel.Law);
            text.AppendLine("Fixed package evidence "+PackageEvidence.Source+": "+PackageEvidence.Reference);
            foreach(var row in Scalars) text.AppendLine(row.Key+" ["+row.Unit+"] | "+row.Source+" | exact retained coefficient "+row.Exact+" | "+row.Reference);
            text.AppendLine("An exact retained coefficient is a selected assumption, not zero uncertainty or measured truth. Axial package geometry is independent of knee, lead resistance, depletion field and thermal coefficients. No commercial Zener, buried-reference, bandgap, noise, drift, aging, avalanche multiplication, tunnelling, diffusion storage or damage calibration follows from attribution. This is a passive phenomenological avalanche shunt, not an internally powered precision reference IC or hidden nominal voltage source.");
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
