using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Read-only reference browser. It deliberately has no circuit
    /// editor/session reference and cannot place or start a simulation.</summary>
    internal sealed partial class PartNumberReferenceWindow : Window
    {
        private PartNumberCatalog _catalog;
        private readonly Action<PartNumberCatalog,string> _onCatalogAdopted;
        private readonly ListBox _parts=new ListBox();
        private readonly ListBox _pads=new ListBox();
        private readonly TextBox _query=new TextBox {Margin=new Thickness(0,4,0,8),MaxLength=200};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)};
        private readonly Canvas _package=new Canvas {Width=900,Height=350,Background=new SolidColorBrush(Color.FromRgb(16,28,40))};
        private readonly Canvas _schematic=new Canvas {Width=900,Height=350,Background=new SolidColorBrush(Color.FromRgb(16,28,40))};
        private readonly Button _export=new Button {Content="Export exact reference / source receipts (.zip)",Margin=new Thickness(0,4,8,4)};
        private PartNumberReference _comparisonFirst;
        private PartReferenceComparison _referenceComparison;
        private readonly Button _pinReference=new Button {Content="Pin this exact reference as comparison A",Margin=new Thickness(0,2,8,4)};
        private readonly Button _compareReference=new Button {Content="Compare current reference with A · no substitution",Margin=new Thickness(0,2,8,4)};
        private string _measurementFirstPad;
        private PartPadMeasurement _measurement;
        private readonly Button _pinPad=new Button {Content="Use selected source pad as measurement A",Margin=new Thickness(0,2,8,4)};
        private readonly Button _clearMeasurement=new Button {Content="Clear CAD measurement",Margin=new Thickness(0,2,8,4)};
        private PartNumberReference Selected { get { return _parts.SelectedItem as PartNumberReference; } }
        public PartNumberReferenceWindow(PartNumberCatalog catalog,Action<PartNumberCatalog,string> onCatalogAdopted=null,bool allowReferenceEdits=true)
        {
            _catalog=catalog??throw new ArgumentNullException(nameof(catalog));
            _onCatalogAdopted=onCatalogAdopted;
            Title="Exact part-number references · CAD evidence, not supported solver models";
            Width=1280; Height=900; MinWidth=980; MinHeight=680;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var layout=new Grid {Margin=new Thickness(12)};
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(290)});
            layout.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            layout.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            layout.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            var warning=new TextBlock
            {
                Text="REFERENCE ONLY: full ordering code + source pin map and CAD geometry. Primary manufacturer electrical/mechanical verification and model implementation are still missing. No generic model is renamed to a real part number; no placement, solver action or automatic network fetch occurs here.",
                TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DarkOrange,Margin=new Thickness(0,0,0,10)
            };
            Grid.SetColumnSpan(warning,2); layout.Children.Add(warning);
            var left=new Grid {Margin=new Thickness(0,0,12,0)};
            left.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            left.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            left.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            left.RowDefinitions.Add(new RowDefinition {Height=new GridLength(200)});
            var searchLabel=new TextBlock {Text="Search exact order code / manufacturer / package",TextWrapping=TextWrapping.Wrap};
            left.Children.Add(searchLabel);
            Grid.SetRow(_query,1); left.Children.Add(_query);
            Grid.SetRow(_parts,2); left.Children.Add(_parts);
            Grid.SetRow(_pads,3); _pads.Margin=new Thickness(0,8,0,0); left.Children.Add(_pads);
            Grid.SetRow(left,1); layout.Children.Add(left);
            var right=new Grid();
            right.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            right.RowDefinitions.Add(new RowDefinition {Height=new GridLength(390)});
            right.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            var actions=new StackPanel();
            var toolbar=new WrapPanel();
            toolbar.Children.Add(_export); toolbar.Children.Add(_pinPad); toolbar.Children.Add(_clearMeasurement);
            toolbar.Children.Add(_pinReference); toolbar.Children.Add(_compareReference);
            var importReference=new Button {Content="Stage local native CAD / reference manifest…",Margin=new Thickness(0,2,8,4)};
            var saveCatalog=new Button {Content="Save this session's reference catalog…",Margin=new Thickness(0,2,8,4)};
            importReference.Click+=OnImportReference;
            saveCatalog.Click+=OnSaveReferenceCatalog;
            if(allowReferenceEdits) toolbar.Children.Add(importReference);
            toolbar.Children.Add(saveCatalog);
            var evidence=new Button {Content="Inspect conditioned electrical / mechanical evidence…",Margin=new Thickness(0,2,8,4)};
            evidence.Click+=(s,e)=>
            {
                if(Selected==null) { _status.Text="Choose an exact reference identity first."; return; }
                var dossier=new PartEvidenceDossierWindow(Selected) {Owner=this};
                dossier.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                dossier.ShowDialog();
            };
            toolbar.Children.Add(evidence);
            actions.Children.Add(toolbar); actions.Children.Add(_status); right.Children.Add(actions);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Top-view source PCB lands · not 3D body",Content=Scroll(_package)});
            tabs.Items.Add(new TabItem {Header="Source schematic symbol / pad map",Content=Scroll(_schematic)});
            Grid.SetRow(tabs,1); right.Children.Add(tabs);
            Grid.SetRow(_report,2); right.Children.Add(_report);
            Grid.SetColumn(right,1); Grid.SetRow(right,1); layout.Children.Add(right);
            Content=layout;
            _parts.SelectionChanged+=(s,e)=>ShowSelected();
            _pads.SelectionChanged+=(s,e)=>DrawSelected();
            _query.TextChanged+=(s,e)=>Filter();
            _export.Click+=OnExport;
            _pinReference.Click+=(s,e)=>
            {
                _comparisonFirst=Selected;
                _referenceComparison=null;
                _status.Text=Selected==null?"No reference to pin.":"Comparison A pinned: "+Selected+". Choose another exact reference and compare; this never installs a replacement component.";
            };
            _compareReference.Click+=(s,e)=>CompareReferences();
            _pinPad.Click+=(s,e)=>PinMeasurementPad();
            _clearMeasurement.Click+=(s,e)=> { _measurementFirstPad=null; _measurement=null; DrawSelected(); };
            Filter();
        }
        private static ScrollViewer Scroll(Canvas canvas)
        {
            return new ScrollViewer {Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        private void Filter()
        {
            string keep=Selected?.IdentityKey;
            _parts.ItemsSource=_catalog.Search(_query.Text);
            foreach(var item in _parts.Items)
                if(((PartNumberReference)item).IdentityKey==keep) { _parts.SelectedItem=item; return; }
            if(_parts.Items.Count>0) _parts.SelectedIndex=0;
            else ShowSelected();
        }
        private void ShowSelected()
        {
            var part=Selected;
            _measurementFirstPad=null;
            _measurement=null;
            _pads.Items.Clear();
            _export.IsEnabled=part!=null;
            _package.Children.Clear(); _schematic.Children.Clear();
            if(part==null)
            {
                _report.Text="No exact catalog match. Family/package variants and generic solver templates are not substituted.";
                _status.Text="No selected reference.";
                return;
            }
            _report.Text=new PartReferenceInspection(part).ToText();
            foreach(var pad in part.Pads)
            {
                var c=part.ConnectionAt(pad.Number);
                _pads.Items.Add(new ListBoxItem {Content="Pad "+pad.Number+" → "+c.Gate+"."+c.Signal,Tag=pad.Number});
            }
            if(_pads.Items.Count>0) _pads.SelectedIndex=0;
            else DrawSelected();
        }
        private void SelectPad(string number)
        {
            foreach(ListBoxItem item in _pads.Items)
                if((string)item.Tag==number) { _pads.SelectedItem=item; return; }
        }
        private void DrawSelected()
        {
            var part=Selected;
            if(part==null) return;
            string number=(_pads.SelectedItem as ListBoxItem)?.Tag as string;
            PartReferenceCanvas.Draw(_package,new PartReferenceGraphic(part,false),number,SelectPad,_measurementFirstPad);
            PartReferenceCanvas.Draw(_schematic,new PartReferenceGraphic(part,true),number,SelectPad,_measurementFirstPad);
            var pad=number==null?null:part.Pad(number);
            _status.Text=pad==null?"Choose a source pad for linked package/schematic identification."
                :"Selected source pad "+number+" · "+part.ConnectionAt(number).Gate+"."+part.ConnectionAt(number).Signal
                    +". Highlight links CAD identities only; no electrical connectivity/current or placement is created.";
            if(_measurementFirstPad!=null&&number!=null)
            {
                _measurement=new PartPadMeasurement(part,_measurementFirstPad,number);
                _status.Text=_measurement.Summary;
                _report.Text=new PartReferenceInspection(part).ToText()+"\n\n"+_measurement.ToText();
            }
            else _report.Text=new PartReferenceInspection(part).ToText();
        }
        private void CompareReferences()
        {
            if(_comparisonFirst==null||Selected==null)
            {
                _status.Text="Pin an exact reference A and select reference B first. Similar family/package names do not supply a comparison.";
                return;
            }
            _referenceComparison=new PartReferenceComparison(_comparisonFirst,Selected);
            _report.Text=_referenceComparison.ToText();
            _status.Text=_referenceComparison.Summary;
        }
        private void PinMeasurementPad()
        {
            var part=Selected;
            string pad=(_pads.SelectedItem as ListBoxItem)?.Tag as string;
            if(part==null||pad==null)
            {
                _status.Text="Choose an explicit source pad first. No coordinate or nearest-pad guess is used.";
                return;
            }
            _measurementFirstPad=pad;
            DrawSelected();
            _status.Text="Measurement A is source pad "+pad+". Select another numbered land or symbol endpoint for B; this is CAD distance, not physical pitch or a circuit connection.";
        }
        private void OnExport(object sender,RoutedEventArgs e)
        {
            string temporary=null;
            try
            {
                var part=Selected;
                if(part==null) throw new ArgumentException("Choose an exact reference first.");
                var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
                foreach(var file in PartReferenceExport.Create(part,(_pads.SelectedItem as ListBoxItem)?.Tag as string,_measurementFirstPad)) files.Add(file.Key,file.Value);
                if(_measurement!=null)
                {
                    files.Add("explicit-source-pad-measurement.txt",_measurement.ToText());
                    files.Add("explicit-source-pad-measurement.json",_measurement.Json());
                }
                if(_referenceComparison!=null&&ReferenceEquals(_referenceComparison.After,part))
                {
                    files.Add("explicit-reference-comparison.txt",_referenceComparison.ToText());
                    files.Add("explicit-reference-comparison.json",_referenceComparison.Json());
                    files.Add("comparison-A/reference-manifest.json",PartReferenceExport.Manifest(_referenceComparison.Before));
                }
                var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export source-qualified part reference · not a simulation model",
                    Filter="Part-number reference (*.zip)|*.zip",DefaultExt=".zip",AddExtension=true,FileName="part-number-reference.zip"};
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".part-reference-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                    foreach(var file in files)
                        using(var writer=new StreamWriter(archive.CreateEntry(file.Key).Open(),new UTF8Encoding(false))) writer.Write(file.Value);
                File.Move(temporary,dialog.FileName,true); temporary=null;
                _status.Text="Exported pinned "+part.PartNumber+" CAD references, pad map, evidence and explicit missing release requirements. No solver model installed.";
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException)
            {
                _status.Text="Reference export refused: "+ex.Message;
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
