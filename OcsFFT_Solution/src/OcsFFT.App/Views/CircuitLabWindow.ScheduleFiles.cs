using System;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void OnImportRuntimeSchedule(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RunRuntimeScheduleAction(()=>
            {
                var session=RequireRuntimeScheduleOwner();
                var dialog=new Microsoft.Win32.OpenFileDialog
                {
                    Title="Import pending physical event schedule",
                    Filter="Finite-law schedule (*.json)|*.json",
                    CheckFileExists=true,
                    Multiselect=false
                };
                if(dialog.ShowDialog(this)!=true) return "Import canceled; schedule unchanged.";
                string json=ReadBoundedRuntimeSchedule(dialog.FileName);
                var document=TransientScheduleDocument.Parse(json);
                if(document.Entries.Count==0) throw new ArgumentException("The imported schedule has no pending events.");
                var changes=document.Bind(session.ScheduleTargetsSnapshot());
                session.ScheduleChanges(changes);
                return "Imported "+changes.Count+" pending event(s) atomically. Ordered terminal identities and source impedance matched the compiled circuit.";
            });
        }

        private void OnExportRuntimeSchedule(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RunRuntimeScheduleAction(()=>
            {
                var session=RequireRuntimeScheduleOwner();
                var document=TransientScheduleDocument.FromChanges(session.ScheduledChangesSnapshot());
                string json=document.ToJson();
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export pending session events, not a circuit project",
                    Filter="Finite-law schedule (*.json)|*.json",
                    DefaultExt=".json",
                    AddExtension=true,
                    FileName="pending-physical-events.json"
                };
                if(dialog.ShowDialog(this)!=true) return "Export canceled; schedule unchanged.";
                WriteRuntimeScheduleFile(dialog.FileName,json);
                return "Exported "+document.Entries.Count+" pending event(s). This file does not include topology, initial storage, generator law history or accepted waveforms.";
            });
        }

        private void OnExportRuntimeReceipts(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            RunRuntimeScheduleAction(()=>
            {
                // The latest published immutable snapshot is safe during Play.
                // The editor cache is also immutable and usable after Pause.
                var receipts=_runtimeLastPublished==null?_runtimeScheduleReceipts:_runtimeLastPublished.ScheduledEventReceipts;
                if(!_runtimeBusy&&_runtimeSession!=null
                    &&(_runtimeSession.State==SimulationRunState.Paused||_runtimeSession.State==SimulationRunState.Ready))
                    receipts=_runtimeSession.ScheduledReceiptsSnapshot();
                string csv=TransientScheduleReport.AppliedCsv(receipts);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export accepted finite-law receipts",
                    Filter="Accepted event report (*.csv)|*.csv",
                    DefaultExt=".csv",
                    AddExtension=true,
                    FileName="accepted-physical-events.csv"
                };
                if(dialog.ShowDialog(this)!=true) return "Receipt export canceled.";
                WriteRuntimeScheduleFile(dialog.FileName,csv);
                return "Exported "+receipts.Count+" accepted-law receipts. Boundary and first new-law sample are separate physical timestamps; ordinary events are not a complete source-edit replay.";
            });
        }

        private static string ReadBoundedRuntimeSchedule(string path)
        {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length>TransientScheduleDocument.MaximumUtf8Bytes)
                    throw new ArgumentException("Schedule file exceeds the bounded import size.");
                using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true,4096))
                {
                    var text=new StringBuilder();
                    var buffer=new char[4096];
                    int count;
                    while((count=reader.Read(buffer,0,buffer.Length))>0)
                    {
                        if(count>TransientScheduleDocument.MaximumUtf8Bytes-text.Length)
                            throw new ArgumentException("Decoded schedule exceeds the bounded text size.");
                        text.Append(buffer,0,count);
                    }
                    return text.ToString();
                }
            }
        }

        private static void WriteRuntimeScheduleFile(string path,string text)
        {
            string directory=Path.GetDirectoryName(Path.GetFullPath(path));
            string temporary=Path.Combine(directory,".physical-events-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false))) writer.Write(text);
                File.Move(temporary,path,true);
                temporary=null;
            }
            finally
            {
                if(temporary!=null)
                {
                    try { File.Delete(temporary); }
                    catch(IOException) { }
                    catch(UnauthorizedAccessException) { }
                }
            }
        }
    }
}
