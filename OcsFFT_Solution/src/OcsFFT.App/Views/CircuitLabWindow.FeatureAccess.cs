using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private sealed class LabFeatureAccess
        {
            internal FrameworkElement Control;
            internal string Label;
            internal string Dock;
            internal string Section;
            internal List<FrameworkElement> Containers;
            public override string ToString()=>Section+" › "+Label;
        }
        private readonly List<LabFeatureAccess> _labFeatures=new List<LabFeatureAccess>();
        private Window _labFeatureWindow;
        private static string FeatureCaption(FrameworkElement element)
        {
            string text=AutomationProperties.GetName(element);
            if(!string.IsNullOrWhiteSpace(text)) return text;
            if(element is ContentControl content&&content.Content is string caption&&!string.IsNullOrWhiteSpace(caption))
                return caption;
            if(element.ToolTip is string tip&&!string.IsNullOrWhiteSpace(tip)) return tip;
            if(element.Parent is Panel panel)
            {
                int index=panel.Children.IndexOf(element);
                if(index>0&&panel.Children[index-1] is TextBlock label&&!string.IsNullOrWhiteSpace(label.Text))
                    return label.Text;
            }
            return string.IsNullOrWhiteSpace(element.Name)?element.GetType().Name:element.Name;
        }
        private void InitializeLabFeatureAccess()
        {
            var seen=new HashSet<DependencyObject>();
            CaptureLabFeatures(this,"workbench","Workbench",new List<FrameworkElement>(),seen);
            PreviewKeyDown+=OnLabAccessKeyDown;
            Loaded+=(s,e)=>
            {
                // Honour the available work area rather than opening partly
                // offscreen on 1366x768 laptops or a scaled desktop.
                var area=SystemParameters.WorkArea;
                MinHeight=Math.Min(MinHeight,area.Height);
                MinWidth=Math.Min(MinWidth,area.Width);
                MaxHeight=area.Height;
                MaxWidth=area.Width;
                Width=Math.Min(Width,area.Width);
                Height=Math.Min(Height,area.Height);
            };
            Closed+=(s,e)=>_labFeatureWindow?.Close();
        }
        private void CaptureLabFeatures(DependencyObject node,string dock,string section,
            List<FrameworkElement> containers,HashSet<DependencyObject> seen)
        {
            if(!seen.Add(node)) return;
            if(node is FrameworkElement element)
            {
                if(element==RuntimeSettingsCard) { dock="runtime"; section="Run settings / project"; }
                else if(element==ScopePanel) { dock="scope"; section="Oscilloscope"; }
                else if(element==GeneratorEditorPanel) { dock="generator"; section="Function generator"; }
                else if(element==SupplyEditorPanel) { dock="supply"; section="DC supply"; }
                else if(element==WorkbenchAppearancePanel) { dock="studio"; section="Studio"; }
                else if(element==LabDiagnosticsHost) { dock="diagnostics"; section="Diagnostics"; }
                else if(element==AnalysisResultsHost) { dock="analysis"; section="Analysis / report"; }
                else if(element is Border card&&card.Parent==InspectorCards)
                {
                    var stack=card.Child as StackPanel;
                    var heading=stack?.Children.OfType<TextBlock>().FirstOrDefault();
                    section=heading?.Text??"Properties";
                    dock=section=="COMPONENT LIBRARY"?"library":"inspect";
                }
                if(element is Expander expander) section+=" / "+expander.Header;
                if(element is TabItem tab) section+=" / "+tab.Header;
                var path=new List<FrameworkElement>(containers) {element};
                if(element is ButtonBase||element is TextBox||element is ComboBox||element is Slider)
                    _labFeatures.Add(new LabFeatureAccess {Control=element,Label=FeatureCaption(element),Dock=dock,Section=section,Containers=path});
                foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                    CaptureLabFeatures(child,dock,section,path,seen);
                return;
            }
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                CaptureLabFeatures(child,dock,section,containers,seen);
        }
        private void OnLabAccessKeyDown(object sender,KeyEventArgs e)
        {
            if(e.Key==Key.F1)
            {
                OnFindLabFeature(sender,new RoutedEventArgs());
                e.Handled=true;
                return;
            }
            // Keep native text-editor undo/redo and caret shortcuts intact.
            if(Keyboard.FocusedElement is TextBoxBase||Keyboard.FocusedElement is PasswordBox) return;
            if((Keyboard.Modifiers&ModifierKeys.Control)==0
                ||(Keyboard.Modifiers&(ModifierKeys.Alt|ModifierKeys.Windows))!=0) return;
            if(e.Key==Key.Z)
            {
                ReplayPhysicalDocument((Keyboard.Modifiers&ModifierKeys.Shift)!=0);
                e.Handled=true;
            }
            else if(e.Key==Key.Y)
            {
                ReplayPhysicalDocument(true);
                e.Handled=true;
            }
        }
        private void OnFindLabFeature(object sender,RoutedEventArgs e)
        {
            if(_labFeatureWindow!=null) { _labFeatureWindow.Activate(); return; }
            var search=new TextBox {Margin=new Thickness(8),ToolTip="Search a command, setting, section or control name"};
            AutomationProperties.SetName(search,"Search laboratory features");
            var list=new ListBox {Margin=new Thickness(8),MinHeight=120};
            var note=new TextBlock {Margin=new Thickness(8),TextWrapping=TextWrapping.Wrap,
                Text="Find any declared laboratory action or input. Show opens its real panel and expands its section; it does not run the command. Context-dependent controls still require the matching selection or data. Availability is not proof of correct physics or successful execution."};
            var show=new Button {Content="Show selected control",Margin=new Thickness(8),Padding=new Thickness(12,6,12,6)};
            var export=new Button {Content="Export current access inventory…",Margin=new Thickness(8),Padding=new Thickness(12,6,12,6)};
            var buttons=new WrapPanel(); buttons.Children.Add(show); buttons.Children.Add(export);
            var layout=new DockPanel(); DockPanel.SetDock(search,Dock.Top); layout.Children.Add(search);
            DockPanel.SetDock(note,Dock.Bottom); layout.Children.Add(note);
            DockPanel.SetDock(buttons,Dock.Bottom); layout.Children.Add(buttons); layout.Children.Add(list);
            var window=new Window {Owner=this,Title="Find laboratory feature · source controls, not runtime certification",
                Width=700,Height=580,MinWidth=440,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=layout,
                MaxWidth=SystemParameters.WorkArea.Width,MaxHeight=SystemParameters.WorkArea.Height};
            void Filter()
            {
                string text=search.Text.Trim();
                list.ItemsSource=_labFeatures.Where(f=>text.Length==0||f.ToString().IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0
                    ||f.Control.Name.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(f=>f.Section).ThenBy(f=>f.Label).ToArray();
                if(list.Items.Count>0) list.SelectedIndex=0;
            }
            void Reveal()
            {
                if(!(list.SelectedItem is LabFeatureAccess feature)) return;
                window.Close();
                RevealLabFeature(feature);
            }
            search.TextChanged+=(s,args)=>Filter();
            show.Click+=(s,args)=>Reveal();
            list.MouseDoubleClick+=(s,args)=>Reveal();
            export.Click+=(s,args)=>ExportLabAccessInventory();
            window.PreviewKeyDown+=(s,args)=>
            {
                if(args.Key==Key.Escape) { window.Close(); args.Handled=true; }
                else if(args.Key==Key.Enter) { Reveal(); args.Handled=true; }
            };
            window.Closed+=(s,args)=>_labFeatureWindow=null;
            _labFeatureWindow=window;
            Filter(); window.Show(); search.Focus();
        }
        private void RevealLabFeature(LabFeatureAccess feature)
        {
            bool sameInstrument=feature.Dock=="scope"&&ScopePanel.IsVisible
                ||feature.Dock=="generator"&&GeneratorEditorPanel.IsVisible
                ||feature.Dock=="supply"&&SupplyEditorPanel.IsVisible
                ||feature.Dock=="studio"&&WorkbenchAppearancePanel.IsVisible;
            if(feature.Dock!="workbench"&&!sameInstrument)
                OnOpenWorkspaceDock(new Button {Tag=feature.Dock},new RoutedEventArgs());
            // The report and plot share a host but deliberately exclude each
            // other. Reveal the correct branch, not an invisible report child.
            if(feature.Control==ResultBox)
                OnOpenWorkspaceDock(new Button {Tag="report"},new RoutedEventArgs());
            foreach(var container in feature.Containers)
            {
                if(container is Expander expander) expander.IsExpanded=true;
                if(container is TabItem tab) tab.IsSelected=true;
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>
            {
                feature.Control.BringIntoView();
                feature.Control.Focus();
                if(!feature.Control.IsVisible)
                    MessageBox.Show(this,"This control is conditional and remains hidden in the current context. Select a compatible part, wire or instrument, or produce the required accepted data first. It has not been force-enabled.\n\n"+feature,
                        "Context required",MessageBoxButton.OK,MessageBoxImage.Information);
                else if(!feature.Control.IsEnabled)
                    SelectionLine.Text="Control located but disabled by its current context: "+feature;
                else SelectionLine.Text="Located: "+feature+". The action has not been executed.";
            }));
        }
        private void ExportLabAccessInventory()
        {
            var dialog=new Microsoft.Win32.SaveFileDialog {Title="Export current control availability (not functional certification)",
                Filter="Tab-separated text (*.tsv)|*.tsv",FileName="CircuitLab-control-access.tsv"};
            if(dialog.ShowDialog(_labFeatureWindow??this)!=true) return;
            try
            {
                string Clean(string value)=>(value??"").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
                var text=new StringBuilder("# Current WPF control state only; hidden controls may be reachable through panels or selection. No actions executed; no functional certification.\nsection\tlabel\tname\ttype\tvisible_now\tenabled_now\twidth\theight\n");
                foreach(var f in _labFeatures.OrderBy(f=>f.Section).ThenBy(f=>f.Label))
                    text.Append(Clean(f.Section)).Append('\t').Append(Clean(f.Label)).Append('\t').Append(f.Control.Name).Append('\t')
                        .Append(f.Control.GetType().Name).Append('\t').Append(f.Control.IsVisible).Append('\t').Append(f.Control.IsEnabled).Append('\t')
                        .Append(f.Control.ActualWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\t')
                        .Append(f.Control.ActualHeight.ToString(System.Globalization.CultureInfo.InvariantCulture)).AppendLine();
                System.IO.File.WriteAllText(dialog.FileName,text.ToString(),Encoding.UTF8);
            }
            catch(Exception error) when(error is System.IO.IOException||error is UnauthorizedAccessException)
            { MessageBox.Show(_labFeatureWindow??this,error.Message,"Access inventory export refused",MessageBoxButton.OK,MessageBoxImage.Warning); }
        }
    }
}
