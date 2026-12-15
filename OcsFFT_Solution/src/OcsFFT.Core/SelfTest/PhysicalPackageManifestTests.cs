using System;
using System.Linq;
using System.Text.Json.Nodes;
using Enf.OcsFFT.Core.Lab.Analysis;
using static Enf.OcsFFT.Core.PhysicalPersistenceFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalPackageManifestTests
    {
        public static void Run()
        {
            VersionAndLaw();
            RequiredFields();
            UnknownFields();
            NullInventory();
            EmptyInventory();
            NullRecord();
            RequiredRecordFields();
            InvalidRecordNames();
            DuplicateRecordNames();
            UnlistedArtifact();
            AbsentArtifact();
            SelfDigest();
            LengthContracts();
            DigestContracts();
            DuplicateJsonFields();
            NonObjectManifest();
            MalformedManifest();
            ExplicitPropertyTypes();
        }
        private static void VersionAndLaw()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Version"]=2;
            Manifest(files,manifest);
            RefuseArchive(files,"unknown manifest version");
            files=CompleteFiles();
            manifest=Manifest(files);
            manifest["Kind"]="different.package";
            Manifest(files,manifest);
            RefuseArchive(files,"unknown manifest law");
            files=CompleteFiles();
            manifest=Manifest(files);
            manifest["Compilation"]="passed";
            Manifest(files,manifest);
            RefuseArchive(files,"compilation capability cannot be replaced by test-pass claim");
        }
        private static void RequiredFields()
        {
            foreach(string field in new[] {"Version","Kind","Compilation","Files"})
            {
                var files=CompleteFiles();
                var manifest=Manifest(files);
                manifest.Remove(field);
                Manifest(files,manifest);
                RefuseArchive(files,"required manifest field absent: "+field);
            }
        }
        private static void UnknownFields()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["AlternateProject"]="hidden.ocslab";
            Manifest(files,manifest);
            RefuseArchive(files,"unknown manifest member cannot carry alternative authority");
            files=CompleteFiles();
            manifest=Manifest(files);
            manifest["Files"][0]["AlternateHash"]="ignored";
            Manifest(files,manifest);
            RefuseArchive(files,"unknown record member cannot carry competing digest");
        }
        private static void NullInventory()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Files"]=null;
            Manifest(files,manifest);
            RefuseArchive(files,"explicit null digest inventory");
        }
        private static void EmptyInventory()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Files"]=new JsonArray();
            Manifest(files,manifest);
            RefuseArchive(files,"empty digest inventory cannot account for actual artifacts");
        }
        private static void NullRecord()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Files"][0]=null;
            Manifest(files,manifest);
            RefuseArchive(files,"explicit null digest record");
        }
        private static void RequiredRecordFields()
        {
            foreach(string field in new[] {"Name","Bytes","Sha256"})
            {
                var files=CompleteFiles();
                var manifest=Manifest(files);
                manifest["Files"][0].AsObject().Remove(field);
                Manifest(files,manifest);
                RefuseArchive(files,"required digest field absent: "+field);
            }
        }
        private static void InvalidRecordNames()
        {
            foreach(string name in new[] {null,""," ","../project.ocslab","PROJECT.OCSLAB"})
            {
                var files=CompleteFiles();
                var manifest=Manifest(files);
                manifest["Files"][0]["Name"]=name;
                Manifest(files,manifest);
                RefuseArchive(files,"digest name must identify one exact actual allowed artifact: "+name);
            }
        }
        private static void DuplicateRecordNames()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            string name=manifest["Files"][0]["Name"].GetValue<string>();
            manifest["Files"][1]["Name"]=name;
            Manifest(files,manifest);
            RefuseArchive(files,"duplicate manifest names cannot hide an unaccounted artifact");
        }
        private static void UnlistedArtifact()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Files"].AsArray().RemoveAt(0);
            Manifest(files,manifest);
            RefuseArchive(files,"every actual nonmanifest artifact requires digest record");
        }
        private static void AbsentArtifact()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Files"][0]["Name"]="not-present.txt";
            Manifest(files,manifest);
            RefuseArchive(files,"digest record cannot name nonexistent artifact");
        }
        private static void SelfDigest()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Files"][0]["Name"]="manifest.json";
            Manifest(files,manifest);
            RefuseArchive(files,"manifest cannot substitute its own digest for an actual artifact");
        }
        private static void LengthContracts()
        {
            foreach(int length in new[] {-1,0,ProjectPhysicalPackage.MaximumEntryBytes+1,int.MaxValue})
            {
                var files=CompleteFiles();
                var manifest=Manifest(files);
                manifest["Files"][0]["Bytes"]=length;
                Manifest(files,manifest);
                RefuseArchive(files,"invalid or inconsistent manifest byte count: "+length);
            }
            var exactFiles=CompleteFiles();
            var exact=Manifest(exactFiles);
            int old=exact["Files"][0]["Bytes"].GetValue<int>();
            exact["Files"][0]["Bytes"]=old+1;
            Manifest(exactFiles,exact);
            RefuseArchive(exactFiles,"one-byte length mismatch is not tolerated");
        }
        private static void DigestContracts()
        {
            foreach(string digest in new[] {null,"","00",new string('G',64),new string('0',64),new string('A',65)})
            {
                var files=CompleteFiles();
                var manifest=Manifest(files);
                manifest["Files"][0]["Sha256"]=digest;
                Manifest(files,manifest);
                RefuseArchive(files,"digest requires exact bounded hash, not a placeholder: "+digest);
            }
            var lowerFiles=CompleteFiles();
            var lower=Manifest(lowerFiles);
            string original=lower["Files"][0]["Sha256"].GetValue<string>();
            lower["Files"][0]["Sha256"]=original.ToLowerInvariant();
            Manifest(lowerFiles,lower);
            if(original.Any(ch=>ch>='A'&&ch<='F'))
                RefuseArchive(lowerFiles,"digest canonical representation remains uppercase and exact");
        }
        private static void DuplicateJsonFields()
        {
            var files=CompleteFiles();
            string original=Text(files,"manifest.json");
            Text(files,"manifest.json","{\"Version\":1,"+original.Substring(1));
            RefuseArchive(files,"duplicate top-level manifest property cannot override selected version");
            files=CompleteFiles();
            original=Text(files,"manifest.json");
            Text(files,"manifest.json",original.Replace("\"Bytes\":","\"Bytes\":0,\"Bytes\":"));
            RefuseArchive(files,"duplicate nested digest property cannot shadow actual length");
        }
        private static void NonObjectManifest()
        {
            foreach(string text in new[] {"null","[]","[1,2,3]","1","true","\"manifest\""})
            {
                var files=CompleteFiles();
                Text(files,"manifest.json",text);
                RefuseArchive(files,"manifest root must be explicit object: "+text);
            }
        }
        private static void MalformedManifest()
        {
            foreach(string text in new[] {"","{","{\"Version\":1,}","{ /* comment */ }","{} trailing"})
            {
                var files=CompleteFiles();
                Text(files,"manifest.json",text);
                RefuseArchive(files,"strict JSON manifest grammar: "+text);
            }
        }
        private static void ExplicitPropertyTypes()
        {
            var files=CompleteFiles();
            var manifest=Manifest(files);
            manifest["Version"]="1";
            Manifest(files,manifest);
            RefuseArchive(files,"manifest version cannot be coerced from string");
            files=CompleteFiles();
            manifest=Manifest(files);
            manifest["Files"][0]["Bytes"]="1";
            Manifest(files,manifest);
            RefuseArchive(files,"digest byte count cannot be coerced from string");
            files=CompleteFiles();
            manifest=Manifest(files);
            manifest["Kind"]=1;
            Manifest(files,manifest);
            RefuseArchive(files,"manifest law must be an exact string identity");
        }
    }
}
