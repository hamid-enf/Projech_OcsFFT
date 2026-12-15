using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class DiscreteSourceShelfWindow : Window
    {
        private readonly DiscreteSourceShelf _shelf;
        private readonly ComboBox _family=new ComboBox {Margin=new Thickness(4)};
        private readonly TextBox _query=new TextBox {Margin=new Thickness(4),MaxLength=200};
        private readonly ListBox _entries=new ListBox {Margin=new Thickness(4),DisplayMemberPath="DisplayName"};
        private readonly TextBox _receipt=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(8)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _place=new Button {Content="Use exact identity and declared geometry",Margin=new Thickness(4),IsEnabled=false};
        private readonly CheckBox _acknowledge=new CheckBox {Content="I reviewed supported physics, units, geometry, document locators and permission. This is my assertion, not manufacturer authentication.",Margin=new Thickness(4)};
        public DiscreteSourceDefinition SelectedDefinition { get; private set; }
        private DiscreteShelfEntry Current { get { return _entries.SelectedItem as DiscreteShelfEntry; } }

        public DiscreteSourceShelfWindow(DiscreteSourceShelf shelf,DiscreteFamily family)
        {
            _shelf=shelf??throw new ArgumentNullException(nameof(shelf));
            Title="Exact-number source shelf · owner assertions, not a qualified manufacturer catalog";
            Width=1160;
            Height=820;
            MinWidth=850;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(12)};
            var top=new StackPanel();
            top.Children.Add(new TextBlock
            {
                Text="Import explicit per-number R/C/L/diode definitions. Identity, source receipts, coefficients and dimensions travel together into placement and project save. No document is fetched, no manufacturer model is inferred, and no current/voltage animation is driven from this preview.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,10)
            });
            var actions=new WrapPanel();
            AddAction(actions,"Import definition / shelf JSON",Import);
            AddAction(actions,"Export session shelf",Export);
            AddAction(actions,"Export selected definition",ExportSelected);
            AddAction(actions,"Inspect electrical document bytes",()=>Inspect(true));
            AddAction(actions,"Inspect mechanical document bytes",()=>Inspect(false));
            AddAction(actions,"Remove selected session identity",Remove);
            AddAction(actions,"Attach literal native R/C/L topology",AttachNativeTopology);
            AddAction(actions,"Native branch power / storage",PreviewNativeBranches);
            AddAction(actions,"View native topology",ViewNativeTopology);
            AddAction(actions,"Nominal impedance table (explicit interval)",PreviewImpedance);
            top.Children.Add(actions);
            DockPanel.SetDock(top,Dock.Top);
            root.Children.Add(top);
            var bottom=new StackPanel();
            bottom.Children.Add(_acknowledge);
            var buttons=new WrapPanel();
            buttons.Children.Add(_place);
            buttons.Children.Add(new Button {Content="Cancel · leave circuit unchanged",IsCancel=true,Margin=new Thickness(4)});
            bottom.Children.Add(buttons);
            bottom.Children.Add(_status);
            DockPanel.SetDock(bottom,Dock.Bottom);
            root.Children.Add(bottom);
            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(370)});
            grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var left=new DockPanel();
            foreach(DiscreteFamily option in Enum.GetValues(typeof(DiscreteFamily))) _family.Items.Add(option);
            _family.SelectedItem=family;
            DockPanel.SetDock(_family,Dock.Top);
            left.Children.Add(_family);
            _query.ToolTip="Filter exact manufacturer, ordering number, technology or package within the chosen family";
            DockPanel.SetDock(_query,Dock.Top);
            left.Children.Add(_query);
            left.Children.Add(_entries);
            grid.Children.Add(left);
            Grid.SetColumn(_receipt,1);
            grid.Children.Add(_receipt);
            root.Children.Add(grid);
            Content=root;
            _family.SelectionChanged+=(s,e)=>Refresh(null);
            _query.TextChanged+=(s,e)=>Refresh(null);
            _entries.SelectionChanged+=(s,e)=>ShowEntry();
            _acknowledge.Checked+=(s,e)=>UpdatePlace();
            _acknowledge.Unchecked+=(s,e)=>UpdatePlace();
            _place.Click+=(s,e)=>
            {
                var selected=Current;
                if(selected==null||_acknowledge.IsChecked!=true) return;
                SelectedDefinition=selected.Definition;
                DialogResult=true;
            };
            Refresh(null);
        }
        internal void SelectIdentity(string identity)
        {
            var entry=_shelf.Find(identity);
            if(entry==null) return;
            _query.Text="";
            _family.SelectedItem=entry.Definition.Family;
            Refresh(identity);
        }

        private static void AddAction(Panel panel,string label,Action action)
        {
            var button=new Button {Content=label,Margin=new Thickness(4)};
            button.Click+=(s,e)=>action();
            panel.Children.Add(button);
        }
        private void Refresh(string keep)
        {
            _entries.ItemsSource=null;
            var family=_family.SelectedItem is DiscreteFamily selected?selected:DiscreteFamily.Resistor;
            var entries=_shelf.Search(family,_query.Text);
            _entries.ItemsSource=entries;
            foreach(var entry in entries)
                if(entry.Identity==keep) { _entries.SelectedItem=entry; break; }
            _status.Text=entries.Count.ToString(CultureInfo.InvariantCulture)+" matching identities / "+_shelf.Count+" in session. Removing a session entry never edits placed project instances.";
            ShowEntry();
        }
        private void ShowEntry()
        {
            _acknowledge.IsChecked=false;
            _receipt.Text=Current==null?"No exact-number definition selected. Import local source JSON; generic technologies remain available in the normal picker.":Current.Describe();
            UpdatePlace();
        }
        private void UpdatePlace()
        {
            _place.IsEnabled=Current!=null&&_acknowledge.IsChecked==true;
        }
        private void Import()
        {
            var dialog=new OpenFileDialog {Title="Import owner-reviewed discrete source JSON",Filter="JSON definitions (*.json)|*.json|All files (*.*)|*.*",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true) return;
            Guard(()=>
            {
                var info=new FileInfo(dialog.FileName);
                if(info.Length>DiscreteSourceShelf.MaximumShelfCharacters*4L)
                    throw new ArgumentException("JSON byte size exceeds bounded import budget.");
                string text=File.ReadAllText(dialog.FileName,Encoding.UTF8);
                int count=_shelf.Import(text);
                Refresh(null);
                _status.Text="Imported "+count+" new identities atomically. Select a family and exact ordering number; source documents remain unchecked until inspected.";
            });
        }
        private void Export()
        {
            var dialog=new SaveFileDialog {Title="Export session source assertions",Filter="JSON shelf (*.json)|*.json",FileName="discrete-source-shelf.json"};
            if(dialog.ShowDialog(this)!=true) return;
            Guard(()=>
            {
                File.WriteAllText(dialog.FileName,_shelf.Export(),new UTF8Encoding(false));
                _status.Text="Source shelf exported. Local byte-check results and private file paths are intentionally not persisted.";
            });
        }
        private void ExportSelected()
        {
            var selected=Current;
            if(selected==null) { _status.Text="Select an exact identity first."; return; }
            var dialog=new SaveFileDialog {Title="Export selected source assertion",Filter="JSON definition (*.json)|*.json",FileName="discrete-source-definition.json"};
            if(dialog.ShowDialog(this)!=true) return;
            Guard(()=>
            {
                File.WriteAllText(dialog.FileName,selected.Definition.Json,new UTF8Encoding(false));
                _status.Text="Definition exported without local source document bytes or filesystem paths.";
            });
        }
        private void Inspect(bool electrical)
        {
            var selected=Current;
            if(selected==null) { _status.Text="Select an exact identity before checking source bytes."; return; }
            var dialog=new OpenFileDialog {Title=electrical?"Select original electrical document bytes":"Select original mechanical document bytes",Filter="Original documents (*.*)|*.*",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true) return;
            Guard(()=>
            {
                var check=electrical?selected.InspectElectrical(dialog.FileName):selected.InspectMechanical(dialog.FileName);
                _receipt.Text=selected.Describe();
                _status.Text=check.Status;
                _acknowledge.IsChecked=false;
            });
        }
        private void PreviewImpedance()
        {
            var selected=Current;
            if(selected==null) { _status.Text="Select an R/C/L source identity first."; return; }
            var window=new Window {Owner=this,Title="Declared source impedance · not circuit results",Width=900,Height=720,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            var root=new DockPanel {Margin=new Thickness(12)};
            var actions=new WrapPanel();
            var minimum=new TextBox {Text="1",Width=100,MaxLength=40,Margin=new Thickness(4),ToolTip="Explicit minimum preview Hz"};
            var maximum=new TextBox {Text="1000000",Width=100,MaxLength=40,Margin=new Thickness(4),ToolTip="Explicit maximum preview Hz; not a validated bandwidth"};
            var output=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var calculate=new Button {Content="Calculate 33 nominal points",Margin=new Thickness(4)};
            var export=new Button {Content="Export current table CSV",Margin=new Thickness(4),IsEnabled=false};
            DiscreteSourcePreview preview=null;
            Action invalidate=()=> { preview=null; export.IsEnabled=false; output.Text="Bounds changed. Calculate explicitly; no previous table is presented as current."; };
            minimum.TextChanged+=(s,e)=>invalidate();
            maximum.TextChanged+=(s,e)=>invalidate();
            calculate.Click+=(s,e)=>
            {
                try
                {
                    preview=null; export.IsEnabled=false;
                    if(!double.TryParse(minimum.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double low)
                        ||!double.TryParse(maximum.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double high))
                        throw new ArgumentException("Enter explicit invariant numeric bounds in Hz.");
                    preview=DiscreteSourcePreview.Sweep(selected.Definition.CreateValue(),low,high,33);
                    output.Text=preview.Describe(); export.IsEnabled=true;
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { output.Text="Preview withheld: "+ex.Message; }
            };
            export.Click+=(s,e)=>
            {
                if(preview==null) return;
                var dialog=new SaveFileDialog {Title="Export declared-equivalent impedance",Filter="CSV (*.csv)|*.csv",FileName="source-equivalent-impedance.csv"};
                if(dialog.ShowDialog(window)!=true) return;
                Guard(()=>File.WriteAllText(dialog.FileName,preview.Csv(),new UTF8Encoding(false)));
            };
            actions.Children.Add(new TextBlock {Text="Min / max Hz:",Margin=new Thickness(4)});
            actions.Children.Add(minimum); actions.Children.Add(maximum);
            actions.Children.Add(calculate); actions.Children.Add(export);
            DockPanel.SetDock(actions,Dock.Top); root.Children.Add(actions);
            root.Children.Add(output); window.Content=root; window.ShowDialog();
        }
        private void Remove()
        {
            var selected=Current;
            if(selected==null) return;
            if(MessageBox.Show(this,"Remove "+selected.DisplayName+" from the session shelf only? Existing placed instances keep their own immutable definition.","Remove source assertion",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
            _shelf.Remove(selected.Identity);
            Refresh(null);
        }
        private void Guard(Action action)
        {
            try { action(); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException||ex is JsonException||ex is OverflowException||ex is System.Collections.Generic.KeyNotFoundException||ex is FormatException)
            {
                _status.Text="Source operation rejected: "+ex.Message;
            }
        }
    }
}
