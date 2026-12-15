using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalPersistenceFixture
    {
        internal static LabProject Project()
        {
            return ProjectPhysicalEdits.ImportAssembly(AssemblyAnalogRecipes.Potentiometer());
        }
        internal static Dictionary<string,byte[]> CompleteFiles()
        {
            return Unzip(ProjectPhysicalPackage.Write(Project()));
        }
        internal static Dictionary<string,byte[]> Unzip(byte[] archiveBytes)
        {
            var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            using var memory=new MemoryStream(archiveBytes,false);
            using var archive=new ZipArchive(memory,ZipArchiveMode.Read);
            foreach(var entry in archive.Entries)
            {
                using var input=entry.Open();
                using var output=new MemoryStream();
                input.CopyTo(output);
                files.Add(entry.FullName,output.ToArray());
            }
            return files;
        }
        internal static byte[] Zip(IEnumerable<KeyValuePair<string,byte[]>> files)
        {
            using var memory=new MemoryStream();
            using(var archive=new ZipArchive(memory,ZipArchiveMode.Create,true))
            {
                foreach(var file in files)
                {
                    var entry=archive.CreateEntry(file.Key,CompressionLevel.Optimal);
                    entry.LastWriteTime=new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero);
                    using var output=entry.Open();
                    output.Write(file.Value);
                }
            }
            return memory.ToArray();
        }
        internal static JsonObject Object(string json)
        {
            return JsonNode.Parse(json)?.AsObject()??throw new ArgumentException("Fixture requires explicit JSON object.");
        }
        internal static string Text(Dictionary<string,byte[]> files,string name)
        {
            return new UTF8Encoding(false,true).GetString(files[name]);
        }
        internal static void Text(Dictionary<string,byte[]> files,string name,string value)
        {
            files[name]=new UTF8Encoding(false,true).GetBytes(value);
        }
        internal static JsonObject Manifest(Dictionary<string,byte[]> files)
        {
            return Object(Text(files,"manifest.json"));
        }
        internal static void Manifest(Dictionary<string,byte[]> files,JsonObject manifest)
        {
            Text(files,"manifest.json",manifest.ToJsonString());
        }
        internal static void Rehash(Dictionary<string,byte[]> files)
        {
            var manifest=Manifest(files);
            foreach(var node in manifest["Files"].AsArray())
            {
                var record=node.AsObject();
                string name=record["Name"].GetValue<string>();
                if(!files.TryGetValue(name,out var bytes)) continue;
                record["Bytes"]=bytes.Length;
                record["Sha256"]=Convert.ToHexString(SHA256.HashData(bytes));
            }
            Manifest(files,manifest);
        }
        internal static JsonObject Component(PhysicalAssemblyDocument graph,string id)
        {
            return Object(PhysicalAssemblyJson.WriteComponentConstruction(graph.Components.Single(part=>part.Id==id)));
        }
        internal static void Check(bool condition,string message)
        {
            SelfTestHost.Check(condition,"physical persistence: "+message);
        }
        internal static void RefuseArchive(Dictionary<string,byte[]> files,string message)
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>ProjectPhysicalPackage.Read(Zip(files)),
                "physical archive refusal: "+message);
        }
        internal static void RefuseComponent(JsonObject component,string message)
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.ReadComponentConstruction(component.ToJsonString()),
                "physical component refusal: "+message);
        }
        internal static void RefuseDocument(JsonObject document,string message)
        {
            SelfTestHost.CheckThrows<ArgumentException>(()=>PhysicalAssemblyJson.Read(document.ToJsonString()),
                "physical assembly refusal: "+message);
        }
    }
}
