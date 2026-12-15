using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicEvidenceRow
    {
        public string Key { get; }
        public string Unit { get; }
        public SourceKind Source { get; }
        public string Reference { get; }
        public bool Exact { get; }
        internal PhotovoltaicEvidenceRow(ParameterSpec scalar)
        {
            Key=scalar.Name;
            Unit=scalar.Unit;
            Source=scalar.Provenance.Source;
            Reference=scalar.Provenance.Reference;
            Exact=scalar.Min==scalar.Typ&&scalar.Typ==scalar.Max;
        }
    }
    public sealed class PhotovoltaicEvidenceReview
    {
        public IReadOnlyList<PhotovoltaicEvidenceRow> Scalars { get; }
        public Provenance PackageEvidence { get; }
        public string Component { get; }
        public PhotovoltaicEvidenceReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent photovoltaic evidence required.");
            Component=component;
            Scalars=Array.AsReadOnly(m.Inputs.Export().Select(p=>new PhotovoltaicEvidenceRow(p)).ToArray());
            PackageEvidence=part.Analog.Package.Evidence;
            if(Scalars.Count!=PhotovoltaicModel.Rules.Count) throw new ArgumentException("Complete actual photovoltaic coefficient provenance inventory required.");
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" explicit photovoltaic law/geometry assumption inventory\n");
            text.AppendLine("Law "+PhotovoltaicModel.Law);
            text.AppendLine("Fixed package evidence "+PackageEvidence.Source+": "+PackageEvidence.Reference);
            foreach(var row in Scalars) text.AppendLine(row.Key+" ["+row.Unit+"] | "+row.Source+" | exact retained coefficient "+row.Exact+" | "+row.Reference);
            text.AppendLine("An exact retained coefficient is a selected assumption, not zero uncertainty or measured truth. Windowed package geometry is independent of optically active area, quantum yield, extraction/recombination lifetimes, depletion field and thermal coefficients. No commercial photodiode spectrum, solar standard-condition rating, noise, dark-current fit, drift-diffusion, detailed balance, avalanche gain, damage or manufacturer pinout calibration follows. Optical absorption is an explicit boundary input and can supply genuine electrical output; this is not a passive dark shunt or an ideal voltage source.");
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
