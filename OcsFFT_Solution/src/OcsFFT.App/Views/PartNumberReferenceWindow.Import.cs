using System;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class PartNumberReferenceWindow
    {
        private void OnImportReference(object sender,RoutedEventArgs e)
        {
            try
            {
                var import=new PartReferenceImportWindow(_catalog) {Owner=this};
                import.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                if(import.ShowDialog()!=true||import.AdoptedCatalog==null)
                {
                    _status.Text="Reference import cancelled/not adopted. Existing catalog, circuit and physical session unchanged.";
                    return;
                }
                _catalog=import.AdoptedCatalog;
                _comparisonFirst=null;
                _referenceComparison=null;
                _measurementFirstPad=null;
                _measurement=null;
                _onCatalogAdopted?.Invoke(_catalog,import.AdoptionReceipt);
                Filter();
                _status.Text="Reviewed references adopted into this lab session only. No model/placement/verification enabled. Save the reference catalog explicitly to retain it beyond this lab session.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Reference adoption refused: "+ex.Message+". No electrical model or substitute part was installed.";
            }
        }
        private void OnSaveReferenceCatalog(object sender,RoutedEventArgs e)
        {
            string temporary=null;
            try
            {
                // The complete strict manifest is pinned before the modal
                // save picker. No source path, native file or hidden settings
                // sidecar is automatically written or uploaded.
                string manifest=PartCatalogMerge.Compose(_catalog.Entries);
                var validated=PartNumberCatalog.Parse(manifest);
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Save reference-only catalog · not a circuit or electrical model",
                    Filter="Reference catalog (*.json)|*.json",DefaultExt=".json",AddExtension=true,
                    FileName="reviewed-reference-catalog.json"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".part-catalog-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false))) writer.Write(manifest);
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                _status.Text="Saved "+validated.Entries.Count+" reference identities; manifest SHA-256 "+validated.ManifestSha256
                    +". Reopen explicitly via Stage local reference manifest; the application does not auto-install or simulate this file.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Reference-catalog save refused: "+ex.Message+". No automatic fallback file was written.";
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
