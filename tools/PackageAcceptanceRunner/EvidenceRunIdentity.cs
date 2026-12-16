using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

internal static class EvidenceRunIdentity
{
    // Binary and source identities are evidence provenance, not a statement
    // that the binaries were built from this source or that tests passed.
    internal static object Capture(Assembly app)
    {
        string root=FindRoot();
        string head=root==null?null:Git(root,"rev-parse","HEAD");
        if(head!=null&&(head.Length!=40||head.Any(c=>!Uri.IsHexDigit(c)))) head=null;
        string status=root==null?null:Git(root,"status","--porcelain","--untracked-files=normal");
        string sourceDigest=null;
        int sourceFiles=0;
        string sourceError=null;
        try
        {
            if(root!=null)
            {
                var files=SourceFiles(root).OrderBy(p=>Path.GetRelativePath(root,p),StringComparer.Ordinal).ToArray();
                using(var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                {
                    foreach(string file in files)
                    {
                        string relative=Path.GetRelativePath(root,file).Replace('\\','/');
                        digest.AppendData(Encoding.UTF8.GetBytes(relative+"\0"));
                        using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                            digest.AppendData(SHA256.HashData(input));
                    }
                    sourceDigest=Convert.ToHexString(digest.GetHashAndReset()).ToLowerInvariant();
                    sourceFiles=files.Length;
                }
            }
        }
        catch(Exception error) when(error is IOException||error is UnauthorizedAccessException)
        {
            sourceError=error.GetType().Name+": source identity could not be read consistently";
        }
        return new {
            utc=DateTime.UtcNow.ToString("O",System.Globalization.CultureInfo.InvariantCulture),
            gitHead=head,
            gitWorktreeHasChanges=status==null?(bool?)null:status.Length>0,
            appModuleVersion=app.ManifestModule.ModuleVersionId.ToString(),
            appBinarySha256=BinaryDigest(app),
            runnerBinarySha256=BinaryDigest(typeof(EvidenceRunIdentity).Assembly),
            sourceTreeSha256=sourceDigest,
            sourceFilesHashed=sourceFiles,
            sourceIdentityError=sourceError,
            identityScope="App/Core/acceptance-runner source, XAML, JSON and embedded mesh/image assets; generated bin/obj excluded",
            binarySourceCorrespondence="NOT INDEPENDENTLY ESTABLISHED",
            manualVisualAcceptance="NOT PERFORMED"
        };
    }
    private static string BinaryDigest(Assembly assembly)
    {
        try
        {
            if(string.IsNullOrEmpty(assembly.Location)) return null;
            using(var input=File.OpenRead(assembly.Location))
                return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
        }
        catch(Exception error) when(error is IOException||error is UnauthorizedAccessException) { return null; }
    }
    private static string FindRoot()
    {
        var current=new DirectoryInfo(Environment.CurrentDirectory);
        while(current!=null)
        {
            if(Directory.Exists(Path.Combine(current.FullName,"OcsFFT_Solution","src","OcsFFT.App"))) return current.FullName;
            current=current.Parent;
        }
        return null;
    }
    private static IEnumerable<string> SourceFiles(string root)
    {
        var extensions=new HashSet<string>(new[]{".cs",".csproj",".xaml",".json",".obj",".wrl",".png",".jpg",".jpeg",".ico"},StringComparer.OrdinalIgnoreCase);
        var pending=new Stack<string>();
        pending.Push(Path.Combine(root,"OcsFFT_Solution","src","OcsFFT.App"));
        pending.Push(Path.Combine(root,"OcsFFT_Solution","src","OcsFFT.Core"));
        pending.Push(Path.Combine(root,"tools","PackageAcceptanceRunner"));
        while(pending.Count>0)
        {
            string directory=pending.Pop();
            foreach(string file in Directory.EnumerateFiles(directory))
                if(extensions.Contains(Path.GetExtension(file))
                    &&(File.GetAttributes(file)&FileAttributes.ReparsePoint)==0) yield return file;
            foreach(string child in Directory.EnumerateDirectories(directory))
            {
                string name=Path.GetFileName(child);
                if(name.Equals("bin",StringComparison.OrdinalIgnoreCase)||name.Equals("obj",StringComparison.OrdinalIgnoreCase)
                    ||name.Equals(".git",StringComparison.OrdinalIgnoreCase)||name.Equals("node_modules",StringComparison.OrdinalIgnoreCase)) continue;
                // Never follow a repository symlink/reparse point into unrelated
                // user files when collecting a source digest.
                if((File.GetAttributes(child)&FileAttributes.ReparsePoint)!=0) continue;
                pending.Push(child);
            }
        }
    }
    private static string Git(string root,params string[] arguments)
    {
        try
        {
            var start=new ProcessStartInfo("git") {UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true};
            start.ArgumentList.Add("-C"); start.ArgumentList.Add(root);
            foreach(string argument in arguments) start.ArgumentList.Add(argument);
            using(var process=Process.Start(start))
            {
                var output=process.StandardOutput.ReadToEndAsync();
                var errors=process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(5000))
                {
                    process.Kill(true);
                    process.WaitForExit();
                    return null;
                }
                return process.ExitCode==0?output.GetAwaiter().GetResult().Trim():null;
            }
        }
        catch(Exception error) when(error is System.ComponentModel.Win32Exception||error is InvalidOperationException||error is IOException)
        { return null; }
    }
}
