using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitExportBundle
    {
        public IReadOnlyDictionary<string,string> Files { get; }
        public string Manifest { get; }
        public IcCircuitExportBundle(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var graph=new IcCircuitGraph(run,component,endpoint);
            var part=run.Document.Components.Single(p=>p.Id==component);
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal) {
                ["actual-branch-elements.csv"]=graph.Csv(),
                ["actual-branch-elements.txt"]=graph.Describe(),
                ["actual-branch-schematic.svg"]=IcCircuitSchematicSvg.Write(graph),
                ["actual-package-world.obj"]=new IcPackageMesh(part.Analog.Package).Obj(part.Pose),
                ["actual-package-frame.csv"]=new IcPackageFrame(part).Csv(),
                ["actual-lead-capsule-gaps.csv"]=new IcCircuitLeadGeometry(part.Analog.Package).Csv(),
                ["actual-capacitance-matrix.csv"]=new IcCircuitCapacitance(graph).Csv(),
                ["actual-pin-field-identities.csv"]=new IcCircuitFieldIdentity(run,component,endpoint).Csv(),
                ["actual-construction.json"]=AssemblyAnalogJson.Write(part.Analog),
                ["actual-document.json"]=PhysicalAssemblyJson.Write(run.Document),
                ["actual-all-pin-work.csv"]=new IcCircuitPortReview(run,component).Csv(),
                ["actual-branch-work.csv"]=new IcCircuitEnergy(run,component).Csv(),
                ["actual-command-exposure.csv"]=new IcCircuitCommandExposure(run,component).Csv(),
                ["actual-branch-statistics.csv"]=new IcCircuitBranchStatistics(run,component).Csv(),
                ["actual-die-balance.csv"]=new IcCircuitThermalIdentity(run,component).Csv(),
                ["actual-source-evidence.csv"]=new IcCircuitEvidenceReview(run.Document,component).Csv()
            };
            files.Add("README.txt","Retained source-declared equivalent circuit evidence bundle.\nComponent "+component+"; function "+graph.Function+"; accepted endpoint "+endpoint+" at "+graph.End.ToString("G17",CultureInfo.InvariantCulture)+" s.\nNo solver, build or self-test is executed by export. The actual document retains original sources and fields, not a new simulation result. Branch receipts are reconstructed through GeneralIcInterval, not independent manufacturer validation. SVG die routing is explanatory, OBJ geometry is educational fixed package. No noise/local frequency result is mixed into actual transient ledgers. Full retained vector/memory trajectory is not serialized in this bundle; construction JSON alone cannot reproduce accepted receipts without an explicit new solve. SHA256 digests provide file integrity, not authenticity or calibration.\n");
            long bytes=files.Sum(p=>(long)Encoding.UTF8.GetByteCount(p.Value));
            if(bytes>16*1024*1024) throw new ArgumentException("Bounded physical circuit export exceeds 16 MiB; narrow the retained run before export.");
            var manifest=new {
                Format="educational-physical-ic-evidence-bundle-v1",
                Component=component,
                Function=graph.Function.ToString(),
                Endpoint=endpoint,
                Seconds=graph.End,
                Bytes=bytes,
                Files=files.Select(p=>new {Name=p.Key,Utf8Bytes=Encoding.UTF8.GetByteCount(p.Value),Sha256=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p.Value)))}).ToArray(),
                Verification="NotRun; no runtime/manufacturer verification implied"
            };
            Manifest=JsonSerializer.Serialize(manifest,new JsonSerializerOptions {WriteIndented=true});
            files.Add("manifest.json",Manifest);
            Files=new ReadOnlyDictionary<string,string>(files);
        }
    }
}
