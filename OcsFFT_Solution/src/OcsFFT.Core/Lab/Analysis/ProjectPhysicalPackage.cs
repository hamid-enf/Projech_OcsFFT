using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ProjectPhysicalPackage
    {
        public sealed class FileRecord
        {
            public required string Name { get; set; }
            public required int Bytes { get; set; }
            public required string Sha256 { get; set; }
        }
        public sealed class Manifest
        {
            public required int Version { get; set; }
            public required string Kind { get; set; }
            public required string Compilation { get; set; }
            public required List<FileRecord> Files { get; set; }
        }
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {WriteIndented=true,MaxDepth=12,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
        internal const int MaximumArchiveBytes=16777216;
        internal const int MaximumEntryBytes=8388608;
        private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        public static byte[] Write(LabProject source)
        {
            var project=ProjectPhysicalEdits.Copy(source);
            var compiled=ProjectPhysicalCompiler.Compile(project);
            var files=new SortedDictionary<string,byte[]>(StringComparer.Ordinal);
            void Text(string name,string value) => files.Add(name,Encoding.UTF8.GetBytes(value));
            Text("project.ocslab",project.ToJson());
            Text("compilation.txt",compiled.Describe());
            if(compiled.Ok)
            {
                Text("compiled-assembly.json",PhysicalAssemblyJson.Write(compiled.Assembly));
                Text("construction-evidence.csv",AssemblyConstructionLedger.Csv(compiled.Assembly));
            }
            var manifest=new Manifest {
                Version=1,Kind="ocsfft.main-physical-review-package",Compilation=compiled.Ok?"complete":"refused",
                Files=files.Select(pair=>new FileRecord {Name=pair.Key,Bytes=pair.Value.Length,Sha256=Digest(pair.Value)}).ToList()
            };
            Text("manifest.json",JsonSerializer.Serialize(manifest,Options));
            RequireExportBudget(files);
            using(var memory=new MemoryStream())
            {
                using(var archive=new ZipArchive(memory,ZipArchiveMode.Create,true))
                    foreach(var pair in files)
                    {
                        var entry=archive.CreateEntry(pair.Key,CompressionLevel.Optimal);
                        entry.LastWriteTime=new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero);
                        using(var stream=entry.Open()) stream.Write(pair.Value,0,pair.Value.Length);
                    }
                if(memory.Length>16777216) throw new ArgumentException("Compressed physical review package exceeds strict import size budget.");
                return memory.ToArray();
            }
        }
        internal static void RequireExportBudget(IReadOnlyDictionary<string,byte[]> files)
        {
            if(files==null||files.Count<3||files.Count>5)
                throw new ArgumentException("Bounded complete review package inventory required.");
            long total=0;
            foreach(var pair in files)
            {
                if(pair.Value==null||pair.Value.Length>MaximumEntryBytes)
                    throw new ArgumentException("Review package entry exceeds strict eight-megabyte import budget: "+pair.Key);
                total+=pair.Value.Length;
                if(total>MaximumArchiveBytes)
                    throw new ArgumentException("Review package exceeds sixteen-megabyte uncompressed budget.");
            }
        }
        private static void RequireDerivedText(byte[] stored,string expected,string name)
        {
            string actual=new UTF8Encoding(false,true).GetString(stored);
            if(!string.Equals(actual.Replace("\r\n","\n"),expected.Replace("\r\n","\n"),StringComparison.Ordinal))
                throw new ArgumentException("Stored "+name+" differs from the authoritative project compilation.");
        }
        public static LabProject Read(byte[] bytes)
        {
            if(bytes==null||bytes.Length==0||bytes.Length>16777216) throw new ArgumentException("Bounded nonempty main physical review archive required.");
            var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            var allowed=new HashSet<string>(new[] {"manifest.json","project.ocslab","compilation.txt","compiled-assembly.json","construction-evidence.csv"},StringComparer.Ordinal);
            try
            {
                using(var memory=new MemoryStream(bytes,false))
                using(var archive=new ZipArchive(memory,ZipArchiveMode.Read))
                {
                    if(archive.Entries.Count<3||archive.Entries.Count>5) throw new ArgumentException("Unexpected physical review archive inventory.");
                    long total=0;
                    foreach(var entry in archive.Entries)
                    {
                        if(!allowed.Contains(entry.FullName)||files.ContainsKey(entry.FullName)||entry.Length<0||entry.Length>8388608) throw new ArgumentException("Unknown, duplicate, path-bearing or oversized physical archive entry.");
                        total+=entry.Length;
                        if(total>16777216) throw new ArgumentException("Archive expands beyond the bounded physical review budget.");
                        using(var input=entry.Open())
                        using(var output=new MemoryStream())
                        {
                            var buffer=new byte[8192];
                            int count;
                            while((count=input.Read(buffer,0,buffer.Length))>0)
                            {
                                if(output.Length+count>entry.Length||output.Length+count>8388608) throw new ArgumentException("Archive entry length differs from bounded declared content.");
                                output.Write(buffer,0,count);
                            }
                            if(output.Length!=entry.Length) throw new ArgumentException("Truncated physical review archive entry.");
                            files.Add(entry.FullName,output.ToArray());
                        }
                    }
                }
                if(!files.TryGetValue("manifest.json",out var manifestBytes)||!files.ContainsKey("project.ocslab")||!files.ContainsKey("compilation.txt")) throw new ArgumentException("Incomplete physical review archive.");
                string text=new UTF8Encoding(false,true).GetString(manifestBytes);
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=12})) Unique(parsed.RootElement);
                var manifest=JsonSerializer.Deserialize<Manifest>(text,Options)??throw new ArgumentException("Missing review manifest.");
                if(manifest.Version!=1||manifest.Kind!="ocsfft.main-physical-review-package"||manifest.Compilation!="complete"&&manifest.Compilation!="refused") throw new ArgumentException("Unknown physical review package law/status.");
                if(manifest.Files==null||manifest.Files.Any(f=>f==null||string.IsNullOrWhiteSpace(f.Name)||f.Bytes<0||f.Bytes>MaximumEntryBytes
                    ||f.Sha256==null||f.Sha256.Length!=64||f.Sha256.Any(ch=>!char.IsAsciiHexDigit(ch)))||manifest.Files.Count!=files.Count-1||manifest.Files.Select(f=>f.Name).Distinct(StringComparer.Ordinal).Count()!=manifest.Files.Count) throw new ArgumentException("Review digest inventory does not match exact archive entries.");
                foreach(var file in manifest.Files)
                    if(file.Name=="manifest.json"||!files.TryGetValue(file.Name,out var actual)||file.Bytes!=actual.Length||file.Sha256!=Digest(actual)) throw new ArgumentException("Physical review archive digest/length mismatch: "+file.Name);
                var loaded=LabProject.FromJson(new UTF8Encoding(false,true).GetString(files["project.ocslab"]));
                if(!loaded.Ok) throw new ArgumentException("Contained main project is not valid: "+loaded.Detail);
                var compiled=ProjectPhysicalCompiler.Compile(loaded.Project);
                if(compiled.Ok!=(manifest.Compilation=="complete")) throw new ArgumentException("Contained graph no longer reproduces its stated compilation capability.");
                RequireDerivedText(files["compilation.txt"],compiled.Describe(),"compilation report");
                if(compiled.Ok)
                {
                    if(!files.TryGetValue("compiled-assembly.json",out var assembly)||!files.ContainsKey("construction-evidence.csv")) throw new ArgumentException("Missing complete physical compilation/evidence.");
                    var stored=PhysicalAssemblyJson.Read(new UTF8Encoding(false,true).GetString(assembly));
                    if(PhysicalAssemblyJson.Write(stored)!=PhysicalAssemblyJson.Write(compiled.Assembly)) throw new ArgumentException("Stored solver graph differs from actual authoritative main-project compilation.");
                    RequireDerivedText(files["construction-evidence.csv"],AssemblyConstructionLedger.Csv(compiled.Assembly),"construction evidence");
                }
                else if(files.ContainsKey("compiled-assembly.json")||files.ContainsKey("construction-evidence.csv")) throw new ArgumentException("Refused projects cannot carry a claimed complete solver graph/evidence export.");
                return loaded.Project;
            }
            catch(InvalidDataException ex) { throw new ArgumentException("Invalid or truncated physical review archive.",ex); }
            catch(JsonException ex) { throw new ArgumentException("Malformed physical review manifest.",ex); }
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var keys=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in element.EnumerateObject())
                {
                    if(!keys.Add(field.Name)) throw new ArgumentException("Duplicate physical review manifest field.");
                    Unique(field.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var child in element.EnumerateArray()) Unique(child);
        }
    }
}
