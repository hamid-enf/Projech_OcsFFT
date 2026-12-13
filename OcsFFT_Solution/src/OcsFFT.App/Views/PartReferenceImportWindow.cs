using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PartReferenceImportWindow : Window
    {
        private readonly PartNumberCatalog _existing;
        private EagleReferenceDocument _native;
        private PartNumberCatalog _manifest;
        private PartCatalogMerge _proposal;
        private readonly Button _preview=new Button {Content="Preview staged source graphics…",IsEnabled=false,Margin=new Thickness(4)};
        private readonly ComboBox _choice=new ComboBox {Margin=new Thickness(0,4,0,8)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DarkOrange,Margin=new Thickness(0,6,0,6)};
        private readonly TextBox _review=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly Button _adopt=new Button {Content="Adopt reviewed reference entries into this session",IsEnabled=false,Margin=new Thickness(4)};
        public PartNumberCatalog AdoptedCatalog { get; private set; }
        public string AdoptionReceipt { get; private set; }
        public PartReferenceImportWindow(PartNumberCatalog existing)
        {
            _existing=existing??throw new ArgumentNullException(nameof(existing));
            Title="Stage local reference CAD · explicit identity / no simulation installation";
            Width=1200; Height=850; MinWidth=950; MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var openNative=new Button {Content="Open local EAGLE XML .lbr…",Margin=new Thickness(0,0,8,0)};
            var openManifest=new Button {Content="Open strict reference manifest .json…"};
            var toolbar=new WrapPanel(); toolbar.Children.Add(openNative); toolbar.Children.Add(openManifest); root.Children.Add(toolbar);
            Grid.SetRow(_status,1); root.Children.Add(_status);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(410)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            form.Children.Add(new TextBlock {Text="Choose the exact native deviceset / device / package. No manufacturer/order code is inferred from this selection.",TextWrapping=TextWrapping.Wrap});
            form.Children.Add(_choice);
            AddField(form,"manufacturer","Claimed manufacturer",160);
            AddField(form,"partNumber","Complete ordering code (including suffix)",120);
            AddField(form,"publisher","Source publisher / owner declaration",160);
            AddField(form,"url","Source HTTPS URL (metadata only)",1000);
            AddField(form,"revision","Explicit source revision",100);
            AddField(form,"license","License / permission basis",120);
            AddField(form,"licenseUrl","License HTTPS URL",1000);
            AddField(form,"date","Source retrieval date UTC · yyyy-MM-dd",10);
            _fields["date"].Text=DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            AddField(form,"identity","Identity evidence / source locator quotation",350);
            form.Children.Add(new TextBlock {Text="All identity/source assertions remain unverified. Unsupported native geometry is refused or explicitly listed as omitted artwork. No physical body height, electrical ratings or manufacturer approval are inferred.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)});
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Grid.SetColumn(_review,1); body.Children.Add(_review);
            Grid.SetRow(body,2); root.Children.Add(body);
            var stage=new Button {Content="Extract / validate and review adoption plan",Margin=new Thickness(4)};
            var cancel=new Button {Content="Cancel · keep current library",Margin=new Thickness(4),IsCancel=true};
            var actions=new WrapPanel(); actions.Children.Add(stage); actions.Children.Add(_preview); actions.Children.Add(_adopt); actions.Children.Add(cancel);
            Grid.SetRow(actions,3); root.Children.Add(actions); Content=root;
            openNative.Click+=(s,e)=>Open(true);
            openManifest.Click+=(s,e)=>Open(false);
            stage.Click+=(s,e)=>Stage();
            _adopt.Click+=(s,e)=>Adopt();
            _preview.Click+=(s,e)=>
            {
                if(_proposal==null) return;
                var preview=new PartNumberReferenceWindow(_proposal.Incoming,null,false) {Owner=this,Title="STAGED reference graphics · review only, not adopted"};
                preview.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                preview.ShowDialog();
            };
            _choice.SelectionChanged+=(s,e)=>InvalidateProposal("Native selection changed; extract/review again before adoption.");
            foreach(var field in _fields.Values) field.TextChanged+=(s,e)=>InvalidateProposal("Metadata changed; previous staged plan invalidated. Extract/review again.");
            _status.Text="Nothing loaded. Opening a local file is read-only; embedded references and the circuit remain unchanged. No source URL or external DTD is fetched.";
        }
        private void AddField(StackPanel form,string key,string caption,int maximum)
        {
            form.Children.Add(new TextBlock {Text=caption,Margin=new Thickness(0,4,0,0)});
            var box=new TextBox {MaxLength=maximum,Margin=new Thickness(0,1,0,2)};
            _fields.Add(key,box); form.Children.Add(box);
        }
        private void InvalidateProposal(string reason)
        {
            _proposal=null;
            _adopt.IsEnabled=false;
            _preview.IsEnabled=false;
            _status.Text=reason;
        }
        private void Open(bool native)
        {
            InvalidateProposal("Loading local source; no adoption performed.");
            try
            {
                var dialog=new Microsoft.Win32.OpenFileDialog {Title=native?"Open local native EAGLE XML library":"Open strict source-reference catalog",
                    Filter=native?"Native EAGLE library (*.lbr)|*.lbr":"Reference catalog (*.json)|*.json",Multiselect=false};
                if(dialog.ShowDialog(this)!=true) { _status.Text="File selection cancelled; no adoption performed."; return; }
                byte[] bytes=ReadBounded(dialog.FileName,EagleReferenceDocument.MaximumBytes);
                _native=null; _manifest=null; _choice.ItemsSource=null;
                if(native)
                {
                    _native=EagleReferenceDocument.Parse(bytes);
                    _choice.ItemsSource=_native.Choices;
                    // No automatic first device selection: the owner must
                    // deliberately identify the package variant being imported.
                    _choice.SelectedIndex=-1;
                    _review.Text="Native source bytes SHA-256: "+_native.SourceSha256+"\nPackaged device candidates: "+_native.Choices.Count
                        +"\nChoose one exact device, enter explicit ordering/source evidence, then extract. Unrelated devices and the local path will not be copied into the reference record.";
                }
                else
                {
                    _manifest=PartNumberCatalog.Parse(new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff'));
                    _review.Text="Strict manifest loaded: "+_manifest.Entries.Count+" reference entries. No model installation or metadata upgrade.\nManifest SHA-256: "+_manifest.ManifestSha256;
                }
                foreach(var field in _fields.Values) field.IsEnabled=native;
                _choice.IsEnabled=native;
                _status.Text="Local source loaded read-only. Review/validation and explicit adoption are still required.";
            }
            catch(Exception ex) when(IsImportError(ex))
            {
                _native=null; _manifest=null; _choice.ItemsSource=null;
                _review.Text="SOURCE REFUSED: "+ex.Message;
                _status.Text="No source accepted, no fallback part or network download. Current catalog unchanged.";
            }
        }
        internal static byte[] ReadBounded(string path,int maximum)
        {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length<=0||stream.Length>maximum) throw new ArgumentException("Local source must be nonempty and within its explicit byte budget: "+maximum+" bytes.");
                var bytes=new byte[(int)stream.Length];
                stream.ReadExactly(bytes);
                if(stream.ReadByte()!=-1) throw new IOException("Source changed size during reading; no partial reference source is accepted.");
                return bytes;
            }
        }
        private void Stage()
        {
            InvalidateProposal("Validating source extraction and exact-identity merge; nothing adopted.");
            try
            {
                PartNumberCatalog incoming=_manifest;
                string evidence="";
                if(_native!=null)
                {
                    var choice=_choice.SelectedItem as EagleReferenceChoice;
                    if(choice==null) throw new ArgumentException("Explicitly choose a native deviceset/device/package first.");
                    var request=new EagleReferenceImportRequest(choice.DeviceSet,choice.Device,_fields["manufacturer"].Text,_fields["partNumber"].Text,
                        _fields["publisher"].Text,_fields["url"].Text,_fields["revision"].Text,_fields["license"].Text,
                        _fields["licenseUrl"].Text,_fields["date"].Text,_fields["identity"].Text);
                    var extraction=_native.Extract(request);
                    incoming=extraction.Catalog;
                    evidence=extraction.ToText();
                }
                if(incoming==null) throw new ArgumentException("Open an explicit native library or strict reference manifest first.");
                var proposal=new PartCatalogMerge(_existing,incoming);
                _review.Text=proposal.ToText()+"\n\n"+evidence;
                if(_native==null)
                    foreach(var part in incoming.Entries) _review.AppendText("\n\n"+new PartReferenceInspection(part).ToText());
                _proposal=proposal;
                _preview.IsEnabled=true;
                _adopt.IsEnabled=proposal.CanAdopt;
                _status.Text=proposal.CanAdopt?"Plan staged. Read source limitations; adoption is reference-only and session-local, never simulation placement.":"Adoption blocked. Review conflicts; nothing changed.";
            }
            catch(Exception ex) when(IsImportError(ex))
            {
                _review.Text="EXTRACTION/ADOPTION PLAN REFUSED: "+ex.Message;
                _status.Text="Current catalog unchanged; no guessed pins, geometry or metadata substituted.";
            }
        }
        private void Adopt()
        {
            if(_proposal==null||!_proposal.CanAdopt) { _status.Text="No valid current reviewed plan. Stage again."; return; }
            if(MessageBox.Show(this,"Adopt "+_proposal.AddedEntries+" new reference identities into this session?\nThis does NOT install electrical models, modify a circuit, verify manufacturer claims or save automatically to disk.",
                "Explicit reference-only adoption",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes) return;
            AdoptedCatalog=_proposal.Merged;
            AdoptionReceipt=_proposal.ToText();
            DialogResult=true;
        }
        internal static bool IsImportError(Exception ex)
        {
            return ex is ArgumentException||ex is InvalidOperationException||ex is JsonException||ex is XmlException
                ||ex is KeyNotFoundException||ex is FormatException||ex is OverflowException||ex is IOException||ex is UnauthorizedAccessException;
        }
    }
}
