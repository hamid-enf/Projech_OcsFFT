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
        private IReadOnlyDictionary<string,string> CurrentPartLibraryEvidence()
        {
            try { return PartLibraryEvidenceInventory.Create(PartNumberCatalog.Default); }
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
                var browser=new PartNumberReferenceWindow(PartNumberCatalog.Default) {Owner=this};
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
