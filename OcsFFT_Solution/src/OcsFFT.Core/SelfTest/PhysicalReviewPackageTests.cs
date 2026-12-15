using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.PhysicalPersistenceFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalReviewPackageTests
    {
        public static void Run()
        {
            CompleteRoundTrip();
            DeterministicInventory();
            SourceIsolation();
            RefusedRoundTrip();
            CorruptContainer();
            EntryNames();
            DuplicateEntries();
            MissingRequiredEntries();
            ExtraPayload();
            ModifiedProjectDigest();
            ModifiedAssemblyDigest();
            MissingAssembly();
            MissingEvidence();
            InconsistentCompleteStatus();
            InconsistentRefusedStatus();
            InvalidUtf8Project();
            InvalidUtf8Manifest();
            RehashedReportTamper();
            RehashedEvidenceTamper();
            RehashedAssemblyTamper();
            RefusedReportTamper();
            CrossPlatformNewlines();
        }
        private static void CompleteRoundTrip()
        {
            var project=Project();
            string before=project.ToJson();
            byte[] bytes=ProjectPhysicalPackage.Write(project);
            var loaded=ProjectPhysicalPackage.Read(bytes);
            Check(loaded.ToJson()==before,"complete archive restores exact authoritative main project");
            Check(!ReferenceEquals(loaded,project),"restored project does not alias caller's mutable document");
            var compiled=ProjectPhysicalCompiler.Compile(loaded);
            Check(compiled.Ok,"restored project retains complete compilation capability");
            Check(compiled.Assembly!=null,"complete restored package has independently compiled assembly");
            Check(project.ToJson()==before,"package export/import never mutates original project");
        }
        private static void DeterministicInventory()
        {
            var project=Project();
            byte[] first=ProjectPhysicalPackage.Write(project);
            byte[] second=ProjectPhysicalPackage.Write(project);
            Check(first.SequenceEqual(second),"unchanged project package is deterministic within one runtime");
            var files=Unzip(first);
            Check(files.Keys.OrderBy(name=>name,StringComparer.Ordinal).SequenceEqual(new[] {
                "compilation.txt","compiled-assembly.json","construction-evidence.csv","manifest.json","project.ocslab"
            }),"complete archive contains exactly documented review artifacts");
            var manifest=Manifest(files);
            Check(manifest["Version"].GetValue<int>()==1,"existing review package version remains one");
            Check(manifest["Kind"].GetValue<string>()=="ocsfft.main-physical-review-package","existing review package law retained");
            Check(manifest["Compilation"].GetValue<string>()=="complete","manifest distinguishes compilation from solver execution");
            Check(manifest["Files"].AsArray().Count==4,"manifest does not digest itself recursively");
            using var memory=new MemoryStream(first,false);
            using var archive=new ZipArchive(memory,ZipArchiveMode.Read);
            Check(archive.Entries.All(entry=>entry.LastWriteTime.Year==1980),"review artifacts use fixed archive timestamps");
        }
        private static void SourceIsolation()
        {
            var project=Project();
            byte[] bytes=ProjectPhysicalPackage.Write(project);
            string original=project.ToJson();
            var loaded=ProjectPhysicalPackage.Read(bytes);
            var owner=loaded.Graph.Components[0];
            var changed=ProjectPhysicalEdits.Disconnect(loaded,PinId.Of(owner.Id,owner.Pins[0].Name));
            Check(changed.ToJson()!=original,"fixture makes a real independent connectivity edit");
            Check(project.ToJson()==original,"restored-project edits cannot alter original authoring document");
            Check(ProjectPhysicalPackage.Read(bytes).ToJson()==original,"restoring the same bytes does not retain previous caller edits");
        }
        private static void RefusedRoundTrip()
        {
            var project=Project();
            var owner=project.Graph.Components[0];
            var refused=ProjectPhysicalEdits.Disconnect(project,PinId.Of(owner.Id,owner.Pins[0].Name));
            Check(!ProjectPhysicalCompiler.Compile(refused).Ok,"fixture deliberately refuses full compilation");
            var files=Unzip(ProjectPhysicalPackage.Write(refused));
            Check(files.Count==3,"refused package contains only project, report and manifest");
            Check(!files.ContainsKey("compiled-assembly.json"),"refused package never publishes partial assembly");
            Check(!files.ContainsKey("construction-evidence.csv"),"refused package never fabricates completed construction evidence");
            Check(Manifest(files)["Compilation"].GetValue<string>()=="refused","refused capability explicit in manifest");
            var loaded=ProjectPhysicalPackage.Read(Zip(files));
            Check(loaded.ToJson()==refused.ToJson(),"unsupported project is still restorable for author correction");
            Check(!ProjectPhysicalCompiler.Compile(loaded).Ok,"restoration does not silently ground or reconnect unsupported project");
        }
        private static void CorruptContainer()
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(null),"archive requires nonnull bytes");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(Array.Empty<byte>()),"archive cannot be empty");
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(new byte[] {1,2,3,4}),"non-ZIP data is refused");
            var bytes=ProjectPhysicalPackage.Write(Project());
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(bytes.Take(bytes.Length/2).ToArray()),"truncated ZIP container is refused");
            var empty=Zip(Array.Empty<KeyValuePair<string,byte[]>>());
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(empty),"ZIP without required artifacts is refused");
        }
        private static void EntryNames()
        {
            foreach(string name in new[] {"../project.ocslab","folder/project.ocslab","folder\\project.ocslab","/project.ocslab","PROJECT.OCSLAB"})
            {
                var files=CompleteFiles();
                files[name]=files["project.ocslab"];
                files.Remove("project.ocslab");
                RefuseArchive(files,"entry identity is exact and cannot be a path: "+name);
            }
        }
        private static void DuplicateEntries()
        {
            var files=CompleteFiles();
            var entries=files.Where(pair=>pair.Key!="construction-evidence.csv").ToList();
            entries.Add(new KeyValuePair<string,byte[]>("project.ocslab",files["project.ocslab"]));
            byte[] duplicate=Zip(entries);
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(duplicate),
                "duplicate archive identity cannot shadow another authoritative project record");
            entries=files.Take(3).ToList();
            entries.Add(entries[0]);
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(Zip(entries)),
                "duplicate archive identity refused even when container count remains within bounds");
        }
        private static void MissingRequiredEntries()
        {
            foreach(string name in new[] {"manifest.json","project.ocslab","compilation.txt"})
            {
                var files=CompleteFiles();
                files.Remove(name);
                RefuseArchive(files,"required authoritative artifact absent: "+name);
            }
        }
        private static void ExtraPayload()
        {
            var files=CompleteFiles();
            files["untrusted.exe"]=new byte[] {0,1,2};
            RefuseArchive(files,"sixth entry cannot add executable payload");
            files=CompleteFiles();
            files.Remove("construction-evidence.csv");
            files["untrusted.txt"]=new byte[] {0,1,2};
            RefuseArchive(files,"unknown fifth entry cannot substitute for documented evidence");
        }
        private static void ModifiedProjectDigest()
        {
            var files=CompleteFiles();
            Text(files,"project.ocslab",Text(files,"project.ocslab")+" ");
            RefuseArchive(files,"modified project bytes require exact digest and length agreement");
            Check(Manifest(files)["Files"].AsArray().Count==4,"fixture leaves original digest inventory unchanged");
        }
        private static void ModifiedAssemblyDigest()
        {
            var files=CompleteFiles();
            Text(files,"compiled-assembly.json",Text(files,"compiled-assembly.json")+" ");
            RefuseArchive(files,"modified compiled assembly bytes fail manifest check before parsing");
            files=CompleteFiles();
            Text(files,"construction-evidence.csv",Text(files,"construction-evidence.csv")+" ");
            RefuseArchive(files,"modified CSV bytes fail manifest check");
        }
        private static void MissingAssembly()
        {
            var files=CompleteFiles();
            files.Remove("compiled-assembly.json");
            var manifest=Manifest(files);
            var list=manifest["Files"].AsArray();
            list.Remove(list.Single(node=>node["Name"].GetValue<string>()=="compiled-assembly.json"));
            Manifest(files,manifest);
            RefuseArchive(files,"complete capability cannot omit compiled assembly even with matching digest inventory");
        }
        private static void MissingEvidence()
        {
            var files=CompleteFiles();
            files.Remove("construction-evidence.csv");
            var manifest=Manifest(files);
            var list=manifest["Files"].AsArray();
            list.Remove(list.Single(node=>node["Name"].GetValue<string>()=="construction-evidence.csv"));
            Manifest(files,manifest);
            RefuseArchive(files,"complete capability cannot omit construction evidence even with adjusted manifest");
        }
        private static void InconsistentCompleteStatus()
        {
            var project=Project();
            var owner=project.Graph.Components[0];
            var disconnected=ProjectPhysicalEdits.Disconnect(project,PinId.Of(owner.Id,owner.Pins[0].Name));
            var files=Unzip(ProjectPhysicalPackage.Write(disconnected));
            var manifest=Manifest(files);
            manifest["Compilation"]="complete";
            Manifest(files,manifest);
            RefuseArchive(files,"manifest cannot upgrade refused actual project into complete capability");
        }
        private static void InconsistentRefusedStatus()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Compilation"]="refused";
            Manifest(files,manifest);
            RefuseArchive(files,"manifest cannot contradict actual reproducible complete compilation");
        }
        private static void InvalidUtf8Project()
        {
            var files=CompleteFiles();
            files["project.ocslab"]=new byte[] {0xC3,0x28};
            Rehash(files);
            RefuseArchive(files,"strict UTF8 project decoding cannot replace invalid bytes silently");
        }
        private static void InvalidUtf8Manifest()
        {
            var files=CompleteFiles();
            files["manifest.json"]=new byte[] {0xC3,0x28};
            RefuseArchive(files,"strict UTF8 manifest decoding cannot replace invalid bytes silently");
        }
        private static void RehashedReportTamper()
        {
            var files=CompleteFiles();
            Text(files,"compilation.txt","Fabricated complete report with no independently listed actual owners\n");
            Rehash(files);
            RefuseArchive(files,"self-consistent digest cannot certify a report inconsistent with actual compilation");
        }
        private static void RehashedEvidenceTamper()
        {
            var files=CompleteFiles();
            Text(files,"construction-evidence.csv","component,claim\nanything,manufacturer verified\n");
            Rehash(files);
            RefuseArchive(files,"self-consistent digest cannot certify fabricated construction evidence");
        }
        private static void RehashedAssemblyTamper()
        {
            var files=CompleteFiles();
            var record=Object(Text(files,"compiled-assembly.json"));
            var component=record["components"].AsArray().First(node=>node["primitive"]?.GetValue<string>()=="Resistor");
            double old=component["value"]["value"].GetValue<double>();
            component["value"]["value"]=old*1.1;
            Text(files,"compiled-assembly.json",record.ToJsonString());
            Rehash(files);
            RefuseArchive(files,"stored valid assembly must still equal independently compiled authoritative project");
        }
        private static void RefusedReportTamper()
        {
            var project=Project();
            var owner=project.Graph.Components[0];
            var disconnected=ProjectPhysicalEdits.Disconnect(project,PinId.Of(owner.Id,owner.Pins[0].Name));
            var files=Unzip(ProjectPhysicalPackage.Write(disconnected));
            Text(files,"compilation.txt","REFUSED: unrelated diagnostic text that hides the actual problem owner\n");
            Rehash(files);
            RefuseArchive(files,"refused report must preserve independently reproduced diagnostics as well");
        }
        private static void CrossPlatformNewlines()
        {
            var files=CompleteFiles();
            foreach(string name in new[] {"compilation.txt","construction-evidence.csv"})
            {
                string normalized=Text(files,name).Replace("\r\n","\n");
                Text(files,name,normalized.Replace("\n","\r\n"));
            }
            Rehash(files);
            var loaded=ProjectPhysicalPackage.Read(Zip(files));
            Check(ProjectPhysicalCompiler.Compile(loaded).Ok,"CRLF review artifacts remain importable across platform newline conventions");
            foreach(string name in new[] {"compilation.txt","construction-evidence.csv"})
                Text(files,name,Text(files,name).Replace("\r\n","\n"));
            Rehash(files);
            Check(ProjectPhysicalPackage.Read(Zip(files)).ToJson()==loaded.ToJson(),"LF review artifacts restore the same authoritative project");
        }
    }
}
