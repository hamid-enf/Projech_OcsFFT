using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.App.Lab
{
    internal enum LabLogLevel { Debug, Info, Warning, Error }

    /// <summary>One local diagnostic session; no network or circuit serialization.
    /// Bounded memory and disk. Logging failure must not abort a lab operation.</summary>
    internal sealed class LabDiagnosticLog : IDisposable
    {
        private readonly object _gate=new object();
        private readonly Queue<(LabLogLevel Level,string Text)> _entries=new Queue<(LabLogLevel,string)>();
        private StreamWriter _writer;
        private long _sequence,_bytes,_version;
        private int _characters;
        private bool _disposed;
        private string _fileStatus="Memory only";
        internal string FilePath { get; private set; }="";
        internal string SessionId { get; }=Guid.NewGuid().ToString("N");
        internal long Version { get { lock(_gate) return _version; } }
        internal string FileStatus { get { lock(_gate) return _fileStatus; } }
        internal LabDiagnosticLog(bool persist=true)
        {
            if(!persist) return;
            try
            {
                string directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OcsFFT","Logs","CircuitLab");
                Directory.CreateDirectory(directory);
                FilePath=Path.Combine(directory,"lab-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)+"-"+SessionId+".log");
                _writer=new StreamWriter(new FileStream(FilePath,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false)) {AutoFlush=true};
                _fileStatus="Automatic local file (8 MiB maximum per session)";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException||ex is NotSupportedException||ex is System.Security.SecurityException)
            { _fileStatus="File unavailable; memory logging continues: "+ex.GetType().Name; }
        }
        internal void Write(LabLogLevel level,string area,string message,Exception exception=null)
        {
            lock(_gate)
            {
                if(_disposed) return;
                string detail=exception==null?"":(" | "+exception);
                string text=DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture)+" #"+(++_sequence).ToString(CultureInfo.InvariantCulture)+
                    " ["+level+"] ["+Clean(area,160)+"] thread="+Environment.CurrentManagedThreadId.ToString(CultureInfo.InvariantCulture)+" "+Clean(message,2048)+Clean(detail,16384);
                _entries.Enqueue((level,text)); _characters+=text.Length;
                while(_entries.Count>1500||_characters>512*1024) _characters-=_entries.Dequeue().Text.Length;
                _version++;
                if(_writer==null) return;
                try
                {
                    int bytes=Encoding.UTF8.GetByteCount(text+Environment.NewLine);
                    if(_bytes+bytes>8*1024*1024)
                    {
                        _writer.Dispose(); _writer=null;
                        _fileStatus="File reached 8 MiB limit; bounded memory logging continues";
                        return;
                    }
                    _writer.WriteLine(text); _bytes+=bytes;
                }
                catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ObjectDisposedException)
                {
                    _fileStatus="File write failed; memory logging continues: "+ex.GetType().Name;
                    CloseWriter();
                }
            }
        }
        private static string Clean(string value,int maximum)
        {
            if(value==null) return "";
            if(value.Length>maximum) value=value.Substring(0,maximum)+" [truncated]";
            return value.Replace("\r","\\r").Replace("\n","\\n").Replace("\t","\\t");
        }
        internal string Snapshot(LabLogLevel minimum)
        {
            lock(_gate)
            {
                var text=new StringBuilder();
                text.AppendLine("Circuit Laboratory diagnostics · session "+SessionId);
                text.AppendLine("UTC timestamps; local diagnostics, not measurement/calibration evidence.");
                text.AppendLine("File: "+FilePath); text.AppendLine(_fileStatus);
                text.AppendLine("Memory holds newest 1500 entries / 512 Ki characters; exports may omit earlier events.");
                foreach(var entry in _entries) if(entry.Level>=minimum) text.AppendLine(entry.Text);
                return text.ToString();
            }
        }
        private void CloseWriter()
        {
            try { _writer?.Dispose(); }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ObjectDisposedException) { }
            _writer=null;
        }
        public void Dispose()
        {
            lock(_gate) { if(_disposed) return; _disposed=true; CloseWriter(); }
        }
    }
}
