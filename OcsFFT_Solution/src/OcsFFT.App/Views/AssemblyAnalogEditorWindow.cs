using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class AssemblyAnalogEditorWindow : Window
    {
        private readonly PhysicalAssemblyDocument _before;
        private readonly AssemblyComponent _part;
        private readonly TextBox _record=new TextBox {
            AcceptsReturn=true,AcceptsTab=true,FontFamily=new FontFamily("Consolas"),FontSize=12,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto
        };
        private readonly TextBox _position=new TextBox {Width=90,Margin=new Thickness(5)};
        private readonly TextBox _coefficient=new TextBox {Width=150,Margin=new Thickness(5)};
        private readonly TextBox _value=new TextBox {Width=100,Margin=new Thickness(5)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6)};
        private readonly TextBlock _evidence=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(8)};
        public PhysicalAssemblyDocument Result { get; private set; }
        public AssemblyAnalogEditorWindow(PhysicalAssemblyDocument document,string component)
        {
            _before=document??throw new ArgumentNullException(nameof(document));
            _part=document.Components.SingleOrDefault(p=>p.Id==component)??throw new ArgumentException("Select an actual component first.");
            if(_part.Analog==null) throw new ArgumentException("Selected construction is not an analog device.");
            Title="Independent analog construction · "+_part.Id;
            Width=1050;
            Height=760;
            MinWidth=680;
            MinHeight=480;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(8)};
            Content=root;
            var heading=new TextBlock {Text="Edit retained electrical laws and independent physical construction. Pin inventory must remain compatible with the existing explicit network. No build or runtime qualification is implied.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
            DockPanel.SetDock(heading,Dock.Top);
            root.Children.Add(heading);
            var bottom=new StackPanel();
            DockPanel.SetDock(bottom,Dock.Bottom);
            root.Children.Add(bottom);
            bottom.Children.Add(_status);
            var actions=new WrapPanel();
            bottom.Children.Add(actions);
            Button(actions,"Validate and replace selected construction",()=>Accept(AssemblyAnalogJson.Read(_record.Text)));
            Button(actions,"Reset editor to retained construction",()=>_record.Text=AssemblyAnalogJson.Write(_part.Analog));
            var edits=new WrapPanel();
            DockPanel.SetDock(edits,Dock.Top);
            root.Children.Add(edits);
            edits.Children.Add(new TextBlock {Text="Manual shaft fraction",VerticalAlignment=VerticalAlignment.Center});
            edits.Children.Add(_position);
            _position.Text=(_part.Analog.Potentiometer?.Position??.5).ToString("G17",CultureInfo.InvariantCulture);
            Button(edits,"Stage manual position",()=> {
                var edited=AssemblyAnalogEdits.SetPotPosition(StagedDocument(),_part.Id,Number(_position.Text));
                _record.Text=AssemblyAnalogJson.Write(edited.Components.Single(p=>p.Id==_part.Id).Analog);
            });
            edits.Children.Add(_coefficient);
            edits.Children.Add(_value);
            _coefficient.ToolTip="Exact existing coefficient key; package dimensions do not determine electrical coefficients";
            _value.ToolTip="Finite invariant-culture exact model assumption";
            Button(edits,"Stage exact coefficient",()=> {
                var source=new Provenance(SourceKind.UserDefined,"Explicit analog editor coefficient assumption; not manufacturer data");
                var staged=AssemblyAnalogEdits.SetModelCoefficient(StagedDocument(),_part.Id,_coefficient.Text.Trim(),Number(_value.Text),source);
                _record.Text=AssemblyAnalogJson.Write(staged.Components.Single(p=>p.Id==_part.Id).Analog);
            });
            var tabs=new TabControl();
            root.Children.Add(tabs);
            tabs.Items.Add(new TabItem {Header="Strict construction JSON",Content=_record});
            tabs.Items.Add(new TabItem {Header="Retained evidence / boundaries",Content=new ScrollViewer {Content=_evidence,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
            _record.Text=AssemblyAnalogJson.Write(_part.Analog);
            _evidence.Text=AssemblyAnalogEvidence.Describe(_part);
            _status.Text="Changing this construction invalidates prior accepted trajectories. Standalone fixture values are preserved for interchange but are never inserted into the network.";
        }
        private PhysicalAssemblyDocument StagedDocument()
        {
            return AssemblyAnalogEdits.Replace(_before,_part.Id,AssemblyAnalogJson.Read(_record.Text));
        }
        private void Accept(AssemblyAnalogConstruction construction)
        {
            var candidate=AssemblyAnalogEdits.Replace(_before,_part.Id,construction);
            new AssemblyUnknownLayout(candidate);
            Result=candidate;
            DialogResult=true;
        }
        private void Button(Panel parent,string caption,Action action)
        {
            var button=new Button {Content=caption,Padding=new Thickness(7,4,7,4),Margin=new Thickness(4)};
            button.Click+=(s,e)=> {
                try { action(); }
                catch(Exception ex) { _status.Text="Construction refused: "+ex.Message; }
            };
            parent.Children.Add(button);
        }
        private static double Number(string text)
        {
            if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("A finite invariant-culture number is required.");
            return value;
        }
    }
}
