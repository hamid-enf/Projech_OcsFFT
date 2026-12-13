using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PartEvidenceDossierWindow : Window
    {
        private readonly PartNumberReference _part;
        private PartEvidenceDossier _dossier;
        private readonly ComboBox _documents=new ComboBox {MinWidth=240,DisplayMemberPath="Title",Margin=new Thickness(4)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _match=new Button {Content="Match local document bytes…",IsEnabled=false,Margin=new Thickness(4)};
        private readonly Button _save=new Button {Content="Export assertion report…",IsEnabled=false,Margin=new Thickness(4)};
        private string _receipt;
        public PartEvidenceDossierWindow(PartNumberReference part)
        {
            _part=part??throw new ArgumentNullException(nameof(part));
            Title="Conditioned source evidence · "+part.PartNumber+" · no model installation";
            Width=1040; Height=760; MinWidth=760; MinHeight=500;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var actions=new WrapPanel();
            var open=new Button {Content="Open conditioned evidence JSON…",Margin=new Thickness(4)};
            var compare=new Button {Content="Compare another dossier revision…",Margin=new Thickness(4)};
            var bundle=new Button {Content="Export evidence exchange ZIP…",Margin=new Thickness(4)};
            compare.Click+=(s,e)=>Compare();
            bundle.Click+=(s,e)=>Bundle();
            var query=new TextBox {Width=180,MaxLength=200,Margin=new Thickness(4),ToolTip="Search literal evidence quantity, units, conditions, citation or quotation"};
            var search=new Button {Content="Find evidence assertions",Margin=new Thickness(4)};
            search.Click+=(s,e)=>
            {
                if(_dossier==null) { _status.Text="Load an exact-identity evidence dossier first."; return; }
                var matches=_dossier.Search(query.Text);
                var text=new StringBuilder("LITERAL ASSERTION SEARCH — NOT VERIFIED DATA\n");
                text.AppendLine(_dossier.IdentityKey);
                foreach(var fact in matches)
                {
                    text.Append(fact.Id).Append(" · ").Append(fact.Domain).Append(" · ").Append(fact.Quantity).Append(" [").Append(fact.Unit).AppendLine("]");
                    text.Append("Conditions: ").AppendLine(fact.Conditions);
                    text.Append("Citation: ").Append(fact.Document.Id).Append(" / ").AppendLine(fact.Locator);
                    text.Append("Literal assertion: ").AppendLine(fact.Quotation);
                }
                var result=new Window {Owner=this,Title="Conditioned evidence search · "+matches.Count+" matches",Width=850,Height=600};
                result.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                result.Content=new TextBox {Text=text.ToString(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(12)};
                result.ShowDialog();
            };
            actions.Children.Add(query);
            actions.Children.Add(search);
            actions.Children.Add(compare);
            actions.Children.Add(bundle);
            actions.Children.Add(open); actions.Children.Add(_documents); actions.Children.Add(_match); actions.Children.Add(_save);
            root.Children.Add(actions);
            var warning=new TextBlock {Text="Exact identity: "+part.IdentityKey+". Supplied limits require explicit units, conditions, source quotation and page/table locator. A local digest match is NOT manufacturer authentication or verification of transcription. No values are applied to a circuit.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,8,4,8)};
            Grid.SetRow(warning,1); root.Children.Add(warning);
            Grid.SetRow(_report,2); root.Children.Add(_report);
            Grid.SetRow(_status,3); root.Children.Add(_status);
            Content=root;
            open.Click+=(s,e)=>Open();
            _match.Click+=(s,e)=>Match();
            _save.Click+=(s,e)=>Save();
            _documents.SelectionChanged+=(s,e)=>
            {
                _receipt=null;
                _status.Text="Document selection changed. Any prior byte-match receipt was cleared; no document is assumed to match.";
                Refresh();
            };
            _status.Text="No evidence loaded. This dialog is local and read-only with respect to the reference catalog, circuit, solver and application settings. Nothing is retained on close unless explicitly exported.";
        }
        private void Compare()
        {
            if(_dossier==null) { _status.Text="Load an exact-identity dossier A first."; return; }
            var dialog=new Microsoft.Win32.OpenFileDialog {Title="Compare supplied dossier B · no adoption",Filter="Evidence JSON (*.json)|*.json",Multiselect=false};
            if(dialog.ShowDialog(this)!=true) return;
            try
            {
                byte[] bytes=PartReferenceImportWindow.ReadBounded(dialog.FileName,PartEvidenceDossier.MaximumCharacters*4);
                var other=PartEvidenceDossier.Parse(new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff'));
                other.RequireIdentity(_part);
                var comparison=new PartDossierComparison(_dossier,other);
                var report=new Window {Owner=this,Title="Literal evidence revision difference · no approval",Width=960,Height=700};
                report.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                report.Content=new TextBox {Text=comparison.ToText(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(12)};
                report.ShowDialog();
                _status.Text="Comparison displayed only. Dossier A, source-byte receipt and reference catalog unchanged; dossier B was not adopted.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Revision comparison refused: "+ex.Message+". Existing dossier and byte receipt unchanged.";
            }
        }
        private void Bundle()
        {
            if(_dossier==null) { _status.Text="Load an exact-identity dossier before exporting."; return; }
            string temporary=null;
            try
            {
                var files=PartDossierExport.Create(_dossier,_part);
                var dialog=new Microsoft.Win32.SaveFileDialog {Title="Save unverified conditioned evidence exchange",Filter="Evidence ZIP (*.zip)|*.zip",DefaultExt=".zip",AddExtension=true,FileName="conditioned-part-evidence.zip"};
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".part-dossier-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                {
                    foreach(var file in files)
                    {
                        var entry=archive.CreateEntry(file.Key,CompressionLevel.Optimal);
                        using(var writer=new StreamWriter(entry.Open(),new UTF8Encoding(false))) writer.Write(file.Value);
                    }
                }
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                _status.Text="Explicit evidence ZIP saved. Original source documents and local byte-match receipt are not included; release boundaries remain false.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Evidence ZIP export refused: "+ex.Message;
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
        private void Clear()
        {
            _dossier=null;
            _receipt=null;
            _documents.ItemsSource=null;
            _match.IsEnabled=false;
            _save.IsEnabled=false;
            _report.Clear();
        }
        private void Open()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog
            {
                Title="Open owner-supplied conditioned evidence dossier",Filter="Evidence JSON (*.json)|*.json",Multiselect=false
            };
            if(dialog.ShowDialog(this)!=true) return;
            Clear();
            try
            {
                byte[] bytes=PartReferenceImportWindow.ReadBounded(dialog.FileName,PartEvidenceDossier.MaximumCharacters*4);
                string json=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff');
                var dossier=PartEvidenceDossier.Parse(json);
                dossier.RequireIdentity(_part);
                _dossier=dossier;
                _documents.ItemsSource=dossier.Documents;
                _documents.SelectedIndex=-1;
                _save.IsEnabled=true;
                _match.IsEnabled=true;
                Refresh();
                _status.Text="Loaded "+dossier.Facts.Count+" conditioned assertions for this exact identity. No local source bytes have been matched and no claim is verified. Select one document explicitly to compare its bytes.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                Clear();
                _status.Text="Dossier refused: "+ex.Message+". No old dossier is retained as if it belonged to this source.";
            }
        }
        private void Match()
        {
            if(_dossier==null) return;
            var document=_documents.SelectedItem as PartDossierDocument;
            if(document==null) { _status.Text="Select one explicit dossier document before matching local bytes."; return; }
            var dialog=new Microsoft.Win32.OpenFileDialog {Title="Select local source document · bytes only, no PDF execution",Filter="All local files (*.*)|*.*",Multiselect=false};
            if(dialog.ShowDialog(this)!=true) return;
            _receipt=null;
            Refresh();
            try
            {
                byte[] bytes=PartReferenceImportWindow.ReadBounded(dialog.FileName,32*1024*1024);
                _receipt=_dossier.MatchLocalDocument(document.Id,bytes);
                Refresh();
                _status.Text="Source byte identity matches. Authorship, extracted limits, conditions and manufacturer verification remain unverified. Receipt contains no local path or document body.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Document byte match refused: "+ex.Message+". No matching receipt retained.";
            }
        }
        private void Refresh()
        {
            if(_dossier==null) return;
            _report.Text=_dossier.ToText()+"\n"+(_receipt??"NO CURRENT LOCAL DOCUMENT BYTE-MATCH RECEIPT.\n");
        }
        private void Save()
        {
            if(_dossier==null) return;
            string text=_report.Text;
            var dialog=new Microsoft.Win32.SaveFileDialog
            {
                Title="Export unverified conditioned source assertions",Filter="Text report (*.txt)|*.txt",DefaultExt=".txt",AddExtension=true,
                FileName="conditioned-part-evidence.txt"
            };
            if(dialog.ShowDialog(this)!=true) return;
            string temporary=null;
            try
            {
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".part-evidence-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false))) writer.Write(text);
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                _status.Text="Assertion report exported explicitly. This report is not an installed library, circuit model, verified manufacturer record or complete source document archive.";
            }
            catch(Exception ex) when(PartReferenceImportWindow.IsImportError(ex))
            {
                _status.Text="Report export refused: "+ex.Message;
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
