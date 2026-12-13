using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class JunctionExtensionWindow : Window
    {
        private readonly Dictionary<string,TextBox> _fields=new Dictionary<string,TextBox>(StringComparer.Ordinal);
        private readonly PartValue _value;
        private readonly JunctionExtension _original;
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
        private readonly CheckBox _optical=new CheckBox {Content="Calculate photocurrent from explicit incident W and responsivity A/W",Margin=new Thickness(5)};
        private readonly CheckBox _symmetric=new CheckBox {Content="Symmetric two-terminal clamp (PN forward law inactive)",Margin=new Thickness(5)};
        public JunctionExtension ConfiguredExtension { get; private set; }
        public JunctionExtensionWindow(PartValue value)
        {
            _value=value??throw new ArgumentNullException(nameof(value));
            if(value.Primary==null||value.Source==null) throw new ArgumentException("Select a configured junction first.");
            _original=value.Junction??JunctionExtension.Educational(0,0,0,0,-5,5,"Owner-enabled explicit conduction extension; no manufacturer calibration");
            Title="Junction breakdown / optical DC drive · explicit supported law";
            Width=720; Height=790; MinWidth=580; MinHeight=540;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var root=new DockPanel {Margin=new Thickness(14)};
            var bottom=new StackPanel();
            var actions=new WrapPanel();
            var apply=new Button {Content="Apply explicit conduction model",Margin=new Thickness(5)};
            actions.Children.Add(apply);
            actions.Children.Add(new Button {Content="Cancel",IsCancel=true,Margin=new Thickness(5)});
            bottom.Children.Add(actions); bottom.Children.Add(_status);
            DockPanel.SetDock(bottom,Dock.Bottom); root.Children.Add(bottom);
            var form=new StackPanel();
            form.Children.Add(new TextBlock
            {
                Text="A reverse soft-knee or imposed photocurrent changes actual circuit conduction and its Jacobian. It does not add recovery, stored charge, optical spectra, thermal feedback or manufacturer ratings. Model limits are explicit, not device safety limits.",
                TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,0,5,12)
            });
            _symmetric.IsChecked=_original.SymmetricBreakdown;
            form.Children.Add(_symmetric);
            Add(form,"BV","Breakdown knee [V]; 0 disables",_original.BreakdownVoltage.Typ);
            Add(form,"IBV","Current scale at reverse knee [A]",_original.BreakdownCurrent.Typ);
            Add(form,"VbrSlope","Exponential reverse-knee scale [V]",_original.BreakdownSlope.Typ);
            Add(form,"BVtemp","Breakdown voltage temperature coefficient [V/K]",_original.BreakdownTemperatureCoefficient.Typ);
            Add(form,"Iphoto","Imposed cathode-to-anode photocurrent [A]",_original.Photocurrent.Typ);
            form.Children.Add(_optical);
            Add(form,"watts","Incident optical power [W]; used only when checked",0);
            Add(form,"responsivity","Explicit responsivity [A/W]; no wavelength calibration inferred",0);
            Add(form,"Vmin","Minimum supported terminal voltage [V]",_original.MinimumVoltage.Typ);
            Add(form,"Vmax","Maximum supported terminal voltage [V]",_original.MaximumVoltage.Typ);
            if(_original.Pin!=null)
            {
                form.Children.Add(new TextBlock {Text="Independent PIN intrinsic-region population; no hidden Rs",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
                foreach(var parameter in _original.Pin.Parameters) Add(form,parameter.Name,parameter.Name+" ["+parameter.Unit+"]",parameter.Typ);
                form.Children.Add(new TextBlock {Text=_original.Pin.Describe(),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            }
            if(_original.Diffusion!=null)
            {
                form.Children.Add(new TextBlock {Text="Explicit PN injection charge; zero internal Rs required",Margin=new Thickness(5)});
                foreach(var parameter in _original.Diffusion.Parameters) Add(form,parameter.Name,parameter.Name+" ["+parameter.Unit+"]",parameter.Typ);
                form.Children.Add(new TextBlock {Text=_original.Diffusion.Describe(),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            }
            if(_original.Depletion!=null)
            {
                form.Children.Add(new TextBlock {Text="Explicit reverse depletion storage — internal Rs must stay zero",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,12,5,4)});
                foreach(var parameter in _original.Depletion.Parameters)
                    Add(form,parameter.Name,parameter.Name+" ["+parameter.Unit+"]",parameter.Typ);
                form.Children.Add(new TextBlock {Text=_original.Depletion.Describe(),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
            }
            form.Children.Add(new TextBlock {Text="All three breakdown coefficients must be positive or all zero. Initial charge and physics time are invalidated when this model changes.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,10,5,4)});
            root.Children.Add(new ScrollViewer {Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            Content=root;
            apply.Click+=(s,e)=>Apply();
        }
        private void Add(Panel parent,string name,string label,double value)
        {
            parent.Children.Add(new TextBlock {Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5,6,5,3)});
            var box=new TextBox {Text=value.ToString("G17",CultureInfo.InvariantCulture),MaxLength=50,Margin=new Thickness(5,0,5,5)};
            parent.Children.Add(box); _fields.Add(name,box);
        }
        private double Number(string name)
        {
            if(!double.TryParse(_fields[name].Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("Enter finite invariant numeric "+name+" in its displayed SI unit.");
            return value;
        }
        private ParameterSpec Parameter(ParameterSpec original)
        {
            double value=Number(original.Name);
            if(value==original.Typ) return original;
            return ParameterSpec.Exact(original.Name,original.Unit,value,new Provenance(SourceKind.UserDefined,"Explicit junction conduction editor; not manufacturer-calibrated"));
        }
        private void Apply()
        {
            try
            {
                JunctionDepletionModel depletion=_original.Depletion;
                if(depletion!=null) depletion=new JunctionDepletionModel(Parameter(depletion.ZeroBiasCapacitance),Parameter(depletion.JunctionPotential),
                    Parameter(depletion.Grading),Parameter(depletion.MinimumVoltage),Parameter(depletion.MaximumFrequency));
                JunctionDiffusionModel diffusion=_original.Diffusion;
                if(diffusion!=null) diffusion=new JunctionDiffusionModel(Parameter(diffusion.TransitTime),Parameter(diffusion.BaseCapacitance),
                    Parameter(diffusion.MinimumVoltage),Parameter(diffusion.MaximumVoltage),Parameter(diffusion.MaximumFrequency));
                PinCarrierModel pin=_original.Pin;
                if(pin!=null)
                {
                    var parameters=new List<ParameterSpec>();
                    foreach(var p in pin.Parameters) parameters.Add(Parameter(p));
                    pin=PinCarrierModel.FromParameters(parameters);
                }
                var result=new JunctionExtension(Parameter(_original.BreakdownVoltage),Parameter(_original.BreakdownCurrent),Parameter(_original.BreakdownSlope),
                    Parameter(_original.BreakdownTemperatureCoefficient),Parameter(_original.Photocurrent),Parameter(_original.MinimumVoltage),Parameter(_original.MaximumVoltage),_original.Basis,_symmetric.IsChecked==true,depletion,_original.Rgb,diffusion,pin,_original.Illumination);
                if(_optical.IsChecked==true)
                {
                    double watts=Number("watts"),responsivity=Number("responsivity");
                    result=result.WithOpticalDrive(watts,responsivity,new Provenance(SourceKind.UserDefined,
                        "Optical DC drive from explicit "+watts.ToString("G17",CultureInfo.InvariantCulture)+" W × "+responsivity.ToString("G17",CultureInfo.InvariantCulture)+" A/W; no spectral calibration"));
                }
                // Check a finite representative point before accepting values.
                var model=new DiodeModel(_value.Primary,_value.Source,_value.SeriesResistance,300,extension:result);
                double derivative=0;
                double current=pin==null?model.Current(0,out derivative):new PinCarrierLaw(pin,model).Accepted(0,0).TerminalAmps;
                if(!double.IsFinite(current)||!double.IsFinite(derivative)) throw new ArgumentException("Nonfinite zero-terminal law.");
                ConfiguredExtension=result; DialogResult=true;
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _status.Text="Conduction model rejected: "+ex.Message;
            }
        }
    }
}
