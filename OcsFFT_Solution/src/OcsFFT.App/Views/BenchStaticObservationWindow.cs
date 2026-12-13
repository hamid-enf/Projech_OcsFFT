using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class BenchStaticObservationWindow : Window
    {
        private readonly BenchElectricalVisualSelection _selection;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(0,3,0,8)};
        private readonly CheckBox _orientation=new CheckBox {Content="Use the pinned original terminal orientation shown above",Margin=new Thickness(0,5,0,8)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _export=new Button {Content="Export explicit static check ZIP…",IsEnabled=false,Margin=new Thickness(4)};
        private BenchStaticObservation _evaluation;
        private readonly Action<BenchStaticObservation> _pinForBundle;

        public BenchStaticObservationWindow(BenchElectricalVisualSelection selection,Action<BenchStaticObservation> pinForBundle=null)
        {
            _selection=selection??throw new ArgumentNullException(nameof(selection));
            _pinForBundle=pinForBundle;
            if(!selection.Frame.IsStaticOperatingPoint)
                throw new ArgumentException("This inspector accepts only a pinned static operating point.");
            Title="One pinned DC observation · "+selection.Item.TargetKind+" "+selection.Item.Id;
            Width=1080;
            Height=760;
            MinWidth=850;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var heading=new TextBlock
            {
                Text="ONE PINNED STATIC DC POINT — no elapsed time, waveform or dynamic settling claim.\n"
                    +selection.CompactText(),
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(4,4,4,12)
            };
            root.Children.Add(heading);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(320)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            AddField(form,"name","Explicit check name",120);
            AddField(form,"basis","Owner limit basis (not inferred manufacturer data)",800);
            form.Children.Add(new TextBlock {Text="Signed quantity; current positive A→B, voltage A−B",TextWrapping=TextWrapping.Wrap});
            _quantity.Items.Add(BenchObservedQuantity.Voltage);
            _quantity.Items.Add(BenchObservedQuantity.Current);
            _quantity.SelectedIndex=0;
            form.Children.Add(_quantity);
            form.Children.Add(new TextBlock {Text="Pinned orientation: "+selection.Item.Orientation,TextWrapping=TextWrapping.Wrap});
            form.Children.Add(_orientation);
            AddField(form,"lower","Inclusive signed lower [V or A]",40);
            AddField(form,"upper","Inclusive signed upper [V or A]",40);
            form.Children.Add(new TextBlock
            {
                Text="Limits are entered explicitly. Unknown current is not zero. No implicit rounding tolerance, automatic abs(), probe correction, package limit, repeated sample, manufacturer rating or full-circuit pass is inferred. This check cannot restart DC or enable graphics.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,10,0,0)
            });
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Grid.SetColumn(_report,1);
            body.Children.Add(_report);
            Grid.SetRow(body,1);
            root.Children.Add(body);
            var actions=new WrapPanel();
            var evaluate=new Button {Content="Check this static value only",Margin=new Thickness(4)};
            var close=new Button {Content="Close · no solver changes",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(evaluate);
            actions.Children.Add(_export);
            var pin=new Button {Content="Pin this static check to owner bundle",Margin=new Thickness(4),IsEnabled=pinForBundle!=null};
            pin.Click+=(s,e)=>
            {
                if(_evaluation==null) { _status.Text="Evaluate this explicit static check before pinning."; return; }
                _pinForBundle?.Invoke(_evaluation);
                _status.Text="Immutable static check explicitly pinned to owner bundle. Later edits do not rewrite this historical pin; a new pin replaces the previous static check only.";
            };
            actions.Children.Add(pin);
            actions.Children.Add(close);
            Grid.SetRow(actions,2);
            root.Children.Add(actions);
            Grid.SetRow(_status,3);
            root.Children.Add(_status);
            Content=root;
            foreach(var field in _fields.Values)
                field.TextChanged+=(s,e)=>Invalidate();
            _quantity.SelectionChanged+=(s,e)=>Invalidate();
            _orientation.Checked+=(s,e)=>Invalidate();
            _orientation.Unchecked+=(s,e)=>Invalidate();
            evaluate.Click+=(s,e)=>Evaluate();
            _export.Click+=(s,e)=>Export();
            _report.Text=selection.ToText();
            _status.Text="Original static value pinned. Supply the check basis and signed limits, confirm original orientation, then evaluate explicitly.";
        }

        private void AddField(StackPanel form,string key,string caption,int maximum)
        {
            form.Children.Add(new TextBlock {Text=caption,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});
            var field=new TextBox {MaxLength=maximum,Margin=new Thickness(0,3,0,7)};
            _fields.Add(key,field);
            form.Children.Add(field);
        }

        private void Invalidate()
        {
            _evaluation=null;
            _export.IsEnabled=false;
            _report.Clear();
            _status.Text="Check fields changed. Previous result/export invalidated; the original static value remains unchanged.";
        }

        private double Numeric(string field)
        {
            if(!double.TryParse(_fields[field].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Enter finite invariant numeric text for "+field+" (decimal '.', optional exponent). No unit/locale guessing.");
            return value;
        }

        private void Evaluate()
        {
            Invalidate();
            try
            {
                if(_orientation.IsChecked!=true)
                    throw new ArgumentException("Confirm the displayed original terminal orientation explicitly; no default sign convention is silently accepted.");
                if(!(_quantity.SelectedItem is BenchObservedQuantity quantity))
                    throw new ArgumentException("Choose voltage or current explicitly.");
                var result=new BenchStaticObservation(_selection,quantity,_fields["name"].Text,_fields["basis"].Text,
                    _selection.Item.Orientation,Numeric("lower"),Numeric("upper"));
                _evaluation=result;
                _report.Text=result.ToText();
                _status.Text=result.Summary;
                _export.IsEnabled=true;
            }
            catch(Exception ex) when(IsError(ex))
            {
                _status.Text="Static observation check refused: "+ex.Message+". No replacement limits or successful result inferred.";
            }
        }

        private void Export()
        {
            if(_evaluation==null) return;
            string temporary=null;
            try
            {
                var files=_evaluation.Export();
                var dialog=new Microsoft.Win32.SaveFileDialog
                {
                    Title="Export one pinned static DC check · not whole-circuit acceptance",
                    Filter="Static evidence ZIP (*.zip)|*.zip",
                    DefaultExt=".zip",
                    AddExtension=true,
                    FileName="static-dc-observation-check.zip"
                };
                if(dialog.ShowDialog(this)!=true) return;
                temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dialog.FileName)),".static-observation-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Create))
                {
                    foreach(var file in files)
                    {
                        var entry=archive.CreateEntry(file.Key,CompressionLevel.Optimal);
                        using(var writer=new StreamWriter(entry.Open(),new UTF8Encoding(false)))
                            writer.Write(file.Value);
                    }
                }
                File.Move(temporary,dialog.FileName,true);
                temporary=null;
                _status.Text="Explicit static check exported with original frame. No timestamp, repeated samples, scope acquisition or full-circuit/hardware approval was created.";
            }
            catch(Exception ex) when(IsError(ex))
            {
                _status.Text="Static evidence export refused: "+ex.Message;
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

        private static bool IsError(Exception ex)
        {
            return ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is UnauthorizedAccessException
                ||ex is FormatException||ex is OverflowException||ex is System.Collections.Generic.KeyNotFoundException;
        }
    }
}
