using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PhotovoltaicEditorWindow : Window
    {
        private readonly string _id;
        private readonly FunctionalGraphSession _session;
        private readonly ObservableCollection<FunctionalCoefficientRow> _coefficients=new ObservableCollection<FunctionalCoefficientRow>();
        private readonly ObservableCollection<PumpPinRow> _pins=new ObservableCollection<PumpPinRow>();
        private readonly DataGrid _grid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly DataGrid _pinGrid=new DataGrid {AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false};
        private readonly TextBox[] _dimensions={Input(".009"),Input(".006"),Input(".003")};
        private readonly TextBox _bodyMaterial=Input("Assumed molded insulating body");
        private readonly TextBox _leadMaterial=Input("Assumed fixed copper-alloy leads");
        private readonly TextBox _irradiance=Input("800");
        private readonly TextBox _afterLight=Input("1200");
        private readonly TextBox _lightOn=Input("0.0001");
        private readonly TextBox _lightOff=Input("0.0003");
        private readonly TextBox _ambient=Input("298.15");
        private readonly TextBox _attribution=Input("Explicit actual independent educational analog photovoltaic module law/package edit");
        private readonly TextBox _json=new TextBox {AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        private readonly ComponentAssemblyViewport _view=new ComponentAssemblyViewport();
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        public PhysicalAssemblyDocument Result { get; private set; }
        public PhotovoltaicEditorWindow(PhysicalAssemblyDocument graph,string component)
        {
            _id=component;
            _session=new FunctionalGraphSession(graph??throw new ArgumentNullException(nameof(graph)));
            if(Part().Analog?.Photovoltaic==null) throw new ArgumentException("Existing actual analog photovoltaic module required.");
            Title="Actual analog photovoltaic module / separate physics / independent fixed package";
            Width=1240;
            Height=820;
            MinWidth=920;
            MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(6)};
            Content=root;
            DockPanel.SetDock(_status,Dock.Bottom);
            root.Children.Add(_status);
            var settings=new StackPanel {Width=315};
            var scroll=new ScrollViewer {Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            DockPanel.SetDock(scroll,Dock.Right);
            root.Children.Add(scroll);
            Label(settings,"Changed actual assumptions attribution",_attribution);
            Add(settings,"Apply complete IC coefficient grid atomically",Physics);
            string[] names={"Independent fixed body length m","Independent fixed body width m","Independent fixed body height m"};
            for(int i=0;i<3;i++) Label(settings,names[i],_dimensions[i]);
            Label(settings,"Independent body material description",_bodyMaterial);
            Label(settings,"Independent lead material description",_leadMaterial);
            Add(settings,"Apply complete fixed body / all lead coordinates",Geometry);
            Label(settings,"Actual constant incident irradiance W/m2",_irradiance);
            Label(settings,"Optical pulse plateau W/m2",_afterLight);
            Label(settings,"Optical pulse onset seconds",_lightOn);
            Label(settings,"Optical pulse restoration seconds",_lightOff);
            Add(settings,"Replace optical program with constant irradiance",()=>Change(PhotovoltaicEdits.Illumination(_session.Current,_id,new AssemblyDrive(Number(_irradiance.Text),Number(_irradiance.Text),0,_session.Current.Duration,Evidence()))));
            Add(settings,"Replace optical program with two-edge irradiance pulse",()=>
            {
                double on=Number(_lightOn.Text),off=Number(_lightOff.Text);
                if(on<=0||off<=on||off>_session.Current.Duration) throw new ArgumentException("Ordered supported actual optical pulse edges required.");
                var timeline=new AssemblyDriveTimeline(Number(_irradiance.Text),new[] {new AssemblyDriveEdge(on,Number(_afterLight.Text)),new AssemblyDriveEdge(off,Number(_irradiance.Text))},Evidence());
                Change(PhotovoltaicEdits.Illumination(_session.Current,_id,new AssemblyDrive(timeline)));
            });
            Label(settings,"Prescribed actual ambient K",_ambient);
            Add(settings,"Apply independent ambient",()=>Change(PhotovoltaicEdits.Environment(_session.Current,_id,Number(_ambient.Text),Evidence())));
            Add(settings,"Write complete MODEL JSON only",()=>_json.Text=PhotovoltaicJson.Write(Part().Analog.Photovoltaic));
            Add(settings,"Adopt complete MODEL JSON / retain body and wiring",()=>Change(PhotovoltaicEdits.Replace(_session.Current,_id,PhotovoltaicJson.Read(_json.Text))));
            Add(settings,"Write complete actual IC+PACKAGE JSON",()=>_json.Text=AssemblyAnalogJson.Write(Part().Analog));
            Add(settings,"Adopt complete actual IC+PACKAGE JSON",()=>
            {
                var analog=AssemblyAnalogJson.Read(_json.Text);
                if(analog.Photovoltaic==null) throw new ArgumentException("Complete analog photovoltaic module plus independent package required.");
                Change(PhotovoltaicEdits.Replace(_session.Current,_id,analog.Photovoltaic,analog.Package));
            });
            Add(settings,"Undo accepted actual graph edit",()=> {_session.Undo();Refresh();});
            Add(settings,"Redo accepted actual graph edit",()=> {_session.Redo();Refresh();});
            Add(settings,"Accept CURRENT actual graph",()=> {Result=_session.Current;DialogResult=true;});
            settings.Children.Add(new TextBlock {
                Text="Coefficient changes never imply package changes; fixed lead coordinates never imply R/C/current/thermal calibration. Complete-model JSON excludes package and external graph by design; complete IC+PACKAGE JSON retains both. Numbered commercial pinout and manufacturer CAD remain unverified. External source programs, output storage/load and finite ballast supply are edited in the actual graph editor.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="Actual electrothermal photovoltaic module coefficients",Content=_grid});
            tabs.Items.Add(new TabItem {Header="Independent FIXED pin geometry in metres",Content=_pinGrid});
            tabs.Items.Add(new TabItem {Header="Actual package / explanatory cutaway",Content=_view});
            tabs.Items.Add(new TabItem {Header="Complete model OR IC+package JSON",Content=_json});
            tabs.Items.Add(new TabItem {Header="Actual evidence inventory",Content=_report});
            root.Children.Add(tabs);
            FunctionalCircuitDesignerWindow.Column(_grid,"Coefficient","Key",165,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Unit","Unit",80,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Selected value","Value",120,false);
            FunctionalCircuitDesignerWindow.Column(_grid,"Actual meaning","Meaning",470,true);
            FunctionalCircuitDesignerWindow.Column(_grid,"Original attribution","Evidence",360,true);
            foreach(string name in new[] {"Pin","AnchorX","AnchorY","AnchorZ","EndX","EndY","EndZ","Radius"})
                FunctionalCircuitDesignerWindow.Column(_pinGrid,name,name,105,name=="Pin");
            _grid.ItemsSource=_coefficients;
            _pinGrid.ItemsSource=_pins;
            Refresh();
        }
        private static TextBox Input(string text) => new TextBox {Text=text,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value)) throw new ArgumentException("Finite invariant-culture assumption required.");
            return value;
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private AssemblyComponent Part() => _session.Current.Components.Single(p=>p.Id==_id);
        private Provenance Evidence()
        {
            if(string.IsNullOrWhiteSpace(_attribution.Text)) throw new ArgumentException("Explicit changed assumption attribution required.");
            return new Provenance(SourceKind.UserDefined,_attribution.Text);
        }
        private static void Label(Panel parent,string text,UIElement field)
        {
            parent.Children.Add(new TextBlock {Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,9,4,2)});
            parent.Children.Add(field);
        }
        private void Add(Panel parent,string title,Action action)
        {
            var button=new Button {Content=title,Margin=new Thickness(4),Padding=new Thickness(3)};
            button.Click+=(s,e)=>
            {
                try {action();}
                catch(Exception error) {_status.Text=error.Message;}
            };
            parent.Children.Add(button);
        }
        private void Change(PhysicalAssemblyDocument graph)
        {
            _session.Adopt(graph);
            Refresh();
        }
        private void Physics()
        {
            _grid.CommitEdit(DataGridEditingUnit.Cell,true);
            _grid.CommitEdit(DataGridEditingUnit.Row,true);
            var old=Part().Analog.Photovoltaic;
            var values=old.Inputs.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
            var evidence=Evidence();
            var selected=_coefficients.Select(row=>
            {
                double value=Number(row.Value);
                return values[row.Key].Typ==value?values[row.Key]:ParameterSpec.Exact(row.Key,row.Unit,value,evidence);
            }).ToArray();
            Change(PhotovoltaicEdits.Replace(_session.Current,_id,new PhotovoltaicModel(old.Id,selected)));
        }
        private void Geometry()
        {
            _pinGrid.CommitEdit(DataGridEditingUnit.Cell,true);
            _pinGrid.CommitEdit(DataGridEditingUnit.Row,true);
            var old=Part().Analog.Package;
            var pins=_pins.Select(row=>new AssemblyAnalogPin(row.Pin,new IsolatedPackagePoint(Number(row.AnchorX),Number(row.AnchorY),Number(row.AnchorZ)),
                new IsolatedPackagePoint(Number(row.EndX),Number(row.EndY),Number(row.EndZ)),Number(row.Radius))).ToArray();
            double length=Number(_dimensions[0].Text),width=Number(_dimensions[1].Text),height=Number(_dimensions[2].Text);
            foreach(var pin in pins)
                if(Math.Abs(pin.Anchor.X)>length*.5+pin.Radius||Math.Abs(pin.Anchor.Y)>width*.5+pin.Radius||Math.Abs(pin.Anchor.Z)>height*.5+pin.Radius)
                    throw new ArgumentException("Independent fixed lead anchor must remain on/inside actual body envelope.");
            var package=new AssemblyAnalogEnvelope(old.Id,length,width,height,_bodyMaterial.Text,_leadMaterial.Text,Evidence(),pins);
            Change(PhotovoltaicEdits.Replace(_session.Current,_id,Part().Analog.Photovoltaic,package));
        }
        private void Refresh()
        {
            var part=Part();
            var model=part.Analog.Photovoltaic;
            var package=part.Analog.Package;
            _coefficients.Clear();
            foreach(var value in model.Inputs.Export())
                _coefficients.Add(new FunctionalCoefficientRow {Key=value.Name,Unit=value.Unit,Value=N(value.Typ),Meaning=PhotovoltaicModel.Rules.Single(r=>r.Key==value.Name).Meaning,Evidence=value.Provenance.Reference});
            _pins.Clear();
            foreach(var pin in package.Pins)
                _pins.Add(new PumpPinRow {Pin=pin.Id,AnchorX=N(pin.Anchor.X),AnchorY=N(pin.Anchor.Y),AnchorZ=N(pin.Anchor.Z),EndX=N(pin.End.X),EndY=N(pin.End.Y),EndZ=N(pin.End.Z),Radius=N(pin.Radius)});
            _dimensions[0].Text=N(package.Length);
            _dimensions[1].Text=N(package.Width);
            _dimensions[2].Text=N(package.Height);
            _bodyMaterial.Text=package.BodyMaterial;
            _leadMaterial.Text=package.LeadMaterial;
            _irradiance.Text=Part().Drive.At(0).ToString("G17",CultureInfo.InvariantCulture);
            _ambient.Text=N(part.Environment.Before);
            _report.Text=AssemblyAnalogEvidence.Describe(part);
            _view.SetAssembly(PhotovoltaicVisual.Create(part,null,null,true),part.Span*1.5,"Actual fixed educational package, independent from circuit law; cutaway path layout explanatory only. No internal physical motion or solved thermal/current state is invented before an accepted run.");
            _status.Text="Actual link graph revision "+_session.Revision+"; wiring/pose preserved; no run, CAD or manufacturer qualification implied.";
        }
    }
}
