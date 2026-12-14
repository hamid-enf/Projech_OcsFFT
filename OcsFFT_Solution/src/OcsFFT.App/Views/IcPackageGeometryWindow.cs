using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.App.Lab;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class IcPackageGeometryWindow : Window
    {
        private readonly IcLibrary _library;
        private readonly IcCatalogEntry _part;
        private readonly ComboBox _pinout=new ComboBox {Margin=new Thickness(4),DisplayMemberPath="OrderingCode"};
        private readonly ComboBox _pin=new ComboBox {Margin=new Thickness(4),DisplayMemberPath="Number"};
        private readonly CheckBox _body=new CheckBox {Content="Show independent body envelope",IsChecked=true,Margin=new Thickness(4)};
        private readonly ComponentAssemblyViewport _preview=new ComponentAssemblyViewport();
        private readonly TextBox _report=new TextBox {IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(4)};
        public IcPackageGeometryWindow(IcLibrary library,string partId)
        {
            _library=library??throw new ArgumentNullException(nameof(library));
            _part=library.Parts.SingleOrDefault(p=>p.Id==partId)??throw new ArgumentException("Actual retained IC identity required.");
            var pinouts=_part.PinoutIds.Select(id=>library.Pinouts.Single(p=>p.Id==id)).ToArray();
            if(pinouts.Length==0) throw new ArgumentException("No retained package-specific numbered geometry/pinout exists for this candidate. A guessed DIP/TO-220 body is not displayed as manufacturer geometry.");
            Title="Independent physical package / exact pin functions — "+_part.PartNumber;
            Width=1060;
            Height=720;
            MinWidth=800;
            MinHeight=500;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var settings=new DockPanel {Width=330};
            DockPanel.SetDock(settings,Dock.Right);
            root.Children.Add(settings);
            var choices=new StackPanel();
            choices.Children.Add(new TextBlock {Text="Actual orderable package-specific pinout",Margin=new Thickness(4),FontWeight=FontWeights.SemiBold});
            choices.Children.Add(_pinout);
            choices.Children.Add(new TextBlock {Text="Select actual numbered lead/pad",Margin=new Thickness(4)});
            choices.Children.Add(_pin);
            choices.Children.Add(_body);
            DockPanel.SetDock(choices,Dock.Top);
            settings.Children.Add(choices);
            settings.Children.Add(_report);
            root.Children.Add(_preview);
            _pinout.SelectionChanged+=(s,e)=> {
                if(_pinout.SelectedItem is IcPinout p)
                {
                    _pin.ItemsSource=p.Pins;
                    _pin.SelectedIndex=0;
                }
                Refresh();
            };
            _pin.SelectionChanged+=(s,e)=>Refresh();
            _body.Checked+=(s,e)=>Refresh();
            _body.Unchecked+=(s,e)=>Refresh();
            _pinout.ItemsSource=pinouts;
            _pinout.SelectedIndex=0;
        }
        private void Refresh()
        {
            if(!(_pinout.SelectedItem is IcPinout pinout)) return;
            var package=_library.Packages.Single(p=>p.Id==pinout.GeometryId);
            var selected=_pin.SelectedItem as IcPinFunction;
            var group=new Model3DGroup();
            double l=package.Length.NominalMetres,w=package.Width.NominalMetres,h=package.Height.NominalMetres;
            var dark=PotentiometerVisual.Material(Color.FromRgb(42,49,61));
            var silver=PotentiometerVisual.Material(Color.FromRgb(171,184,197));
            var gold=PotentiometerVisual.Material(Color.FromRgb(234,180,64));
            var first=PotentiometerVisual.Material(Color.FromRgb(86,174,204));
            if(_body.IsChecked==true) PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,0,0,l,w,h),dark);
            foreach(var pin in package.Pins)
            {
                var material=pin.Number==selected?.Number?gold:pin.Number==package.PinOneNumber?first:silver;
                double length=Math.Sqrt(Math.Pow(pin.EndX-pin.X,2)+Math.Pow(pin.EndY-pin.Y,2)+Math.Pow(pin.EndZ-pin.Z,2));
                var lead=new Model3DGroup();
                if(length<1e-12) PotentiometerVisual.Add(lead,PotentiometerVisual.Box(pin.X,pin.Y,pin.Z,pin.Width.NominalMetres,pin.Width.NominalMetres,pin.Thickness.NominalMetres),material);
                else
                {
                    PotentiometerVisual.Add(lead,PotentiometerVisual.Box(0,0,0,pin.Width.NominalMetres,pin.Thickness.NominalMetres,length),material);
                    var direction=new Vector3D(pin.EndX-pin.X,pin.EndY-pin.Y,pin.EndZ-pin.Z);
                    direction.Normalize();
                    var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
                    var transform=new Transform3DGroup();
                    if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
                    else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
                    transform.Children.Add(new TranslateTransform3D((pin.X+pin.EndX)*.5,(pin.Y+pin.EndY)*.5,(pin.Z+pin.EndZ)*.5));
                    lead.Transform=transform;
                }
                group.Children.Add(lead);
            }
            double span=Math.Max(l,Math.Max(w,h));
            foreach(var pin in package.Pins) span=Math.Max(span,2*Math.Max(Math.Abs(pin.EndX),Math.Max(Math.Abs(pin.EndY),Math.Abs(pin.EndZ))));
            _preview.SetAssembly(group,span*1.2,"Retained nominal dimension envelope and exact numbered anchor/end coordinates. Straight lead segments are a visualization, not imported STEP/chamfer/bend geometry. Selected pin is gold; pin one cyan. No circuit state or die internals inferred.");
            string N(double value) => value.ToString("G10",CultureInfo.InvariantCulture);
            _report.Text=_part.PartNumber+" / "+pinout.OrderingCode+"\n"+
                "Geometry identity: "+package.Id+"\nPackage code/style: "+package.ManufacturerPackageCode+" / "+package.Style+"\n"+
                "Geometry / pinout evidence: "+package.State+" / "+pinout.State+"\n"+
                "Nominal L/W/H: "+N(l)+" / "+N(w)+" / "+N(h)+" m\n"+
                "Pin one: "+package.PinOneNumber+"\nOriginal orientation: "+package.Orientation+"\n"+
                "Material: "+package.Material+"\nCAD source reference: "+(package.CadUrl??"Unknown; no manufacturer CAD retained")+"\n"+
                "Physical dimensions/pins are independent of electrical models; shared geometry does not share thresholds, supply limits, propagation delay or power behavior.\n";
            if(selected!=null) _report.Text+="\nSelected numbered pin: "+selected.Number+" / "+selected.Name+"\nFunction: "+selected.Function+"\nModel terminal: "+(selected.ModelTerminal??"none")+"\nNo-connect: "+selected.NoConnect;
        }
    }
}
