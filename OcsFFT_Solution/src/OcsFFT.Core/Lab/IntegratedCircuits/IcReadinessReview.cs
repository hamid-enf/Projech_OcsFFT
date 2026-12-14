using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class IcReadinessGate
    {
        public string Key { get; }
        public bool Satisfied { get; }
        public string Detail { get; }
        public IcReadinessGate(string key,bool satisfied,string detail)
        {
            IcGuard.Id(key);
            IcGuard.Text(detail,4000,false);
            Key=key;
            Satisfied=satisfied;
            Detail=detail;
        }
    }
    public static class IcReadinessReview
    {
        private static readonly IReadOnlyList<string> Cases=Array.AsReadOnly(new[] {"datasheet-specifications","typical-application","operating-limits","startup-transient","thermal-fault","regression"});
        public static IReadOnlyList<IcReadinessGate> Inspect(IcLibrary library,string id)
        {
            var part=library?.Parts.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Existing stable IC identity required.");
            var gates=new List<IcReadinessGate>();
            void Gate(string key,bool condition,string detail) => gates.Add(new IcReadinessGate(key,condition,detail));
            bool document=part.DocumentIds.Any(k=>library.Documents.Any(d=>d.Id==k&&d.State==IcEvidenceState.ManufacturerVerified));
            Gate("manufacturer-datasheet",document,"At least one original manufacturer document with exact number/revision and actual retrieval date is required; a product-page research target is insufficient.");
            Gate("lifecycle",part.Lifecycle!=IcLifecycle.Unknown,"Actual original lifecycle evidence is required. Neither legacy age nor modern naming determines active/NRND/obsolete status.");
            var expected=IcRequiredSpecifications.Inventory(part.Category,part.Family);
            var missing=new List<string>();
            foreach(var spec in expected)
            {
                bool known=part.Specifications.Any(s=>s.Key==spec.Key&&s.Unit==spec.Value&&(s.State==IcEvidenceState.ManufacturerVerified||s.State==IcEvidenceState.NotApplicable));
                if(!known) missing.Add(spec.Key);
            }
            Gate("specification-inventory",missing.Count==0,missing.Count==0?"Required fields have explicit verified or not-applicable records; test conditions and original units still require engineering review.":"Unknown/unverified required fields: "+string.Join(", ",missing));
            Gate("package-pinout",part.PinoutIds.Any(id=>library.Pinouts.Any(p=>p.Id==id&&p.State==IcEvidenceState.ManufacturerVerified&&library.Packages.Any(g=>g.Id==p.GeometryId&&g.State==IcEvidenceState.ManufacturerVerified))),"One real package needs a complete original numbered pinout and independently verified physical geometry. Similar package names are not interchangeable dimensions/pin functions.");
            Gate("model",part.ModelIds.Count>0,"A retained actual functional/behavioral/manufacturer model reference is required; no educational equivalent is selected by part-name matching.");
            Gate("adapter-declaration",part.ModelIds.Any(id=>library.Models.Any(m=>m.Id==id&&m.EngineAdapter.Length>0)),"A nonempty declared adapter is an inventory prerequisite only, not proof that the current solver can execute that adapter/model format.");
            foreach(string caseName in Cases)
            {
                bool passed=part.ModelIds.Any(id=>library.Validation.Any(v=>v.ModelId==id&&v.Case==caseName&&v.Status=="Passed"));
                bool failed=part.ModelIds.Any(id=>library.Validation.Any(v=>v.ModelId==id&&v.Case==caseName&&v.Status=="Failed"));
                Gate("validation-"+caseName,passed&&!failed,"Case "+caseName+": explicit executed original-reference evidence must pass with no retained unresolved failure. Missing/NotRun/Unsupported is not a pass; records must be inspected for model/package applicability.");
            }
            if(part.Category==IcCategory.SwitchingRegulator)
            {
                Gate("external-power-stage-contract",false,"IC/module distinction, external magnetics/capacitors/diodes/MOSFETs and averaged-versus-switching adapter capability need explicit actual topology qualification. Catalog data does not establish this gate.");
                if(part.Family=="offline-controller") Gate("offline-safety-scope",false,"No mains operation authorization: isolation, creepage/clearance, enclosure, high-voltage fault and model voltage support remain independently unqualified.");
            }
            if(part.Category==IcCategory.LinearRegulator) Gate("capacitor-stability-contract",part.Curves.Any(c=>c.Key=="output-capacitor-esr-stability"&&c.State==IcEvidenceState.ManufacturerVerified),"Original output-C/ESR/supply/load/temperature stability evidence is independent from a numerically stable first-order pass macro. No measured PSRR/noise or loop-stability claim follows from a generic pole.");
            Gate("current-execution-validation",false,"This inspector never runs tests, builds or manufacturer simulations. Source review cannot satisfy current execution validation; supplied records are retained evidence, not rerun certification.");
            return gates.AsReadOnly();
        }
        public static string Describe(IcLibrary library,string id)
        {
            var part=library?.Parts.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Existing retained IC identity required.");
            var gates=Inspect(library,id);
            var text=new StringBuilder("Independent evidence/readiness gates / "+part.PartNumber+"\n");
            foreach(var gate in gates)
            {
                text.AppendLine((gate.Satisfied?"PRESENT ":"MISSING / UNQUALIFIED ")+gate.Key);
                text.AppendLine("  "+gate.Detail);
            }
            text.AppendLine("A present inventory item is not a numerical run, hardware pass, safety certification or new-design recommendation. No arbitrary completion percentage is calculated. Gate results do not replace explicit scope/model/package validation.");
            return text.ToString();
        }
    }
}
