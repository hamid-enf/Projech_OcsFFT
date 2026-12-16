using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Explicit user surface for the private authored-path session.</summary>
    internal sealed class WirePathEditorWindow : Window
    {
        private readonly WirePathSession _session;
        private readonly LabProject _source;
        private readonly Action<LabProject> _preview;
        private readonly ListBox _points=new ListBox {MinHeight=120,Margin=new Thickness(6)};
        private readonly TextBox _x=new TextBox {Text="0"};
        private readonly TextBox _y=new TextBox {Text="0"};
        private readonly TextBox _z=new TextBox {Text="0.01"};
        private readonly TextBox _color=new TextBox();
        private readonly TextBox _radius=new TextBox();
        private readonly ComboBox _mode=new ComboBox();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly Button _apply=new Button {Content="Apply as one document edit",Margin=new Thickness(6),Padding=new Thickness(12,6,12,6)};
        internal ProjectPublicationPlan Publication { get; private set; }
        internal WirePathEditorWindow(LabProject source,WireRouteId route,Action<LabProject> preview)
        {
            _session=new WirePathSession(source,route);
            _source=_session.OriginalDocument();
            _preview=preview??throw new ArgumentNullException(nameof(preview));
            Title="Authored wire path · "+route;
            Width=780; Height=650; MinWidth=560; MinHeight=400;
            MaxWidth=SystemParameters.WorkArea.Width; MaxHeight=SystemParameters.WorkArea.Height;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var layout=new DockPanel {Margin=new Thickness(10)};
            var help=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6),Text=
                "Private route editor · select an interior point to edit it. Coordinates and translation deltas are WORLD METRES, not millimetres. Pin endpoints are fixed. Changes preview behind this dialog only; Apply creates one Undo step. Cable tension, bend radius and clearance are not certified."};
            DockPanel.SetDock(help,Dock.Top); layout.Children.Add(help);
            var footer=new StackPanel(); footer.Children.Add(_status);
            var finish=new WrapPanel(); finish.Children.Add(_apply);
            AddButton(finish,"Cancel / keep original",()=>
            {
                if(_session.State==WirePathSessionState.Active) _session.Cancel();
                DialogResult=false;
            });
            footer.Children.Add(finish); DockPanel.SetDock(footer,Dock.Bottom); layout.Children.Add(footer);
            var form=new StackPanel();
            var coordinates=new Grid {Margin=new Thickness(6)};
            for(int i=0;i<3;i++) coordinates.ColumnDefinitions.Add(new ColumnDefinition());
            var boxes=new[] {_x,_y,_z}; var labels=new[] {"X (m)","Y (m)","Z (m)"};
            for(int i=0;i<3;i++)
            {
                var field=new StackPanel {Margin=new Thickness(4)};
                field.Children.Add(new TextBlock {Text=labels[i]});
                boxes[i].ToolTip="World coordinate or explicit translation delta in metres; invariant decimal point";
                field.Children.Add(boxes[i]); Grid.SetColumn(field,i); coordinates.Children.Add(field);
            }
            form.Children.Add(coordinates);
            var commands=new WrapPanel();
            AddButton(commands,"Append XYZ",()=>Edit(WirePathEdit.Append(ReadPoint())));
            AddButton(commands,"Insert XYZ before selected",()=>Edit(WirePathEdit.Insert(Selected(),ReadPoint())));
            AddButton(commands,"Replace selected with XYZ",()=>Edit(WirePathEdit.Replace(Selected(),ReadPoint())));
            AddButton(commands,"Remove selected",()=>Edit(WirePathEdit.Remove(Selected())));
            AddButton(commands,"Translate all by XYZ delta",()=> { var p=ReadPoint(); Edit(WirePathEdit.Translate(p.X,p.Y,p.Z)); });
            AddButton(commands,"Reverse control order only",()=>Edit(WirePathEdit.ReverseControls()));
            AddButton(commands,"Clear controls only",()=>Edit(WirePathEdit.Clear()));
            form.Children.Add(commands);
            var history=new WrapPanel();
            AddButton(history,"Undo private step",()=> { _session.Undo(); Refresh(); });
            AddButton(history,"Redo private step",()=> { _session.Redo(); Refresh(); });
            AddButton(history,"Review current after refusal",()=> { _session.ReviewCurrent(); Refresh(); });
            form.Children.Add(history);
            form.Children.Add(new TextBlock {Text="Appearance (ARGB / radius in mm) and explicit routing policy",Margin=new Thickness(6)});
            var appearance=new Grid {Margin=new Thickness(6)};
            for(int i=0;i<3;i++) appearance.ColumnDefinitions.Add(new ColumnDefinition());
            _source.WireRoutes.TryGet(route,out var initial);
            _color.Text=initial.ColorArgb.ToString("X8",CultureInfo.InvariantCulture);
            _color.ToolTip="Six RGB or eight ARGB hexadecimal digits; nonzero alpha";
            _radius.Text=(initial.RadiusMetres*1000).ToString("G9",CultureInfo.InvariantCulture);
            _radius.ToolTip="Insulation radius in millimetres, 0.10 to 2.50; not electrical gauge";
            _mode.ItemsSource=Enum.GetValues(typeof(WireRoutingMode)); _mode.SelectedItem=initial.Mode;
            appearance.Children.Add(_color); Grid.SetColumn(_radius,1); appearance.Children.Add(_radius);
            Grid.SetColumn(_mode,2); appearance.Children.Add(_mode); form.Children.Add(appearance);
            var style=new WrapPanel();
            AddButton(style,"Stage appearance / mode",()=>
            {
                var input=WireAppearanceInput.Parse(_color.Text,_radius.Text,(WireRoutingMode)_mode.SelectedItem);
                // Each instruction remains independently undoable inside this
                // private session; the document still receives only one edit.
                if(_session.TryEdit(WirePathEdit.Appearance(input.ColorArgb,input.RadiusMetres)))
                    _session.TryEdit(WirePathEdit.Mode(input.Mode));
                Refresh();
            });
            form.Children.Add(style);
            var formScroll=new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=310};
            DockPanel.SetDock(formScroll,Dock.Bottom); layout.Children.Add(formScroll);
            layout.Children.Add(_points); Content=layout;
            _points.SelectionChanged+=(s,e)=>
            {
                if(_session.State!=WirePathSessionState.Active||_points.SelectedIndex<0) return;
                _session.Preview().WireRoutes.TryGet(route,out var current);
                var p=current.ControlPoints[_points.SelectedIndex];
                _x.Text=p.X.ToString("R",CultureInfo.InvariantCulture);
                _y.Text=p.Y.ToString("R",CultureInfo.InvariantCulture);
                _z.Text=p.Z.ToString("R",CultureInfo.InvariantCulture);
            };
            _apply.Click+=(s,e)=>TryAction(()=> { Publication=_session.Prepare(_source); DialogResult=true; });
            Refresh();
        }
        protected override void OnClosed(EventArgs e)
        {
            if(_session.State==WirePathSessionState.Active) _session.Cancel();
            base.OnClosed(e);
        }
        private void AddButton(Panel host,string caption,Action action)
        {
            var button=new Button {Content=caption,Margin=new Thickness(3),Padding=new Thickness(8,4,8,4)};
            button.Click+=(s,e)=>TryAction(action); host.Children.Add(button);
        }
        private void TryAction(Action action)
        {
            try { action(); }
            catch(Exception error) when(error is ArgumentException||error is InvalidOperationException)
            { _status.Text="Refused: "+error.Message; _apply.IsEnabled=false; }
        }
        private int Selected()
        {
            if(_points.SelectedIndex<0) throw new ArgumentException("Select an existing interior control; pin endpoints are not in this list.");
            return _points.SelectedIndex;
        }
        private WireRoutePoint ReadPoint()
        {
            double Number(TextBox box)
            {
                if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value))
                    throw new ArgumentException("Enter finite metre coordinates with an invariant decimal point.");
                return value;
            }
            return new WireRoutePoint(Number(_x),Number(_y),Number(_z));
        }
        private void Edit(WirePathEdit edit) { _session.TryEdit(edit); Refresh(); }
        private void Refresh()
        {
            var candidate=_session.Preview(); candidate.WireRoutes.TryGet(_session.Route,out var wire);
            _points.ItemsSource=wire.ControlPoints.Select((point,index)=>index.ToString(CultureInfo.InvariantCulture)+": X="+point.X.ToString("G9",CultureInfo.InvariantCulture)
                +"  Y="+point.Y.ToString("G9",CultureInfo.InvariantCulture)+"  Z="+point.Z.ToString("G9",CultureInfo.InvariantCulture)+" m").ToArray();
            _apply.IsEnabled=_session.CanPrepare;
            _status.Text=(_session.Failure==null?"Private preview ready.":"Latest instruction refused: "+_session.Failure)
                +" Undo/Redo steps: "+_session.UndoCount+" / "+_session.RedoCount+". Changes document: "+_session.ChangesDocument;
            _preview(candidate);
        }
    }
}
