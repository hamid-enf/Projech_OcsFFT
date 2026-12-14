using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class IntegratedCircuitLibraryWindow : Window
    {
        private IcLibrary _library;
        private readonly IcLibraryEditSession _session;
        private readonly TextBox _query=new TextBox {Margin=new Thickness(4)};
        private readonly ComboBox _category=new ComboBox {Margin=new Thickness(4)};
        private readonly DataGrid _parts=new DataGrid {IsReadOnly=true,AutoGenerateColumns=false,SelectionMode=DataGridSelectionMode.Single,SelectionUnit=DataGridSelectionUnit.FullRow,CanUserAddRows=false};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _record=new TextBox {AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private readonly TextBox _pinout=new TextBox {Margin=new Thickness(4)};
        private readonly TextBox _model=new TextBox {Margin=new Thickness(4)};
        public IntegratedCircuitLibraryWindow()
        {
            _library=IcCandidateCatalog.LoadEmbedded();
            _session=new IcLibraryEditSession(_library);
            Title="Power management / general ICs — evidence, not inferred qualification";
            Width=1350;
            Height=850;
            MinWidth=960;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var controls=new StackPanel {Width=300,Margin=new Thickness(5)};
            var scroll=new ScrollViewer {Content=controls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            var main=new Grid();
            main.RowDefinitions.Add(new RowDefinition {Height=new GridLength(2,GridUnitType.Star)});
            main.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            main.RowDefinitions.Add(new RowDefinition {Height=new GridLength(3,GridUnitType.Star)});
            root.Children.Add(main);
            main.Children.Add(_parts);
            var splitter=new GridSplitter {Height=6,HorizontalAlignment=HorizontalAlignment.Stretch};
            Grid.SetRow(splitter,1);
            main.Children.Add(splitter);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Original evidence / missing fields",Content=_report});
            tabs.Items.Add(new TabItem {Header="Complete strict editable library record",Content=_record});
            Grid.SetRow(tabs,2);
            main.Children.Add(tabs);
            Column("Part number","PartNumber",150);
            Column("Manufacturer","Manufacturer",170);
            Column("Category","Category",130);
            Column("Independent family","Family",160);
            Column("Lifecycle","Lifecycle",85);
            Heading(controls,"Search proposed identities / exact stable IDs");
            controls.Children.Add(_query);
            controls.Children.Add(_category);
            Add(controls,"Review whole library evidence status",()=>_report.Text=IcLibraryReport.Summary(_library));
            Add(controls,"Review selected part / missing evidence",Selected);
            Add(controls,"Inspect actual numbered package / pin functions…",()=>new IcPackageGeometryWindow(_library,RequirePart().Id) {Owner=this}.ShowDialog());
            Add(controls,"Review selected readiness gates",()=>_report.Text=IcReadinessReview.Describe(_library,RequirePart().Id));
            Add(controls,"Load complete library record…",Load);
            Add(controls,"Undo local evidence snapshot",()=>Restore(_session.Undo()));
            Add(controls,"Redo local evidence snapshot",()=>Restore(_session.Redo()));
            Add(controls,"Add editor library without replacing identities",()=> {
                var merge=_session.Add(IcLibraryJson.Read(_record.Text));
                Restore(merge.Result);
                _report.Text=merge.Describe();
            });
            Add(controls,"Adopt editor record atomically",()=>Adopt(IcLibraryJson.Read(_record.Text)));
            Add(controls,"Discard record text / reload retained library",()=>_record.Text=IcLibraryJson.Write(_library));
            Add(controls,"Save complete library record…",()=>Save("Power_Management_General_IC_Library.json",IcLibraryJson.Write(_library)));
            Add(controls,"Export requested nine evidence tables…",ExportTables);
            Heading(controls,"Inspect explicit package/model binding only");
            controls.Children.Add(new TextBlock {Text="Existing package-specific pinout ID",Margin=new Thickness(4)});
            controls.Children.Add(_pinout);
            controls.Children.Add(new TextBlock {Text="Existing simulation model ID",Margin=new Thickness(4)});
            controls.Children.Add(_model);
            Add(controls,"Check placement prerequisites (does not place)",()=> {
                _library.RequirePlacement(RequirePart().Id,_pinout.Text.Trim(),_model.Text.Trim());
                _status.Text="Evidence/pin mapping prerequisites present. This is NOT adapter execution, schematic placement, numerical validation or a safety certificate.";
            });
            Add(controls,"Reload embedded candidate inventory",()=>Adopt(IcCandidateCatalog.LoadEmbedded()));
            controls.Children.Add(new TextBlock {
                Text="Candidate records are intentionally searchable but not automatically placeable. Unknown specifications/lifecycle/pinouts remain Unknown. Product-family links are research targets until exact original datasheet revision, pages, conditions and retrieval date are retained. Popular or legacy does not mean active or recommended for new designs.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            controls.Children.Add(new TextBlock {
                Text="Commercial catalog identities are independent from the educational signed linear-pass macro available in the physical network workbench. No LM317/7805/LDO part number silently uses an assumed macro or an extra package pin. Likewise a referenced SPICE/PSpice/IBIS file is not executable until an actual compatible engine adapter exists.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            controls.Children.Add(new TextBlock {
                Text="Complete imports replace this inspector's retained snapshot only. They do not overwrite existing validated components, alter MAIN wiring, fetch network data, execute a manufacturer model or run tests. No build/test/CI is started by any action here.",
                Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap
            });
            _category.Items.Add("All categories");
            foreach(var category in Enum.GetValues<IcCategory>()) _category.Items.Add(category.ToString());
            _category.SelectedIndex=0;
            _category.SelectionChanged+=(s,e)=>Guard(Filter);
            _query.TextChanged+=(s,e)=>Guard(Filter);
            _parts.SelectionChanged+=(s,e)=>Guard(Selected);
            Filter();
            _report.Text=IcLibraryReport.Summary(_library);
        }
        private IcCatalogEntry RequirePart() => _parts.SelectedItem as IcCatalogEntry??throw new ArgumentException("Select an actual retained candidate/library identity first.");
        private void Filter()
        {
            IcCategory? category=_category.SelectedIndex<=0?null:Enum.Parse<IcCategory>((string)_category.SelectedItem);
            var rows=_library.Search(_query.Text,category);
            _parts.ItemsSource=rows;
            _report.Clear();
            if(rows.Count>0) _parts.SelectedIndex=0;
            _status.Text=rows.Count.ToString(CultureInfo.InvariantCulture)+" visible identities. Searchability is not operating/placement support. Lifecycle and unverified source dates are not fabricated.";
        }
        private void Selected()
        {
            if(_parts.SelectedItem is IcCatalogEntry part) _report.Text=IcLibraryReport.Describe(_library,part);
        }
        private void Adopt(IcLibrary library)
        {
            _session.AdoptSnapshot(library);
            Restore(library);
        }
        private void Restore(IcLibrary library)
        {
            _library=library??throw new ArgumentNullException(nameof(library));
            _pinout.Clear();
            _model.Clear();
            _record.Clear();
            Filter();
            _report.Text=IcLibraryReport.Summary(_library);
        }
        private void Load()
        {
            var dialog=new Microsoft.Win32.OpenFileDialog {Filter="Strict IC library (*.json)|*.json|All files (*.*)|*.*"};
            if(dialog.ShowDialog(this)!=true) return;
            var info=new FileInfo(dialog.FileName);
            if(info.Length>33554432) throw new ArgumentException("Bounded UTF-8 IC library input required before reading it into memory.");
            var candidate=IcLibraryJson.Read(File.ReadAllText(dialog.FileName));
            Adopt(candidate);
        }
        private void ExportTables()
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName="OcsFFT_IC_Evidence_Bundle.txt",Filter="Bundle destination marker (*.txt)|*.txt"};
            if(dialog.ShowDialog(this)!=true) return;
            string folder=Path.Combine(Path.GetDirectoryName(dialog.FileName),Path.GetFileNameWithoutExtension(dialog.FileName));
            if(Directory.Exists(folder)) throw new ArgumentException("Choose a new bundle folder name; existing user reports are not overwritten by a partial export.");
            var files=IcLibraryReport.Deliverables(_library);
            Directory.CreateDirectory(folder);
            foreach(var file in files) File.WriteAllText(Path.Combine(folder,file.Key),file.Value);
            _status.Text="Wrote evidence bundle to "+folder+". Empty inventories/Unknown values mean absent evidence, not verified support.";
        }
        private void Save(string name,string text)
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {FileName=name,Filter="Data file|*.*"};
            if(dialog.ShowDialog(this)==true) File.WriteAllText(dialog.FileName,text);
        }
        private void Column(string title,string path,double width) => _parts.Columns.Add(new DataGridTextColumn {Header=title,Binding=new System.Windows.Data.Binding(path),Width=width});
        private static void Heading(Panel panel,string title) => panel.Children.Add(new TextBlock {Text=title,Margin=new Thickness(4,12,4,4),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        private void Add(Panel panel,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(5)};
            button.Click+=(s,e)=>Guard(action);
            panel.Children.Add(button);
        }
        private void Guard(Action action)
        {
            try {action();}
            catch(Exception ex) {_status.Text="Refused: "+ex.Message;}
        }
    }
}
