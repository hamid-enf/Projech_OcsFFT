using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.PhysicalPersistenceFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalPackageBudgetTests
    {
        public static void Run()
        {
            ExactExportLimits();
            PerEntryLimit();
            TotalExportLimit();
            NullExportContent();
            InventoryLimits();
            CompressedInputLimit();
            EntryExpansionLimit();
        }
        private static Dictionary<string,byte[]> Files(byte[] project,byte[] report,byte[] manifest)
        {
            return new Dictionary<string,byte[]>(StringComparer.Ordinal) {
                ["project.ocslab"]=project,["compilation.txt"]=report,["manifest.json"]=manifest
            };
        }
        private static void ExactExportLimits()
        {
            byte[] block=new byte[ProjectPhysicalPackage.MaximumEntryBytes];
            var files=Files(block,block,Array.Empty<byte>());
            ProjectPhysicalPackage.RequireExportBudget(files);
            Check(files["project.ocslab"].Length==8388608,"exact eight-megabyte entry boundary is not rejected by export budget");
            Check((long)files["project.ocslab"].Length+files["compilation.txt"].Length==16777216,
                "exact aggregate budget uses byte count, not compressed length or character count");
            Check(files.Count==3,"budget guard does not mutate or drop artifact inventory");
        }
        private static void PerEntryLimit()
        {
            var files=Files(new byte[ProjectPhysicalPackage.MaximumEntryBytes+1],Array.Empty<byte>(),Array.Empty<byte>());
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.RequireExportBudget(files),
                "writer refuses one oversized entry even when total remains below archive budget");
            Check(files["project.ocslab"].Length==ProjectPhysicalPackage.MaximumEntryBytes+1,
                "export budget refusal does not truncate actual authoritative project");
        }
        private static void TotalExportLimit()
        {
            byte[] block=new byte[ProjectPhysicalPackage.MaximumEntryBytes];
            var files=Files(block,block,new byte[1]);
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.RequireExportBudget(files),
                "writer refuses aggregate budget overflow even when each entry fits import limit");
            Check(files["manifest.json"].Length==1,"aggregate refusal cannot erase manifest to fit budget");
        }
        private static void NullExportContent()
        {
            var files=Files(null,Array.Empty<byte>(),Array.Empty<byte>());
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.RequireExportBudget(files),
                "writer requires actual byte payload rather than null artifact");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.RequireExportBudget(null),
                "writer budget requires actual artifact inventory");
        }
        private static void InventoryLimits()
        {
            var files=Files(Array.Empty<byte>(),Array.Empty<byte>(),Array.Empty<byte>());
            files.Remove("manifest.json");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.RequireExportBudget(files),
                "writer cannot accept fewer than the three required archive artifacts");
            files["manifest.json"]=Array.Empty<byte>();
            files["compiled-assembly.json"]=Array.Empty<byte>();
            files["construction-evidence.csv"]=Array.Empty<byte>();
            ProjectPhysicalPackage.RequireExportBudget(files);
            Check(files.Count==5,"budget guard permits documented complete five-artifact shape");
            files["extra.txt"]=Array.Empty<byte>();
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.RequireExportBudget(files),
                "writer budget cannot accept an expanded undocumented artifact inventory");
        }
        private static void CompressedInputLimit()
        {
            var bytes=new byte[ProjectPhysicalPackage.MaximumArchiveBytes+1];
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(bytes),
                "oversized input is refused before attempting decompression or JSON interpretation");
        }
        private static void EntryExpansionLimit()
        {
            var files=CompleteFiles();
            files["project.ocslab"]=new byte[ProjectPhysicalPackage.MaximumEntryBytes+1];
            byte[] compressed=Zip(files);
            Check(compressed.Length<ProjectPhysicalPackage.MaximumArchiveBytes,
                "fixture demonstrates compressed length alone cannot establish safe entry size");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(compressed),
                "reader refuses highly compressible oversized entry before materializing unbounded content");
        }
    }
}
