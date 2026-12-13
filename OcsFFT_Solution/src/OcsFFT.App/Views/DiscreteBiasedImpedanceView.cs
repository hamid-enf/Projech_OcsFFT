using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscreteBiasedImpedanceView : UserControl
    {
        private readonly TextBox _bias=new TextBox {Width=85,Margin=new Thickness(3),MaxLength=40,Text="0"};
        private readonly TextBox _ambient=new TextBox {Width=65,Margin=new Thickness(3),MaxLength=40,Text="25"};
        private readonly TextBox _start=new TextBox {Width=85,Margin=new Thickness(3),MaxLength=40,Text="10"};
        private readonly TextBox _end=new TextBox {Width=85,Margin=new Thickness(3),MaxLength=40,Text="1000000"};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(5)};
        private readonly TextBlock _biasLabel=new TextBlock {Margin=new Thickness(5),Foreground=Brushes.Turquoise,TextWrapping=TextWrapping.Wrap};
        private readonly Canvas _canvas=new Canvas {Height=250,Background=new SolidColorBrush(Color.FromRgb(13,25,37)),ClipToBounds=true};
        private readonly Button _export=new Button {Content="ذخیرهٔ امپدانس بایاس‌شده",IsEnabled=false,Margin=new Thickness(3)};
        private DiscreteBiasedImpedance _sweep;
        private PartTemplate _template;
        private PartValue _value;
        public DiscreteBiasedImpedanceView()
        {
            var root=new StackPanel(); root.Children.Add(_biasLabel);
            var inputs=new WrapPanel();
            Input(inputs,"Bias",_bias); Input(inputs,"degC",_ambient); Input(inputs,"Hz min",_start); Input(inputs,"Hz max",_end);
            var calculate=new Button {Content="محاسبهٔ شرطی",Margin=new Thickness(3)};
            inputs.Children.Add(calculate); inputs.Children.Add(_export);
            root.Children.Add(inputs); root.Children.Add(_canvas); root.Children.Add(_status);
            root.Children.Add(new TextBlock
            {
                Text="بایاس را شما تحمیل می‌کنید؛ اتصال منبع بایاس و نقطهٔ کار مدار در این پیش‌نمایش حل نمی‌شوند. محور افقی فرکانس لگاریتمی است. نتیجهٔ مدار واقعی را از تحلیل متناوبِ دارای نقطهٔ کار بگیرید.",
                FlowDirection=FlowDirection.RightToLeft,Foreground=Brushes.Goldenrod,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)
            });
            Content=new ScrollViewer {Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            calculate.Click+=(s,e)=>Calculate(); _export.Click+=(s,e)=>Export();
            foreach(var box in new[]{_bias,_ambient,_start,_end}) box.TextChanged+=(s,e)=>Invalidate();
            _canvas.SizeChanged+=(s,e)=>Draw();
        }
        private static void Input(Panel parent,string label,UIElement box)
        {
            parent.Children.Add(new TextBlock {Text=label,Margin=new Thickness(3),VerticalAlignment=VerticalAlignment.Center}); parent.Children.Add(box);
        }
        public void SetTemplate(PartTemplate template,PartValue value=null)
        {
            _template=template; _value=value??template?.NewValue();
            _bias.Text=_value?.Junction?.Depletion!=null?"-2":"0";
            _biasLabel.Text=template?.IsDiode==true?"بایاس: ولتاژ تحمیلی آند نسبت به کاتد؛ برای کلمپ متقارن، ولتاژ پایهٔ اول نسبت به دوم":
                _value?.Passive?.Kind==ElementKind.Capacitor?"بایاس: ولتاژ داخلی عنصر ذخیره‌ساز خازن، نه الزاماً ولتاژ پایانه‌ها":
                _value?.Passive?.Kind==ElementKind.Inductor?"بایاس: جریان داخلی سلف، برحسب آمپر":"مقاومت: بایاس ذخیره‌ساز ندارد؛ صفر وارد کنید.";
            Invalidate();
        }
        private void Invalidate()
        {
            _sweep=null; _export.IsEnabled=false; _canvas.Children.Clear();
            _status.Text="بازه، دما و بایاس صریح را تنظیم کنید. هیچ نتیجهٔ قبلی پس از ویرایش معتبر نمایش داده نمی‌شود.";
        }
        private static double Number(TextBox box)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("ورودی باید عدد متناهی با جداکنندهٔ اعشار نقطه باشد.");
            return value;
        }
        private void Calculate()
        {
            Invalidate();
            try
            {
                _sweep=DiscreteBiasedImpedance.Sweep(_template,_value,Number(_bias),Number(_ambient),Number(_start),Number(_end));
                _status.Text=_sweep.Describe(); _export.IsEnabled=true; Draw();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException) { _status.Text=ex.Message; }
        }
        private void Draw()
        {
            _canvas.Children.Clear(); if(_sweep==null) return;
            double minimum=double.PositiveInfinity,maximum=double.NegativeInfinity;
            foreach(var p in _sweep.Points) if(p.MagnitudeOhms.HasValue&&p.MagnitudeOhms.Value>0)
            { double log=Math.Log10(p.MagnitudeOhms.Value); minimum=Math.Min(minimum,log); maximum=Math.Max(maximum,log); }
            if(!double.IsFinite(minimum)||!double.IsFinite(maximum)) return;
            if(maximum==minimum) { minimum-=.5; maximum+=.5; }
            const double left=75,top=20,bottom=212;
            double right=Math.Max(left+30,(_canvas.ActualWidth>0?_canvas.ActualWidth:500)-18);
            double logFirst=Math.Log(_sweep.Points[0].FrequencyHz),logLast=Math.Log(_sweep.Points[_sweep.Points.Count-1].FrequencyHz);
            Polyline line=null;
            foreach(var p in _sweep.Points)
            {
                if(!p.MagnitudeOhms.HasValue||p.MagnitudeOhms.Value<=0) { line=null; continue; }
                if(line==null) { line=new Polyline {Stroke=Brushes.Turquoise,StrokeThickness=1.6}; _canvas.Children.Add(line); }
                double x=left+(Math.Log(p.FrequencyHz)-logFirst)/(logLast-logFirst)*(right-left);
                double y=bottom-(Math.Log10(p.MagnitudeOhms.Value)-minimum)/(maximum-minimum)*(bottom-top);
                line.Points.Add(new Point(x,y));
            }
            _canvas.Children.Add(new Line {X1=left,Y1=top,X2=left,Y2=bottom,Stroke=Brushes.SlateGray});
            _canvas.Children.Add(new Line {X1=left,Y1=bottom,X2=right,Y2=bottom,Stroke=Brushes.SlateGray});
            Label("log10 |Z/ohm|",left+5,0); Label(maximum.ToString("G5",CultureInfo.InvariantCulture),2,top);
            Label(minimum.ToString("G5",CultureInfo.InvariantCulture),2,bottom-15);
            Label(_start.Text+" Hz",left,bottom+6); Label(_end.Text+" Hz",right-80,bottom+6);
        }
        private void Label(string text,double x,double y)
        {
            var label=new TextBlock {Text=text,Foreground=Brushes.LightSteelBlue,FontSize=10};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y); _canvas.Children.Add(label);
        }
        private void Export()
        {
            if(_sweep==null) return;
            var dialog=new SaveFileDialog {Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="conditional-biased-impedance.csv"};
            if(dialog.ShowDialog(Window.GetWindow(this))!=true) return;
            try { File.WriteAllText(dialog.FileName,_sweep.ToCsv(),new UTF8Encoding(true)); _status.Text="جدول شرطی ذخیره شد؛ این داده‌ها نتیجهٔ حل مدار نیستند."; }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException) { _status.Text=ex.Message; }
        }
    }
}
