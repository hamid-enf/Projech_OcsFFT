using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App
{
    internal static class BenchInstrumentUiTests
    {
        internal static void Run()
        {
            if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA) { CheckEditors(); return; }
            Exception failure=null;
            var thread=new Thread(()=> { try { CheckEditors(); } catch(Exception ex) { failure=ex; } });
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
            if(failure!=null) throw new InvalidOperationException("Instrument UI source/slider regression failed.",failure);
        }
        private static void CheckPackagePreviews()
        {
            foreach(string id in new[]{"capacitor.ceramic.x7r","capacitor.electrolytic.generic","inductor.wirewound"})
            {
                var canvas=new Canvas();
                var part=Enf.OcsFFT.Core.Lab.Domain.PartLibrary.Find(new Enf.OcsFFT.Core.Lab.Domain.ComponentDefinitionId(id));
                Enf.OcsFFT.App.Views.CircuitLabWindow.DrawPassivePackagePreview(canvas,part);
                bool body=false,polarity=false;
                foreach(UIElement child in canvas.Children)
                {
                    var shape=child as System.Windows.Shapes.Shape;
                    // Preview is fit-to-panel, not a fixed 8000 px/metre.
                    // Require a positive finite silhouette at one uniform scale.
                    if(shape!=null&&double.IsFinite(shape.Width)&&double.IsFinite(shape.Height)
                        &&shape.Width>0&&shape.Height>0
                        &&Math.Abs(shape.Width/shape.Height-part.Footprint.BodyLengthM/part.Footprint.BodyHeightM)<1e-8
                        &&Canvas.GetLeft(shape)>=0&&Canvas.GetTop(shape)>=0
                        &&Canvas.GetLeft(shape)+shape.Width<=500&&Canvas.GetTop(shape)+shape.Height<=145) body=true;
                    var label=child as TextBlock;
                    if(label!=null&&label.Text.Contains("pin 1 (+)")&&label.Text.Contains("pin 2 (−)")) polarity=true;
                }
                SelfTestHost.Check(body&&(id!="capacitor.electrolytic.generic"||polarity),
                    "package preview: authoritative side-view dimensions and electrolytic polarity: "+id);
            }
        }
        private static void CheckEditors()
        {
            CheckPackagePreviews();
            var editor=new InstrumentValueEditor {Minimum=.001,Maximum=1000,IsLogarithmic=true,Text="1"};
            var slider=(Slider)editor.Children[0]; var entry=(TextBox)editor.Children[1];
            int edited=0; editor.ValueEdited+=(s,e)=>edited++;
            editor.Text="2.5";
            SelfTestHost.Check(entry.Text=="2.5"&&edited==0,"instrument editor: programmatic readback does not masquerade as a user knob edit");
            slider.Value=.5;
            SelfTestHost.Check(Math.Abs(double.Parse(editor.Text,System.Globalization.CultureInfo.InvariantCulture)-1)<1e-8&&edited==1,
                "instrument editor: logarithmic midpoint maps to geometric mean and reports a user edit");
            entry.Text="unfinished";
            SelfTestHost.Check(editor.Text=="unfinished","instrument editor: incomplete typed input is preserved for validation, never silently clamped");
            editor.AllowZero=true; slider.Value=0;
            SelfTestHost.Check(editor.Text=="0","instrument editor: explicit zero notch is available on a logarithmic control");
            var signed=new InstrumentValueEditor {Minimum=-1000,Maximum=1000,IsSymmetricLogarithmic=true,Text="0"};
            var signedSlider=(Slider)signed.Children[0];
            SelfTestHost.Check(Math.Abs(signedSlider.Value-.5)<1e-12,"instrument editor: bipolar logarithmic position retains an exact zero midpoint");
            signedSlider.Value=.6;
            double positive=double.Parse(signed.Text,System.Globalization.CultureInfo.InvariantCulture);
            signedSlider.Value=.4;
            double negative=double.Parse(signed.Text,System.Globalization.CultureInfo.InvariantCulture);
            SelfTestHost.Check(positive>0&&positive<1&&Math.Abs(positive+negative)<1e-8,
                "instrument editor: bipolar offset has fine near-zero resolution and symmetric negative travel");
            var integer=new InstrumentValueEditor {Minimum=0,Maximum=4294967295,IsInteger=true,Text="1"};
            ((Slider)integer.Children[0]).Value=1;
            SelfTestHost.Check(uint.TryParse(integer.Text,out uint seed)&&seed==uint.MaxValue,
                "instrument editor: seed endpoints use exact integer notation, not scientific notation");
            var resources=new ResourceDictionary {Source=new Uri("/Enf.OcsFFT.App;component/Themes/BenchInstruments.xaml",UriKind.Relative)};
            foreach(string key in new[]{"BenchButton","BenchEntry","BenchCombo","BenchTab","BenchTabs","BenchSlider","BenchCheck","BenchExpander","BenchPanel"})
                SelfTestHost.Check(resources.Contains(key)&&resources[key] is Style,"instrument palette: shared dark control style exists: "+key);
            var button=new Button {Style=(Style)resources["BenchButton"],Content="Run"};
            var combo=new ComboBox {Style=(Style)resources["BenchCombo"]}; combo.Items.Add("Roll"); combo.SelectedIndex=0;
            var tabs=new TabControl {Style=(Style)resources["BenchTabs"]}; tabs.Items.Add(new TabItem {Header="Channel",Style=(Style)resources["BenchTab"],Content=new TextBlock {Text="Settings"}});
            var expander=new Expander {Style=(Style)resources["BenchExpander"],Header="Model limits",Content=new TextBlock {Text="Shared common"}};
            button.ApplyTemplate(); combo.ApplyTemplate(); tabs.ApplyTemplate(); expander.ApplyTemplate();
            SelfTestHost.Check(System.Windows.Media.VisualTreeHelper.GetChildrenCount(button)>0&&System.Windows.Media.VisualTreeHelper.GetChildrenCount(combo)>0
                &&System.Windows.Media.VisualTreeHelper.GetChildrenCount(tabs)>0&&System.Windows.Media.VisualTreeHelper.GetChildrenCount(expander)>0,
                "instrument palette: button, combo, tab and expander templates instantiate without opening a workbench window");
        }
    }
}
