using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Parts;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscretePartPickerWindow : Window
    {
        private readonly ComboBox _family=new ComboBox {Margin=new Thickness(0,4,0,8)};
        private readonly TextBox _query=new TextBox {MaxLength=200,Margin=new Thickness(0,4,0,8)};
        private readonly ListBox _models=new ListBox {DisplayMemberPath="TechnologyName"};
        private readonly DiscretePartDetailsView _description=new DiscretePartDetailsView();
        private readonly Canvas _preview=new Canvas {Height=210,MinWidth=440,Background=new SolidColorBrush(Color.FromRgb(16,28,40))};
        private readonly Button _choose=new Button {Content="Use this supported model · continue to placement",IsEnabled=false,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
        public PartTemplate SelectedTemplate { get; private set; }
        public DiscreteSourceDefinition SelectedSourceDefinition { get; private set; }

        public DiscretePartPickerWindow(PartTemplate initial,DiscreteSourceShelf shelf=null)
        {
            var initialFamily=DiscretePartSelection.FamilyOf(initial);
            Title="Discrete library · family → technology/model → placement";
            Width=1120;
            Height=800;
            MinWidth=900;
            MinHeight=600;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new Grid {Margin=new Thickness(12)};
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var heading=new TextBlock
            {
                Text="Resistor / Capacitor / Inductor / Diode / LED. Choose a family, then one supported physical technology. GENERIC entries have no manufacturer ordering code. Accurate manufacturer-qualified part models require separately reviewed source and supported physics; a similar shape is not equivalence.",
                TextWrapping=TextWrapping.Wrap,
                Margin=new Thickness(4,4,4,12)
            };
            root.Children.Add(heading);
            var body=new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(300)});
            body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var left=new Grid {Margin=new Thickness(0,0,12,0)};
            left.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            left.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            left.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            foreach(DiscreteFamily family in Enum.GetValues(typeof(DiscreteFamily))) _family.Items.Add(family);
            _family.SelectedItem=initialFamily;
            left.Children.Add(_family);
            _query.ToolTip="Filter technology, project definition or generic package. Text search does not authenticate a manufacturer part number.";
            Grid.SetRow(_query,1);
            left.Children.Add(_query);
            Grid.SetRow(_models,2);
            left.Children.Add(_models);
            body.Children.Add(left);
            var right=new Grid();
            right.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            right.RowDefinitions.Add(new RowDefinition {Height=new GridLength(1,GridUnitType.Star)});
            right.Children.Add(_preview);
            Grid.SetRow(_description,1);
            var tabs=new TabControl();
            tabs.Items.Add(new TabItem {Header="مشخصات و مدل",Content=_description});
            var topology=new DiscreteTopologyView();
            tabs.Items.Add(new TabItem {Header="مدار معادل",Content=topology});
            var curve=new DiscreteImpedanceChart();
            var junction=new DiscreteJunctionChart();
            var depletion=new DepletionStorageChart();
            var material=new MaterialStorageChart();
            var biased=new DiscreteBiasedImpedanceView();
            tabs.Items.Add(new TabItem {Header="منحنی پیوند",Content=junction});
            tabs.Items.Add(new TabItem {Header="بار و ظرفیت معکوس",Content=depletion});
            tabs.Items.Add(new TabItem {Header="بایاس و اشباع ماده",Content=material});
            tabs.Items.Add(new TabItem {Header="امپدانس با بایاس صریح",Content=biased});
            var comparison=new DiscreteFamilyComparisonView();
            tabs.Items.Add(new TabItem {Header="مقایسهٔ خانواده",Content=comparison});
            tabs.Items.Add(new TabItem {Header="نمودار امپدانس",Content=curve});
            _models.SelectionChanged+=(s,e)=>
            {
                var selected=_models.SelectedItem as PartTemplate;
                curve.SetValue(selected?.NewValue());
                comparison.SetTemplate(selected);
                junction.SetTemplate(selected);
                depletion.SetValue(selected?.NewValue());
                material.SetValue(selected?.NewValue());
                biased.SetTemplate(selected);
                topology.SetTemplate(selected);
            };
            Grid.SetRow(tabs,1);
            right.Children.Add(tabs);
            Grid.SetColumn(right,1);
            body.Children.Add(right);
            Grid.SetRow(body,1);
            root.Children.Add(body);
            var footer=new StackPanel();
            var actions=new WrapPanel();
            var cancel=new Button {Content="Cancel · leave circuit unchanged",IsCancel=true,Margin=new Thickness(4)};
            var previewFrequency=new TextBox {Text="1000",Width=95,MaxLength=50,Margin=new Thickness(4),ToolTip="Explicit impedance-preview frequency in Hz; not circuit/source frequency"};
            var impedance=new Button {Content="Preview declared R/C/L impedance [Hz]",Margin=new Thickness(4)};
            impedance.Click+=(s,e)=>
            {
                try
                {
                    var template=_models.SelectedItem as PartTemplate;
                    if(!double.TryParse(previewFrequency.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double frequency))
                        throw new ArgumentException("Enter finite invariant preview frequency in Hz.");
                    string text=DiscreteImpedancePreview.Describe(template,frequency);
                    var inspection=new Window {Owner=this,Title="Declared-equivalent impedance · not measured data",Width=850,Height=650};
                    inspection.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                    inspection.Content=new TextBox {Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(12)};
                    inspection.ShowDialog();
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
                {
                    _status.Text="Impedance preview refused: "+ex.Message;
                }
            };
            actions.Children.Add(previewFrequency);
            actions.Children.Add(impedance);
            if(shelf!=null)
            {
                var exact=new Button {Content="Exact-number source shelf · import / place",Margin=new Thickness(4)};
                exact.Click+=(s,e)=>
                {
                    var selectedFamily=_family.SelectedItem is DiscreteFamily f?f:initialFamily;
                    var window=new DiscreteSourceShelfWindow(shelf,selectedFamily) {Owner=this};
                    window.SetResourceReference(FrameworkElement.StyleProperty,"WindowStyle");
                    if(window.ShowDialog()!=true||window.SelectedDefinition==null) return;
                    SelectedSourceDefinition=window.SelectedDefinition;
                    SelectedTemplate=PartLibrary.Find(new ComponentDefinitionId(SelectedSourceDefinition.BaseDefinition));
                    DialogResult=true;
                };
                actions.Children.Add(exact);
            }
            actions.Children.Add(_choose);
            actions.Children.Add(cancel);
            footer.Children.Add(actions);
            footer.Children.Add(_status);
            Grid.SetRow(footer,2);
            root.Children.Add(footer);
            Content=root;
            _family.SelectionChanged+=(s,e)=>Refresh(null);
            _query.TextChanged+=(s,e)=>Refresh(null);
            _models.SelectionChanged+=(s,e)=>ShowModel();
            _preview.SizeChanged+=(s,e)=>DrawPreview(_models.SelectedItem as PartTemplate);
            _choose.Click+=(s,e)=>
            {
                var template=_models.SelectedItem as PartTemplate;
                if(template==null) return;
                SelectedTemplate=template;
                DialogResult=true;
            };
            Refresh(initial);
        }

        private void Refresh(PartTemplate keep)
        {
            _models.ItemsSource=null;
            SelectedTemplate=null;
            if(!(_family.SelectedItem is DiscreteFamily family)) return;
            var models=DiscretePartSelection.Models(family,_query.Text);
            _models.ItemsSource=models;
            if(keep!=null)
            {
                foreach(var model in models)
                {
                    if(model.Definition==keep.Definition)
                    {
                        _models.SelectedItem=model;
                        break;
                    }
                }
            }
            // Changing family/filter deliberately does not pick a substitute.
            // The owner must explicitly select the physical model.
            ShowModel();
            _status.Text=models.Count+" supported generic models in "+family+". No ordering-code match or calibrated manufacturer model is inferred by search.";
        }

        private void ShowModel()
        {
            var template=_models.SelectedItem as PartTemplate;
            _choose.IsEnabled=template!=null;
            _description.Show(template==null?null:DiscretePartCard.Create(template));
            DrawPreview(template);
        }

        private void DrawPreview(PartTemplate template)
        {
            _preview.Children.Clear();
            if(template==null) return;
            var f=template.Footprint;
            bool symmetric=template.NewValue().Junction?.SymmetricBreakdown==true;
            double available=_preview.ActualWidth;
            if(!double.IsFinite(available)||available<440) available=650;
            double scale=Math.Min(16000,Math.Min((available-130)/Math.Max(f.PinPitchM,f.BodyLengthM),115/f.BodyHeightM));
            double cx=available*.5,cy=85;
            double w=f.BodyLengthM*scale,h=f.BodyHeightM*scale,pitch=f.PinPitchM*scale;
            bool axial=f.AxialLeads;
            if(axial)
                PreviewLine(cx-pitch/2,cy,cx+pitch/2,cy,Brushes.Silver,Math.Max(1,f.LeadDiameterM*scale));
            else
            {
                for(int i=0;i<template.Pins.Count;i++)
                {
                    double x=cx+((double)i/(template.Pins.Count-1)-.5)*pitch;
                    PreviewLine(x,cy,x,155,Brushes.Silver,Math.Max(1,f.LeadDiameterM*scale));
                }
            }
            var profile=DiscreteLibraryProfiles.Find(template.Definition.Value);
            bool rounded=f.Style==FootprintStyle.RadialDisc||f.Style==FootprintStyle.RadialBead||f.Style==FootprintStyle.Toroid||f.Style==FootprintStyle.LedRadial||f.Style==FootprintStyle.RgbLedRadial;
            Shape body=rounded?(Shape)new Ellipse():new Rectangle {RadiusX=f.Style==FootprintStyle.Axial?6:2,RadiusY=f.Style==FootprintStyle.Axial?6:2};
            body.Width=w;
            body.Height=h;
            body.Fill=PreviewColour(template,profile);
            body.Stroke=Brushes.LightGray;
            body.StrokeThickness=1;
            Canvas.SetLeft(body,cx-w/2);
            Canvas.SetTop(body,cy-h/2);
            _preview.Children.Add(body);
            if(f.Style==FootprintStyle.Toroid)
            {
                var hole=new Ellipse {Width=w*.3,Height=h*.3,Fill=_preview.Background,Stroke=Brushes.Black};
                Canvas.SetLeft(hole,cx-w*.15);
                Canvas.SetTop(hole,cy-h*.15);
                _preview.Children.Add(hole);
            }
            if(template.IsDiode&&!symmetric&&f.Style==FootprintStyle.Axial)
                PreviewLine(cx+w*.28,cy-h*.45,cx+w*.28,cy+h*.45,Brushes.LightGray,Math.Max(2,w*.06));
            if(profile?.Polarized==true&&!template.IsDiode)
                PreviewLabel(cx-w*.35,cy-h*.35,"+",Brushes.Black);
            if(template.Pins.Count>2)
            {
                for(int i=0;i<template.Pins.Count;i++) PreviewLabel(cx+((double)i/(template.Pins.Count-1)-.5)*pitch-12,164,
                    MagneticAssemblyModel.IsDefinition(template.Definition.Value)?(i/2+1)+(i%2==0?"•":"−"):new[]{"R","COM","G","B"}[i],Brushes.Gainsboro);
            }
            else
            {
            PreviewLabel(cx-pitch/2-14,164,template.IsDiode&&!symmetric?"1 A":profile?.Polarized==true?"1 +":"1",Brushes.Gainsboro);
            PreviewLabel(cx+pitch/2-12,164,template.IsDiode&&!symmetric?"2 K":profile?.Polarized==true?"2 −":"2",Brushes.Gainsboro);
            }
            PreviewLabel(10,190,"Generic illustration · declared body "+Mm(f.BodyLengthM)+" × "+Mm(f.BodyWidthM)+" × "+Mm(f.BodyHeightM)+" mm; pitch "+Mm(f.PinPitchM)+" mm",Brushes.LightSteelBlue);
        }
        private static Brush PreviewColour(PartTemplate template,DiscreteLibraryProfile profile)
        {
            if(profile?.BodyFinish=="green") return Brushes.ForestGreen;
            if(profile?.BodyFinish=="amber") return Brushes.DarkOrange;
            if(profile?.BodyFinish=="glass") return Brushes.Sienna;
            if(profile?.BodyFinish=="cement") return Brushes.Beige;
            if(profile?.BodyFinish=="tantalum") return Brushes.Goldenrod;
            if(template.IsDiode) return template.Definition.Value.StartsWith("led.",StringComparison.Ordinal)?Brushes.Firebrick:Brushes.DarkSlateGray;
            if(template.Kind==Enf.OcsFFT.Core.Lab.Solver.ElementKind.Inductor) return Brushes.DarkOliveGreen;
            if(template.Kind==Enf.OcsFFT.Core.Lab.Solver.ElementKind.Capacitor) return Brushes.SteelBlue;
            return Brushes.Tan;
        }
        private void PreviewLine(double x1,double y1,double x2,double y2,Brush brush,double thickness)
        {
            _preview.Children.Add(new Line {X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness,IsHitTestVisible=false});
        }
        private void PreviewLabel(double x,double y,string text,Brush brush)
        {
            var label=new TextBlock {Text=text,Foreground=brush,FontSize=11,IsHitTestVisible=false};
            Canvas.SetLeft(label,x);
            Canvas.SetTop(label,y);
            _preview.Children.Add(label);
        }
        private static string Mm(double value)
        {
            return (value*1000).ToString("G5",CultureInfo.InvariantCulture);
        }
    }
}
