using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>Write a small report archive beside its destination before
    /// replacing it. A failed serialization/write leaves the old report intact.
    /// Entry names are flat authored report names, never imported ZIP paths.</summary>
    internal static class LabTextArchive
    {
        internal static void Write(string destination,IReadOnlyDictionary<string,string> files)
        {
            if(string.IsNullOrWhiteSpace(destination)||files==null||files.Count==0||files.Count>64)
                throw new ArgumentException("A report archive needs a destination and 1..64 text entries.");
            long characters=0;
            foreach(var entry in files)
            {
                if(string.IsNullOrWhiteSpace(entry.Key)||entry.Key.Length>120||entry.Key=="."||entry.Key==".."
                    ||entry.Key.IndexOfAny(new[]{'/','\\',':','\0','\r','\n'})>=0||entry.Value==null)
                    throw new ArgumentException("Report entry names must be flat nonempty names with text contents.");
                characters=checked(characters+entry.Value.Length);
                if(characters>32*1024*1024) throw new ArgumentException("Report archive text exceeds its bounded export budget.");
            }
            string target=Path.GetFullPath(destination);
            string temporary=Path.Combine(Path.GetDirectoryName(target),".lab-report-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(file,ZipArchiveMode.Create))
                    foreach(var entry in files)
                        using(var writer=new StreamWriter(archive.CreateEntry(entry.Key).Open(),new UTF8Encoding(false))) writer.Write(entry.Value);
                File.Move(temporary,target,true);
            }
            finally
            {
                try { if(File.Exists(temporary)) File.Delete(temporary); }
                catch(IOException) { }
                catch(UnauthorizedAccessException) { }
            }
        }
    }
}
