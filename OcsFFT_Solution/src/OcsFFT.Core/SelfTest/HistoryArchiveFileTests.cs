using System;
using System.IO;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.HistoryArchiveFixture;

namespace Enf.OcsFFT.Core
{
    internal static class HistoryArchiveFileTests
    {
        public static void Run()
        {
            FileRoundTrip();
            NoImplicitOverwrite();
            ExplicitOverwrite();
            FailedWriteKeepsDestination();
            NoTemporaryAfterSuccess();
            UnicodePath();
            NestedExistingDirectory();
            MissingParent();
            MissingRead();
            EmptyPath();
            WhitespacePath();
            NullPath();
            NullArchive();
            DirectoryDestination();
            EmptyFile();
            CorruptFile();
            InvalidUtf8();
            TruncatedUtf8();
            Utf8WithoutBom();
            Utf8BomRefused();
            ReaderRoundTrip();
            ReaderOwnership();
            ReaderFailureOwnership();
            NullReader();
            ChunkedReader();
            TrailingWhitespace();
            InvalidReplacementDoesNotLeakTemporary();
            ReadDoesNotRewrite();
            ExportNoOriginalFileDependency();
            IndependentFileCopies();
        }
        private static void FileRoundTrip()
        {
            InDirectory(directory=>
            {
                var archive=FilledArchive();
                string path=Path.Combine(directory,"history.ocshistory");
                ProjectHistoryFile.Write(path,archive);
                SameArchive(ProjectHistoryFile.Read(path),archive,"verified archive file roundtrip");
            });
        }
        private static void NoImplicitOverwrite()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"history.ocshistory");
                File.WriteAllText(path,"existing data");
                SelfTestHost.CheckThrows<IOException>(()=>ProjectHistoryFile.Write(path,EmptyArchive()),"existing file requires explicit overwrite permission");
                Check(File.ReadAllText(path)=="existing data","refused overwrite preserves original bytes");
            });
        }
        private static void ExplicitOverwrite()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"history.ocshistory");
                ProjectHistoryFile.Write(path,EmptyArchive());
                var replacement=FilledArchive();
                ProjectHistoryFile.Write(path,replacement,true);
                SameArchive(ProjectHistoryFile.Read(path),replacement,"explicit overwrite target");
            });
        }
        private static void FailedWriteKeepsDestination()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"history.ocshistory");
                ProjectHistoryFile.Write(path,EmptyArchive());
                string before=File.ReadAllText(path);
                SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryFile.Write(path,null,true),"null replacement archive refused");
                Check(File.ReadAllText(path)==before,"invalid replacement cannot truncate existing archive");
            });
        }
        private static void NoTemporaryAfterSuccess()
        {
            InDirectory(directory=>
            {
                ProjectHistoryFile.Write(Path.Combine(directory,"history.ocshistory"),FilledArchive());
                Check(Directory.GetFiles(directory).Length==1,"successful replacement leaves only requested archive, not sibling temporary file");
            });
        }
        private static void UnicodePath()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"تاریخچه Ω.ocshistory");
                var archive=FilledArchive();
                ProjectHistoryFile.Write(path,archive);
                SameArchive(ProjectHistoryFile.Read(path),archive,"Unicode archive filename");
            });
        }
        private static void NestedExistingDirectory()
        {
            InDirectory(directory=>
            {
                string nested=Path.Combine(directory,"nested");
                Directory.CreateDirectory(nested);
                string path=Path.Combine(nested,"history.ocshistory");
                ProjectHistoryFile.Write(path,EmptyArchive());
                Check(ProjectHistoryFile.Read(path).Entries.Count==0,"existing nested destination supported without changing working directory");
            });
        }
        private static void MissingParent()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"missing","history.ocshistory");
                SelfTestHost.CheckThrows<DirectoryNotFoundException>(()=>ProjectHistoryFile.Write(path,EmptyArchive()),"history writer does not create unrequested directories");
                Check(!Directory.Exists(Path.GetDirectoryName(path)),"missing parent left untouched");
            });
        }
        private static void MissingRead()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"missing.ocshistory");
                SelfTestHost.CheckThrows<FileNotFoundException>(()=>ProjectHistoryFile.Read(path),"missing archive file reported without creating baseline history");
                Check(!File.Exists(path),"read never creates missing file");
            });
        }
        private static void EmptyPath()
        {
            Reject(()=>ProjectHistoryFile.Write("",EmptyArchive()),"empty output path refused");
        }
        private static void WhitespacePath()
        {
            Reject(()=>ProjectHistoryFile.Read(" \t"),"whitespace input path refused");
        }
        private static void NullPath()
        {
            Reject(()=>ProjectHistoryFile.Read((string)null),"null input path refused without resolving working directory");
        }
        private static void NullArchive()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryFile.Write("unused",null),"null archive refused before filesystem access");
        }
        private static void DirectoryDestination()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"directory-target");
                Directory.CreateDirectory(path);
                bool refused=false;
                try { ProjectHistoryFile.Write(path,EmptyArchive()); }
                catch(IOException) { refused=true; }
                catch(UnauthorizedAccessException) { refused=true; }
                Check(refused&&Directory.Exists(path),"directory cannot be replaced by archive file");
                Check(Directory.GetFiles(directory).Length==0,"failed directory replacement cleans owned temporary file");
            });
        }
        private static void EmptyFile()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"empty");
                File.WriteAllText(path,"");
                Reject(()=>ProjectHistoryFile.Read(path),"empty file is not a default healthy archive");
            });
        }
        private static void CorruptFile()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"corrupt");
                File.WriteAllText(path,"not JSON");
                Reject(()=>ProjectHistoryFile.Read(path),"corrupt file rejected");
                Check(File.ReadAllText(path)=="not JSON","corrupt read does not attempt in-place repair");
            });
        }
        private static void InvalidUtf8()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"bad-encoding");
                File.WriteAllBytes(path,new byte[] {0xFF,0xFE,0xFF});
                SelfTestHost.CheckThrows<DecoderFallbackException>(()=>ProjectHistoryFile.Read(path),"invalid UTF8 not replaced silently");
            });
        }
        private static void TruncatedUtf8()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"truncated-encoding");
                File.WriteAllBytes(path,new byte[] {0xE2,0x82});
                SelfTestHost.CheckThrows<DecoderFallbackException>(()=>ProjectHistoryFile.Read(path),"truncated multibyte UTF8 refused");
            });
        }
        private static void Utf8WithoutBom()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"history");
                ProjectHistoryFile.Write(path,EmptyArchive());
                byte[] bytes=File.ReadAllBytes(path);
                Check(bytes[0]==(byte)'{',"history writer emits UTF8 JSON without BOM");
                Check(bytes.LongLength<=ProjectHistoryFile.MaximumFileBytes,"file output respects explicit byte budget");
            });
        }
        private static void Utf8BomRefused()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"bom");
                byte[] text=Encoding.UTF8.GetBytes(EmptyArchive().ToJson());
                File.WriteAllBytes(path,new byte[] {0xEF,0xBB,0xBF}.Concat(text).ToArray());
                Reject(()=>ProjectHistoryFile.Read(path),"archive reader accepts only explicit strict UTF8 envelope, not hidden BOM token");
            });
        }
        private static void ReaderRoundTrip()
        {
            var archive=FilledArchive();
            using(var reader=new StringReader(archive.ToJson()))
                SameArchive(ProjectHistoryFile.Read(reader),archive,"text-reader archive input");
        }
        private static void ReaderOwnership()
        {
            var reader=new TrackingReader(EmptyArchive().ToJson());
            ProjectHistoryFile.Read(reader);
            Check(!reader.Closed,"archive reader leaves caller-owned text reader open");
            reader.Dispose();
        }
        private static void ReaderFailureOwnership()
        {
            var reader=new TrackingReader("broken");
            Reject(()=>ProjectHistoryFile.Read(reader),"malformed caller-owned reader input refused");
            Check(!reader.Closed,"parse failure does not dispose caller-owned text reader");
            reader.Dispose();
        }
        private static void NullReader()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>ProjectHistoryFile.Read((TextReader)null),"null text reader refused");
        }
        private static void ChunkedReader()
        {
            var archive=FilledArchive();
            using(var reader=new TrackingReader(archive.ToJson()))
            {
                SameArchive(ProjectHistoryFile.Read(reader),archive,"short-read stream fragments");
                Check(reader.Calls>1,"reader loops until EOF rather than assuming first read fills buffer");
            }
        }
        private static void TrailingWhitespace()
        {
            var archive=EmptyArchive();
            using(var reader=new StringReader(archive.ToJson()+"\n \t"))
                SameArchive(ProjectHistoryFile.Read(reader),archive,"outer JSON trailing whitespace");
        }
        private static void InvalidReplacementDoesNotLeakTemporary()
        {
            InDirectory(directory=>
            {
                string target=Path.Combine(directory,"existing-directory");
                Directory.CreateDirectory(target);
                try { ProjectHistoryFile.Write(target,FilledArchive(),true); }
                catch(IOException) { }
                catch(UnauthorizedAccessException) { }
                Check(Directory.GetFiles(directory).Length==0,"failed final replacement deletes only owned sibling temporary");
                Check(Directory.Exists(target),"failed replacement never deletes target directory");
            });
        }
        private static void ReadDoesNotRewrite()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"history");
                ProjectHistoryFile.Write(path,EmptyArchive());
                byte[] before=File.ReadAllBytes(path);
                ProjectHistoryFile.Read(path);
                Check(before.SequenceEqual(File.ReadAllBytes(path)),"successful archive read preserves original bytes");
            });
        }
        private static void ExportNoOriginalFileDependency()
        {
            InDirectory(directory=>
            {
                string path=Path.Combine(directory,"history");
                ProjectHistoryFile.Write(path,FilledArchive());
                var loaded=ProjectHistoryFile.Read(path);
                File.Delete(path);
                Check(ProjectHistoryArchive.FromJson(loaded.ToJson()).Entries.Count==3,"loaded archive independent of open file lifetime");
            });
        }
        private static void IndependentFileCopies()
        {
            InDirectory(directory=>
            {
                string first=Path.Combine(directory,"first");
                string second=Path.Combine(directory,"second");
                var archive=FilledArchive();
                ProjectHistoryFile.Write(first,archive);
                ProjectHistoryFile.Write(second,archive);
                Check(File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)),"archive export deterministic across destination filenames");
            });
        }
    }
}
