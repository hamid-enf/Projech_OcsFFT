using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed partial class BenchObservationWindow : Window
    {
        private readonly BenchElectricalTargetHistory _history;
        private readonly string _trajectory;
        private readonly Action<long> _inspectOriginal;
        private readonly Action<BenchObservationEvaluation> _pinForBundle;
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly ComboBox _quantity=new ComboBox {Margin=new Thickness(0,3,0,6)};
        private readonly ComboBox _orientation=new ComboBox {Margin=new Thickness(0,3,0,6)};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly DataGrid _points=new DataGrid {IsReadOnly=true,AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,SelectionMode=DataGridSelectionMode.Single};
        private readonly Canvas _plot=new Canvas {Height=280,MinWidth=520,Background=new SolidColorBrush(Color.FromRgb(16,28,40))};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        private readonly Button _export=new Button {Content="Export pinned check + original dots ZIP…",IsEnabled=false,Margin=new Thickness(4)};
        private readonly Button _saveRule=new Button {Content="Save explicit rule JSON…",IsEnabled=false,Margin=new Thickness(4)};
        private BenchObservationEvaluation _evaluation;
        private bool _loading;

        public BenchObservationWindow(BenchElectricalTargetHistory history,string trajectory,Action<long> inspectOriginal,Action<BenchObservationEvaluation> pinForBundle=null)
        {
            _history=history??throw new ArgumentNullException(nameof(history));
            _trajectory=trajectory;
            _inspectOriginal=inspectOriginal;
            _pinForBundle=pinForBundle;
            Title="Pinned V/I observation check · "+history.Kind+" "+history.Id;
            Width=1260;
            Height=900;
            MinWidth=1000;
            MinHeight=650;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var heading=new TextBlock
            {
                Text="PINNED original publications only · "+history.Kind+" "+history.Id+" · local trajectory "+trajectory
                    +". Live simulation may continue independently. No automatic limits, clock changes, waveforms or continuous-signal pass.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(4,4,4,12)
            };
            root.Children.Add(heading);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(320)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var form=new StackPanel {Margin=new Thickness(0,0,12,0)};
            AddField(form,"name","Explicit rule name",120);
            AddField(form,"basis","Owner limit basis / intended simple check",800);
            form.Children.Add(new TextBlock {Text="Signed quantity · no absolute-value conversion"});
            _quantity.Items.Add(BenchObservedQuantity.Voltage);
            _quantity.Items.Add(BenchObservedQuantity.Current);
            _quantity.SelectedIndex=0;
            form.Children.Add(_quantity);
            form.Children.Add(new TextBlock {Text="Required original terminal orientation",TextWrapping=TextWrapping.Wrap});
            var orientations=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var sample in history.Samples)
            {
                if(sample.Present) orientations.Add(sample.Item.Orientation);
            }
            foreach(string orientation in orientations)
                _orientation.Items.Add(orientation);
            _orientation.SelectedIndex=-1;
            form.Children.Add(_orientation);
            AddField(form,"start","Inclusive start accepted time [s]",40);
            AddField(form,"end","Inclusive end accepted time [s]",40);
            var endpoints=new Button {Content="Use first / last retained times",Margin=new Thickness(0,4,0,8)};
            endpoints.Click+=(s,e)=>UseRetainedTimes();
            form.Children.Add(endpoints);
            AddField(form,"lower","Inclusive signed lower limit [V or A]",40);
            AddField(form,"upper","Inclusive signed upper limit [V or A]",40);
            AddField(form,"minimum","Minimum comparable publications (2–128)",8);
            AddField(form,"gap","Maximum adjacent publication separation [s]",40);
            form.Children.Add(new TextBlock
            {
                Text="Enter limits and coverage policy explicitly. Choosing retained endpoints sets only times, never limits. Unknown is not zero; a gap is not filled. Limits come from you, not the library or manufacturer.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(0,8,0,0)
            });
            body.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Check / coverage report",Content=_report});
            tabs.Items.Add(new TabItem {Header="Original endpoints",Content=_points});
            var plotArea=new StackPanel();
            plotArea.Children.Add(new TextBlock {Text="Dots only: cyan within limits; red observed violation; gray cross unknown/absent/orientation mismatch. Gold lines are explicit limits, not reconstructed waveforms.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)});
            plotArea.Children.Add(_plot);
            tabs.Items.Add(new TabItem {Header="Original dots + user limits",Content=new ScrollViewer {Content=plotArea,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto}});
            Grid.SetColumn(tabs,1);
            body.Children.Add(tabs);
            Grid.SetRow(body,1);
            root.Children.Add(body);
            var actions=new WrapPanel();
            var evaluate=new Button {Content="Evaluate explicit limits on pinned dots",Margin=new Thickness(4)};
            var open=new Button {Content="Load exact-target rule JSON…",Margin=new Thickness(4)};
            var inspect=new Button {Content="Inspect selected original publication",Margin=new Thickness(4)};
            var firstViolation=new Button {Content="Select first observed violation",Margin=new Thickness(4)};
            var close=new Button {Content="Close · no solver changes",IsCancel=true,Margin=new Thickness(4)};
            actions.Children.Add(evaluate);
            actions.Children.Add(open);
            actions.Children.Add(_saveRule);
            actions.Children.Add(_export);
            var pin=new Button {Content="Pin this check to owner bundle",Margin=new Thickness(4),IsEnabled=pinForBundle!=null};
            pin.Click+=(s,e)=>
            {
                if(_evaluation==null) { _status.Text="Evaluate explicit limits before pinning a check."; return; }
                _pinForBundle?.Invoke(_evaluation);
                _status.Text="This immutable check explicitly pinned to the owner bundle; later field edits do not rewrite that historical pin. A new pin replaces the previous transient check only.";
            };
            actions.Children.Add(pin);
            actions.Children.Add(inspect);
            actions.Children.Add(firstViolation);
            var nextIssue=new Button {Content="Next violating / unavailable original point",Margin=new Thickness(4)};
            nextIssue.Click+=(s,e)=>SelectNextIssue();
            actions.Children.Add(nextIssue);
            var minimum=new Button {Content="Select retained comparable minimum",Margin=new Thickness(4)};
            var maximum=new Button {Content="Select retained comparable maximum",Margin=new Thickness(4)};
            minimum.Click+=(s,e)=>SelectObservedExtremum(false);
            maximum.Click+=(s,e)=>SelectObservedExtremum(true);
            actions.Children.Add(minimum);
            actions.Children.Add(maximum);
            actions.Children.Add(close);
            Grid.SetRow(actions,2);
            root.Children.Add(actions);
            Grid.SetRow(_status,3);
            root.Children.Add(_status);
            Content=root;
            AddColumns();
            evaluate.Click+=(s,e)=>Evaluate();
            open.Click+=(s,e)=>OpenRule();
            _saveRule.Click+=(s,e)=>SaveRule();
            _export.Click+=(s,e)=>Export();
            inspect.Click+=(s,e)=>InspectSelected();
            firstViolation.Click+=(s,e)=>SelectFirstViolation();
            _quantity.SelectionChanged+=(s,e)=>Invalidate("Quantity changed; evaluate the explicit limits again.");
            _orientation.SelectionChanged+=(s,e)=>Invalidate("Orientation changed; old results are no longer current.");
            _plot.SizeChanged+=(s,e)=>DrawPlot();
            foreach(var field in _fields.Values)
                field.TextChanged+=(s,e)=>Invalidate("Rule fields changed; prior check/export invalidated. Evaluate again.");
            _report.Text=history.ToText();
            _status.Text="History pinned read-only. Enter an explicit rule or load one for this exact target; no automatic successful result is generated.";
        }

        private void AddField(StackPanel form,string key,string caption,int maximum)
        {
            form.Children.Add(new TextBlock {Text=caption,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)});
            var box=new TextBox {MaxLength=maximum,Margin=new Thickness(0,3,0,5)};
            _fields.Add(key,box);
            form.Children.Add(box);
        }

        private void AddColumns()
        {
            Column("Original #","Publication");
            Column("Accepted s","AcceptedSeconds");
            Column("Observation state","State");
            Column("Signed value","Value");
            Column("Value − lower","LowerMargin");
            Column("Upper − value","UpperMargin");
            Column("Comparable","Comparable");
            Column("Before fault","Sample.LastAcceptedBeforeFault");
            Column("Original orientation","Sample.Item.Orientation");
        }

        private void Column(string header,string path)
        {
            _points.Columns.Add(new DataGridTextColumn
            {
                Header=header,
                Binding=new System.Windows.Data.Binding(path),
                Width=DataGridLength.Auto
            });
        }

        private void Invalidate(string reason)
        {
            if(_loading) return;
            _evaluation=null;
            _points.ItemsSource=null;
            _plot.Children.Clear();
            _report.Clear();
            _saveRule.IsEnabled=false;
            _export.IsEnabled=false;
            _status.Text=reason;
        }

        private void UseRetainedTimes()
        {
            if(_history.Samples.Count<2)
            {
                _status.Text="Fewer than two original publications retained. No interval or repeated sample is fabricated.";
                return;
            }
            _fields["start"].Text=Number(_history.Samples[0].PhysicalSeconds);
            _fields["end"].Text=Number(_history.Samples[_history.Samples.Count-1].PhysicalSeconds);
            _status.Text="Copied exact original endpoint times only. You still choose limits, orientation and coverage policy explicitly.";
        }

        private static string Number(double number)
        {
            return number.ToString("G17",CultureInfo.InvariantCulture);
        }

        private double Numeric(string field)
        {
            if(!double.TryParse(_fields[field].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Enter finite invariant numeric text (decimal point '.', optional exponent) for "+field+". No locale/unit guessing.");
            return value;
        }

        private BenchObservationRule ReadRule()
        {
            if(!(_quantity.SelectedItem is BenchObservedQuantity quantity))
                throw new ArgumentException("Choose voltage or current explicitly.");
            string orientation=_orientation.SelectedItem as string;
            if(orientation==null)
                throw new ArgumentException("Choose one explicit original terminal orientation. No default sign is assumed.");
            if(!int.TryParse(_fields["minimum"].Text,NumberStyles.None,CultureInfo.InvariantCulture,out int count))
                throw new ArgumentException("Minimum original point count must be an explicit integer.");
            return new BenchObservationRule(_fields["name"].Text,_fields["basis"].Text,_history.Kind,_history.Id,orientation,quantity,
                Numeric("start"),Numeric("end"),Numeric("lower"),Numeric("upper"),count,Numeric("gap"));
        }

        private void Evaluate()
        {
            Invalidate("Evaluating only the pinned original publications.");
            try
            {
                ApplyEvaluation(new BenchObservationEvaluation(ReadRule(),_history,_trajectory));
            }
            catch(Exception ex) when(IsReviewError(ex))
            {
                _status.Text="Observation check refused: "+ex.Message+". No pass, replacement limits or waveform inferred.";
            }
        }

        private void ApplyEvaluation(BenchObservationEvaluation evaluation)
        {
            _evaluation=evaluation;
            _points.ItemsSource=evaluation.Points;
            _report.Text=evaluation.ToText();
            _saveRule.IsEnabled=true;
            _export.IsEnabled=true;
            DrawPlot();
            _status.Text=evaluation.Summary;
        }

        private void SelectFirstViolation()
        {
            if(_evaluation?.FirstViolation==null)
            {
                _status.Text="No comparable observed violation in the current check. This is not a continuous-signal or whole-run pass.";
                return;
            }
            _points.SelectedItem=_evaluation.FirstViolation;
            _points.ScrollIntoView(_evaluation.FirstViolation);
            _status.Text="Selected original violating publication #"+_evaluation.FirstViolation.Publication+"; no solver step, circuit selection or dock change.";
        }

        private void SelectObservedExtremum(bool maximum)
        {
            var point=maximum?_evaluation?.MaximumPoint:_evaluation?.MinimumPoint;
            if(point==null)
            {
                _status.Text="No comparable retained extremum in a current explicit check. Missing or orientation-mismatched values do not supply zero extrema.";
                return;
            }
            SelectPlotPoint(point);
            _status.Text="Selected earliest original comparable retained "+(maximum?"maximum":"minimum")+" at #"+point.Publication
                +". This is not a continuous peak; unobserved solver states are not reconstructed.";
        }

        private void SelectNextIssue()
        {
            if(_evaluation==null)
            {
                _status.Text="Evaluate an explicit rule before navigating evidence issues.";
                return;
            }
            var selected=_points.SelectedItem as BenchObservationPoint;
            int selectedIndex=-1;
            for(int i=0;i<_evaluation.Points.Count;i++)
            {
                if(ReferenceEquals(_evaluation.Points[i],selected))
                {
                    selectedIndex=i;
                    break;
                }
            }
            int count=_evaluation.Points.Count;
            for(int offset=1;offset<=count;offset++)
            {
                int index=(selectedIndex+offset)%count;
                var point=_evaluation.Points[index];
                if(!point.Violates&&point.Comparable&&!point.Sample.LastAcceptedBeforeFault) continue;
                SelectPlotPoint(point);
                _status.Text="Original issue #"+point.Publication+" · "+point.State
                    +(point.Sample.LastAcceptedBeforeFault?" · last accepted BEFORE fault":"")
                    +". Navigation wraps within the pinned interval; no missing point is synthesized.";
                return;
            }
            _status.Text="No violating, noncomparable or fault-marked original point in the pinned interval. Check coverage report: endpoint, publication-gap, eviction and interruption issues may still make the result inconclusive.";
        }

        private void InspectSelected()
        {
            var point=_points.SelectedItem as BenchObservationPoint;
            if(point==null)
            {
                _status.Text="Select an original endpoint row or dot first; arbitrary chart coordinates have no sample value.";
                return;
            }
            if(_inspectOriginal==null)
            {
                _status.Text="No live-history cursor callback supplied. Pinned numeric evidence remains available in the row and report.";
                return;
            }
            _inspectOriginal(point.Publication);
        }
    }
}
