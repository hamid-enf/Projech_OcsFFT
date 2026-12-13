using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class BenchObservationWindow
    {
        private static bool IsReviewError(Exception ex)
        {
            return ex is ArgumentException||ex is InvalidOperationException||ex is IOException
                ||ex is UnauthorizedAccessException||ex is JsonException||ex is FormatException
                ||ex is OverflowException||ex is System.Collections.Generic.KeyNotFoundException;
        }

        private void OpenRule()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog
            {
                Title="Open exact-target explicit observation rule · no source fetch",
                Filter="Observation rule JSON (*.json)|*.json",
                Multiselect=false
            };
            if(dialog.ShowDialog(this)!=true) return;
            Invalidate("Opening explicit rule; previous evaluation invalidated.");
            try
            {
                byte[] bytes=PartReferenceImportWindow.ReadBounded(dialog.FileName,BenchObservationRule.MaximumJsonCharacters*4);
                string json=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff');
                var rule=BenchObservationRule.Parse(json);
                rule.RequireTarget(_history);
                if(!_orientation.Items.Contains(rule.Orientation))
                    throw new ArgumentException("Rule orientation does not appear in pinned original target history; no terminal sign substitution.");
                _loading=true;
                try
                {
                    _fields["name"].Text=rule.Name;
                    _fields["basis"].Text=rule.Basis;
                    _quantity.SelectedItem=rule.Quantity;
                    _orientation.SelectedItem=rule.Orientation;
                    _fields["start"].Text=Number(rule.StartSeconds);
                    _fields["end"].Text=Number(rule.EndSeconds);
                    _fields["lower"].Text=Number(rule.LowerLimit);
                    _fields["upper"].Text=Number(rule.UpperLimit);
                    _fields["minimum"].Text=rule.MinimumKnownSamples.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    _fields["gap"].Text=Number(rule.MaximumPublicationGapSeconds);
                }
                finally
                {
                    _loading=false;
                }
                _status.Text="Loaded exact-target rule fields only. Read the supplied basis and coverage policy, then evaluate explicitly; file loading does not certify a result.";
            }
            catch(Exception ex) when(IsReviewError(ex))
            {
                _status.Text="Rule load refused: "+ex.Message+". No evaluation result is retained as current.";
            }
        }

        private void SaveRule()
        {
            if(_evaluation==null) return;
            string json=_evaluation.Rule.Json;
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Save explicit user observation rule · not calibrated limits",
                Filter="Observation rule JSON (*.json)|*.json",
                DefaultExt=".json",
                AddExtension=true,
                FileName="explicit-observation-rule.json"
            };
            if(dialog.ShowDialog(this)!=true) return;
            string temporary=null;
            try
            {
                temporary=TemporaryFor(dialog.FileName);
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                {
                    writer.Write(json);
                }
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                _status.Text="Explicit rule saved. It contains target identity/orientation and user limits, not source settings, an executable test, a circuit snapshot or a manufacturer verification.";
            }
            catch(Exception ex) when(IsReviewError(ex))
            {
                _status.Text="Rule save refused: "+ex.Message;
            }
            finally
            {
                DeleteTemporary(temporary);
            }
        }

        private void Export()
        {
            if(_evaluation==null) return;
            string temporary=null;
            try
            {
                // Pin the complete immutable exchange before opening a modal
                // save dialog. Live solver publications cannot replace it.
                var files=_evaluation.Export();
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export pinned original-publication check · not whole-run acceptance",
                    Filter="Observation evidence ZIP (*.zip)|*.zip",
                    DefaultExt=".zip",
                    AddExtension=true,
                    FileName="pinned-observation-check.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=TemporaryFor(dialog.FileName);
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                {
                    foreach(var file in files)
                    {
                        var entry=archive.CreateEntry(file.Key,CompressionLevel.Optimal);
                        using(var writer=new StreamWriter(entry.Open(),new UTF8Encoding(false)))
                        {
                            writer.Write(file.Value);
                        }
                    }
                }
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                _status.Text="Pinned observation evidence exported with explicit rule, coverage issues, original dots and text-entry digests. No source document, hardware pass or continuous-signal certificate inferred.";
            }
            catch(Exception ex) when(IsReviewError(ex))
            {
                _status.Text="Pinned observation export refused: "+ex.Message+". No fallback or partial successful export reported.";
            }
            finally
            {
                DeleteTemporary(temporary);
            }
        }

        private static string TemporaryFor(string destination)
        {
            string directory=Path.GetDirectoryName(Path.GetFullPath(destination));
            return Path.Combine(directory,".observation-"+Guid.NewGuid().ToString("N")+".tmp");
        }

        private static void DeleteTemporary(string temporary)
        {
            if(temporary==null) return;
            try
            {
                File.Delete(temporary);
            }
            catch(IOException)
            {
                // Cleanup failure must not disguise the original refusal.
            }
            catch(UnauthorizedAccessException)
            {
                // The selected destination is never substituted silently.
            }
        }
    }
}
