using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilEvidenceRow
    {
        public string Key { get; }
        public string Unit { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public bool Exact { get; }
        internal MovingCoilEvidenceRow(ParameterSpec scalar)
        {
            Key=scalar.Name;
            Unit=scalar.Unit;
            Source=scalar.Provenance.Source;
            Reference=scalar.Provenance.Reference;
            Exact=scalar.Min==scalar.Typ&&scalar.Typ==scalar.Max;
        }
    }
    public sealed class MovingCoilEvidenceReview
    {
        public IReadOnlyList<MovingCoilEvidenceRow> Scalars { get; }
        public Provenance PackageEvidence { get; }
        public string Component { get; }
        public MovingCoilEvidenceReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Independent moving-coil evidence required.");
            Component=component;
            Scalars=Array.AsReadOnly(m.Inputs.Export().Select(p=>new MovingCoilEvidenceRow(p)).ToArray());
            PackageEvidence=part.Analog.Package.Evidence;
            if(Scalars.Count!=MovingCoilModel.Rules.Count) throw new ArgumentException("Complete actual moving-coil coefficient provenance inventory required.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" explicit moving-coil law/geometry assumption inventory\n");
            text.AppendLine("Law "+MovingCoilModel.Law);
            text.AppendLine("Fixed package evidence "+PackageEvidence.Source+": "+PackageEvidence.Reference);
            foreach(var row in Scalars) text.AppendLine(row.Key+" ["+row.Unit+"] | "+row.Source+" | exact retained coefficient "+row.Exact+" | "+row.Reference);
            text.AppendLine("An exact retained scalar is a numerical assumption, not zero uncertainty or manufacturer calibration. Basket/diaphragm geometry does not determine force factor, piston area, moving mass, suspension, inductance or heat capacity. No calibrated sensitivity, Thiele-Small parameters, room pressure, radiation directivity, cone breakup, eddy loss, hard-stop collision, aging or thermal damage curve is inferred. Acoustic damping is a stated viscous energy boundary, not an acoustic solver.");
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
