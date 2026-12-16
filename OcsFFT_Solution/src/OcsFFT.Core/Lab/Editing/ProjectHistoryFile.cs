using System;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>
    /// Explicit user-selected file IO. A sibling temporary file is verified
    /// before replacement. This is not an autosave service, a multi-writer lock
    /// or a claim of power-loss durability on every filesystem.
    /// </summary>
    public static class ProjectHistoryFile
    {
        public const long MaximumFileBytes=(long)ProjectHistoryArchive.MaximumEnvelopeCharacters*4;
        private static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);
        private static string FullPath(string path)
        {
            if(string.IsNullOrWhiteSpace(path)) throw new ArgumentException("History archive path required.");
            string full=Path.GetFullPath(path);
            if(string.IsNullOrEmpty(Path.GetFileName(full)))
                throw new ArgumentException("History archive file name required.");
            string directory=Path.GetDirectoryName(full);
            if(!Directory.Exists(directory))
                throw new DirectoryNotFoundException("History archive destination directory does not exist.");
            return full;
        }
        public static ProjectHistoryArchive Read(string path)
        {
            string full=FullPath(path);
            using(var stream=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length>MaximumFileBytes)
                    throw new ArgumentException("History archive file exceeds byte budget.");
                using(var reader=new StreamReader(stream,StrictUtf8,false,4096))
                    return Read(reader);
            }
        }
        public static ProjectHistoryArchive Read(TextReader reader)
        {
            if(reader==null) throw new ArgumentNullException(nameof(reader));
            var text=new StringBuilder();
            var buffer=new char[4096];
            while(true)
            {
                int remaining=ProjectHistoryArchive.MaximumEnvelopeCharacters-text.Length;
                int count=reader.Read(buffer,0,Math.Min(buffer.Length,remaining+1));
                if(count==0) break;
                if(count>remaining) throw new ArgumentException("History archive text exceeds character budget.");
                text.Append(buffer,0,count);
            }
            return ProjectHistoryArchive.FromJson(text.ToString());
        }
        public static void Write(string path,ProjectHistoryArchive archive,bool overwrite=false)
        {
            if(archive==null) throw new ArgumentNullException(nameof(archive));
            string full=FullPath(path);
            if(File.Exists(full)&&!overwrite)
                throw new IOException("History archive already exists; explicit overwrite permission required.");
            string text=archive.ToJson();
            byte[] bytes=StrictUtf8.GetBytes(text);
            if(bytes.LongLength>MaximumFileBytes)
                throw new ArgumentException("History archive output exceeds byte budget.");
            string temporary=Path.Combine(Path.GetDirectoryName(full),
                "."+Path.GetFileName(full)+"."+Guid.NewGuid().ToString("N")+".tmp");
            bool ownsTemporary=false;
            try
            {
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    ownsTemporary=true;
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                var verified=Read(temporary);
                if(!string.Equals(verified.ToJson(),text,StringComparison.Ordinal))
                    throw new IOException("History archive temporary-file readback differs; destination was not replaced.");
                File.Move(temporary,full,overwrite);
                ownsTemporary=false;
            }
            finally
            {
                if(ownsTemporary)
                {
                    try { File.Delete(temporary); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
            }
        }
    }
}
