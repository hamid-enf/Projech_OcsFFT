using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private PartNumberCatalog _sessionPartReferenceCatalog;
        private readonly Queue<string> _referenceAdoptionReceipts=new Queue<string>();
        private PartNumberCatalog CurrentReferenceCatalog { get { return _sessionPartReferenceCatalog??PartNumberCatalog.Default; } }
        private void AcceptReferenceCatalog(PartNumberCatalog catalog,string receipt)
        {
            _sessionPartReferenceCatalog=catalog;
            if(_referenceAdoptionReceipts.Count>=8) _referenceAdoptionReceipts.Dequeue();
            _referenceAdoptionReceipts.Enqueue(receipt);
            LabLog(Enf.OcsFFT.App.Lab.LabLogLevel.Info,"parts.reference.adopted","Session reference catalog changed; no solver or project modification.");
        }
        private IReadOnlyDictionary<string,string> CurrentPartLibraryEvidence()
        {
            try
            {
                var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
                foreach(var entry in PartLibraryEvidenceInventory.Create(CurrentReferenceCatalog)) files.Add(entry.Key,entry.Value);
                files.Add("reference-catalog-session.txt","Session-local reference library, not circuit document/model state. Not autosaved. Recent adoption receipts are bounded at eight; older receipt loss is not a complete import audit.\n"
                    +string.Join("\n\n",_referenceAdoptionReceipts));
                files.Add("reference-catalog-manifest.json",PartCatalogMerge.Compose(CurrentReferenceCatalog.Entries));
                return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is JsonException
                ||ex is KeyNotFoundException||ex is FormatException||ex is OverflowException||ex is IOException)
            {
                LabLogException(ex);
                return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>
                {
                    ["part-library-evidence-unavailable.txt"]="Reference library inventory refused: "+ex.Message
                        +"\nNo manufacturer verification, replacement part or empty successful inventory is inferred. Current circuit/accepted-state evidence remains separate."
                });
            }
        }
        private void OnInspectPartLibraryEvidence(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            var text=new System.Text.StringBuilder();
            foreach(var entry in CurrentPartLibraryEvidence())
                if(entry.Key.EndsWith(".txt",StringComparison.Ordinal)) text.AppendLine(entry.Value);
            ShowBenchInspectionText("Library evidence · supported generic models versus exact-name CAD references",text.ToString());
        }
        private void OnPartNumberReferences(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            try
            {
                var browser=new PartNumberReferenceWindow(CurrentReferenceCatalog,AcceptReferenceCatalog) {Owner=this};
                browser.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                browser.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is JsonException
                ||ex is KeyNotFoundException||ex is FormatException||ex is OverflowException||ex is IOException)
            {
                LabLogException(ex);
                ShowBenchInspectionText("Part-number reference catalog unavailable",
                    "Reference catalog refused: "+ex.Message
                    +"\nNo generic part, guessed pin map, network download or simulation placement was substituted. Existing supported solver parts remain separate and unchanged.");
            }
        }
    }
}
