using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Parts;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class DiscreteSourceShelfWindow
    {
        private void AttachNativeTopology()
        {
            var selected=Current;
            if(selected==null) { _status.Text="Select an exact passive source identity first."; return; }
            var file=new OpenFileDialog {Title="Read original local native R/C/L library · no execution",Filter="Native libraries (*.lib;*.sub;*.cir)|*.lib;*.sub;*.cir|Text files (*.*)|*.*",CheckFileExists=true};
            if(file.ShowDialog(this)!=true) return;
            Guard(()=>
            {
                var info=new FileInfo(file.FileName);
                if(info.Length<=0||info.Length>LocalPassiveNetworkLibrary.MaximumBytes) throw new ArgumentException("Native file must contain 1 byte to 8 MiB of original UTF-8 source.");
                var library=LocalPassiveNetworkLibrary.Parse(File.ReadAllBytes(file.FileName));
                if(!library.SourceSha256.Equals(selected.Definition.ElectricalSha256,StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Selected native library does not match this definition's electrical SHA-256. Do not attach a model from unrelated source bytes.");
                var window=new Window {Owner=this,Title="Explicit native model selection · no inferred equivalent",Width=980,Height=760,MinWidth=740,MinHeight=520,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                var root=new DockPanel {Margin=new Thickness(12)};
                var top=new StackPanel();
                top.Children.Add(new TextBlock {Text=selected.DisplayName+"\nChoose exact native identity and an explicit frequency interval. Attachment replaces the entire legacy equivalent; physical body, lead seating and both external pins are preserved.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
                var choices=new ComboBox {ItemsSource=library.Choices,Margin=new Thickness(4)};
                top.Children.Add(choices);
                var bounds=new WrapPanel();
                var low=NumberBox("1","Owner-declared minimum Hz, strictly positive");
                var high=NumberBox("1000000","Owner-declared maximum Hz, greater than minimum");
                bounds.Children.Add(new TextBlock {Text="Declared min / max Hz",Margin=new Thickness(4)});
                bounds.Children.Add(low); bounds.Children.Add(high);
                var inspect=new Button {Content="Extract and inspect exact topology",Margin=new Thickness(4)};
                bounds.Children.Add(inspect); top.Children.Add(bounds);
                DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
                var bottom=new StackPanel();
                var acknowledge=new CheckBox {Content="I explicitly replace all legacy passive coefficients with these exact native branches; the nominal main value becomes a label only.",Margin=new Thickness(4)};
                bottom.Children.Add(acknowledge);
                var buttons=new WrapPanel();
                var adopt=new Button {Content="Adopt reviewed topology into session identity",IsEnabled=false,Margin=new Thickness(4)};
                buttons.Children.Add(adopt); buttons.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(4)});
                bottom.Children.Add(buttons); DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
                var receipt=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
                root.Children.Add(receipt); window.Content=root;
                DiscreteSourceDefinition candidate=null;
                Action invalidate=()=> { candidate=null; adopt.IsEnabled=false; acknowledge.IsChecked=false; receipt.Text="Selection or interval changed. Extract explicitly before adoption."; };
                choices.SelectionChanged+=(s,e)=>invalidate();
                low.TextChanged+=(s,e)=>invalidate(); high.TextChanged+=(s,e)=>invalidate();
                acknowledge.Checked+=(s,e)=>adopt.IsEnabled=candidate!=null;
                acknowledge.Unchecked+=(s,e)=>adopt.IsEnabled=false;
                inspect.Click+=(s,e)=>
                {
                    candidate=null; adopt.IsEnabled=false; acknowledge.IsChecked=false;
                    try
                    {
                        var choice=choices.SelectedItem as LocalPassiveNetworkChoice;
                        if(choice==null) throw new ArgumentException("Select an explicit inventoried native subcircuit.");
                        var network=library.Extract(choice.Name,ReadNumber(low),ReadNumber(high));
                        candidate=selected.Definition.WithNetwork(network,true);
                        receipt.Text=candidate.Describe();
                    }
                    catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                    { receipt.Text="Extraction refused: "+ex.Message; }
                };
                adopt.Click+=(s,e)=>
                {
                    if(candidate==null||acknowledge.IsChecked!=true) return;
                    try
                    {
                        _shelf.ReplaceReviewed(selected.Definition,candidate);
                        window.DialogResult=true;
                    }
                    catch(ArgumentException ex) { receipt.Text="Adoption refused: "+ex.Message; }
                };
                if(window.ShowDialog()==true)
                {
                    Refresh(selected.Identity);
                    _status.Text="Literal topology adopted for future placement. Existing placed instances remain immutable; session document checks were reset for explicit review.";
                }
            });
        }
        private void PreviewNativeBranches()
        {
            var selected=Current;
            if(selected?.Definition.Network==null) { _status.Text="Select a source identity with an explicit native passive topology first."; return; }
            var network=selected.Definition.Network;
            var window=new Window {Owner=this,Title="Native branch power / energy · normalized preview only",Width=1000,Height=760,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
            var root=new DockPanel {Margin=new Thickness(12)};
            var top=new StackPanel();
            top.Children.Add(new TextBlock {Text="The source's literal branches are solved using one RMS ampere. This is a mathematical normalization, not a physical current rating, live circuit state or electrothermal qualification. Singular/resonant ill-conditioned points are refused without gmin or epsilon frequency.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            var actions=new WrapPanel();
            var frequency=NumberBox(network.MinimumFrequencyHz.ToString("G17",CultureInfo.InvariantCulture),"Strictly positive frequency within declared source interval");
            var calculate=new Button {Content="Calculate branch evidence",Margin=new Thickness(4)};
            var export=new Button {Content="Export branch CSV",Margin=new Thickness(4),IsEnabled=false};
            actions.Children.Add(new TextBlock {Text="Hz",Margin=new Thickness(4)});
            actions.Children.Add(frequency); actions.Children.Add(calculate); actions.Children.Add(export);
            top.Children.Add(actions); DockPanel.SetDock(top,Dock.Top); root.Children.Add(top);
            var output=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
            root.Children.Add(output); window.Content=root;
            PassiveNetworkFrequencyPoint point=null;
            frequency.TextChanged+=(s,e)=> { point=null; export.IsEnabled=false; output.Text="Frequency changed. Calculate explicitly; no stale result is exported."; };
            calculate.Click+=(s,e)=>
            {
                point=null; export.IsEnabled=false;
                try
                {
                    point=PassiveNetworkFrequencyPoint.Evaluate(network,ReadNumber(frequency));
                    output.Text=point.Describe(); export.IsEnabled=true;
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                { output.Text="Native preview withheld: "+ex.Message; }
            };
            export.Click+=(s,e)=>
            {
                if(point==null) return;
                var file=new SaveFileDialog {Title="Export normalized native branch evidence",Filter="CSV (*.csv)|*.csv",FileName="native-branch-preview.csv"};
                if(file.ShowDialog(window)!=true) return;
                Guard(()=>File.WriteAllText(file.FileName,point.Csv(),new UTF8Encoding(false)));
            };
            window.ShowDialog();
        }
        private static TextBox NumberBox(string text,string tooltip)
        {
            return new TextBox {Text=text,ToolTip=tooltip,Width=140,MaxLength=40,Margin=new Thickness(4)};
        }
        private static double ReadNumber(TextBox input)
        {
            if(!double.TryParse(input.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double number)||!double.IsFinite(number))
                throw new ArgumentException("Enter explicit finite invariant-culture numeric frequency values in Hz.");
            return number;
        }
    }
}
