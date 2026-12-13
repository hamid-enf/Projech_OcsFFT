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
    internal sealed class MaterialStorageChart : UserControl
    {
        private readonly Canvas _canvas=new Canvas {Height=245,ClipToBounds=true,Background=new SolidColorBrush(Color.FromRgb(13,25,37))};
        private readonly TextBox _minimum=new TextBox {Width=70,Margin=new Thickness(3),MaxLength=40};
        private readonly TextBox _maximum=new TextBox {Width=70,Margin=new Thickness(3),MaxLength=40};
        private readonly TextBox _ambient=new TextBox {Width=65,Margin=new Thickness(3),MaxLength=40,Text="25"};
        private readonly ComboBox _quantity=new ComboBox {Width=155,Margin=new Thickness(3)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(5)};
        private readonly TextBlock _contract=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(5)};
        private readonly Button _save=new Button {Content="خروجی جدول ماده",Margin=new Thickness(3),IsEnabled=false};
        private PartValue _value;
        private MaterialStorageCharacteristic _curve;
        public MaterialStorageChart()
        {
            var root=new StackPanel();
            root.Children.Add(new TextBlock
            {
                Text="بایاس خازن و اشباع سلف؛ قانون واقعی مدل انتخاب‌شده",FlowDirection=FlowDirection.RightToLeft,
                TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Turquoise,FontSize=14,Margin=new Thickness(5)
            });
            var inputs=new WrapPanel();
            Input(inputs,"min",_minimum); Input(inputs,"max",_maximum); Input(inputs,"degC",_ambient);
            _quantity.Items.Add("Differential C/L"); _quantity.Items.Add("Stored Q / flux"); _quantity.Items.Add("Field energy");
            _quantity.SelectedIndex=0; inputs.Children.Add(_quantity);
            var calculate=new Button {Content="رسم قانون ماده",Margin=new Thickness(3)};
            inputs.Children.Add(calculate); inputs.Children.Add(_save);
            root.Children.Add(inputs); root.Children.Add(_canvas); root.Children.Add(_status); root.Children.Add(_contract);
            Content=new ScrollViewer {Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            calculate.Click+=(s,e)=>Calculate(); _save.Click+=(s,e)=>Save();
            _minimum.TextChanged+=(s,e)=>Invalidate(); _maximum.TextChanged+=(s,e)=>Invalidate(); _ambient.TextChanged+=(s,e)=>Invalidate();
            _quantity.SelectionChanged+=(s,e)=>Draw(); _canvas.SizeChanged+=(s,e)=>Draw();
        }
        private static void Input(Panel parent,string label,UIElement input)
        {
            parent.Children.Add(new TextBlock {Text=label,Margin=new Thickness(3),VerticalAlignment=VerticalAlignment.Center});
            parent.Children.Add(input);
        }
        public void SetValue(PartValue value)
        {
            _value=value;
            var law=value?.Passive?.NonlinearStorage;
            bool cap=value?.Primary?.Unit=="F";
            double extent=law==null?(cap?5:1):Math.Min(law.MaximumAbsoluteState.Typ,law.Knee.Typ*3);
            _minimum.Text=(-extent).ToString("G9",CultureInfo.InvariantCulture);
            _maximum.Text=extent.ToString("G9",CultureInfo.InvariantCulture);
            _contract.Text=""; Invalidate();
        }
        private void Invalidate()
        {
            _curve=null; _canvas.Children.Clear(); _save.IsEnabled=false;
            _status.Text=(_value?.Primary?.Unit=="F"||_value?.Primary?.Unit=="H")?"بازهٔ ولتاژ خازن یا جریان سلف و دمای محیط را وارد کنید.":"این نمودار به مدل صریح خازن یا سلف نیاز دارد.";
        }
        private static double Number(TextBox box)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double x)||!double.IsFinite(x))
                throw new ArgumentException("ورودی باید متناهی باشد؛ جداکنندهٔ اعشار نقطه است.");
            return x;
        }
        private void Calculate()
        {
            Invalidate();
            try
            {
                _curve=MaterialStorageCharacteristic.Sample(_value,Number(_minimum),Number(_maximum),Number(_ambient));
                _contract.Text=_curve.Describe(); _save.IsEnabled=true;
                _status.Text="فیروزه‌ای: قانون فعلی؛ زرد در نمودار انرژی: مرجع خطی با همان مقدار اسمی. هیچ‌کدام موج حل‌شدهٔ مدار نیستند.";
                Draw();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException) { _status.Text=ex.Message; }
        }
        private double Value(MaterialStoragePoint p)
        { return _quantity.SelectedIndex==1?p.StoredChargeOrFlux:_quantity.SelectedIndex==2?p.StoredEnergyJoules:p.DifferentialValue; }
        private void Draw()
        {
            _canvas.Children.Clear(); if(_curve==null) return;
            const double left=75,top=20,bottom=210;
            double right=Math.Max(left+30,(_canvas.ActualWidth>0?_canvas.ActualWidth:500)-15);
            double minimum=0,maximum=0;
            foreach(var p in _curve.Points)
            {
                minimum=Math.Min(minimum,Value(p)); maximum=Math.Max(maximum,Value(p));
                if(_quantity.SelectedIndex==2) maximum=Math.Max(maximum,p.IdealReferenceEnergyJoules);
            }
            double range=maximum-minimum;
            if(!double.IsFinite(range)||range<=0) { _status.Text="مقیاس نمودار معتبر نیست."; return; }
            var path=new Polyline {Stroke=Brushes.Turquoise,StrokeThickness=1.7};
            var reference=new Polyline {Stroke=Brushes.Goldenrod,StrokeThickness=1,StrokeDashArray=new DoubleCollection {4,3}};
            foreach(var p in _curve.Points)
            {
                double x=left+(p.State-_curve.MinimumState)/(_curve.MaximumState-_curve.MinimumState)*(right-left);
                double y=bottom-(Value(p)-minimum)/range*(bottom-top);
                if(!double.IsFinite(x)||!double.IsFinite(y)) return;
                path.Points.Add(new Point(x,y));
                if(_quantity.SelectedIndex==2) reference.Points.Add(new Point(x,bottom-(p.IdealReferenceEnergyJoules-minimum)/range*(bottom-top)));
            }
            _canvas.Children.Add(new Line {X1=left,Y1=top,X2=left,Y2=bottom,Stroke=Brushes.SlateGray});
            _canvas.Children.Add(new Line {X1=left,Y1=bottom,X2=right,Y2=bottom,Stroke=Brushes.SlateGray});
            if(reference.Points.Count>0) _canvas.Children.Add(reference);
            _canvas.Children.Add(path);
            Label(N(maximum),2,top); Label(N(minimum),2,bottom-14);
            Label(N(_curve.MinimumState)+" "+_curve.StateUnit,left,bottom+6);
            Label(N(_curve.MaximumState)+" "+_curve.StateUnit,right-65,bottom+6);
        }
        private void Label(string text,double x,double y)
        {
            var label=new TextBlock {Text=text,FontSize=10,Foreground=Brushes.LightSteelBlue};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y); _canvas.Children.Add(label);
        }
        private void Save()
        {
            if(_curve==null) return;
            var dialog=new SaveFileDialog {Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="passive-material-storage.csv"};
            if(dialog.ShowDialog(Window.GetWindow(this))!=true) return;
            try { File.WriteAllText(dialog.FileName,_curve.ToCsv(),new UTF8Encoding(true)); _status.Text="جدول قانون ذخیرهٔ ماده ذخیره شد."; }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException) { _status.Text=ex.Message; }
        }
        private static string N(double x) { return x.ToString("G7",CultureInfo.InvariantCulture); }
    }
}
