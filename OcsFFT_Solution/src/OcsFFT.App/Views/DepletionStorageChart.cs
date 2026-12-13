using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DepletionStorageChart : UserControl
    {
        private readonly Canvas _canvas=new Canvas {Height=260,Background=new SolidColorBrush(Color.FromRgb(13,25,37)),ClipToBounds=true};
        private readonly ComboBox _quantity=new ComboBox {Width=170,Margin=new Thickness(4)};
        private readonly TextBox _minimum=new TextBox {Width=85,MaxLength=40,Margin=new Thickness(4)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(5)};
        private readonly TextBlock _description=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(5)};
        private readonly Button _export=new Button {Content="خروجی جدول بار",Margin=new Thickness(4),IsEnabled=false};
        private readonly List<Point> _positions=new List<Point>();
        private JunctionDepletionModel _model;
        private DepletionStorageCharacteristic _curve;
        public DepletionStorageChart()
        {
            var root=new StackPanel();
            root.Children.Add(new TextBlock
            {
                Text="واراکتور؛ ظرفیت، بار و انرژی ناحیهٔ تهی",TextWrapping=TextWrapping.Wrap,
                FlowDirection=FlowDirection.RightToLeft,Foreground=Brushes.Turquoise,FontSize=14,Margin=new Thickness(5)
            });
            var controls=new WrapPanel();
            controls.Children.Add(new TextBlock {Text="V min",Margin=new Thickness(4),VerticalAlignment=VerticalAlignment.Center});
            controls.Children.Add(_minimum);
            _quantity.Items.Add("Cdiff [F]"); _quantity.Items.Add("Q [C]"); _quantity.Items.Add("Energy [J]");
            _quantity.SelectedIndex=0; controls.Children.Add(_quantity);
            var calculate=new Button {Content="رسم تا ولتاژ صفر",Margin=new Thickness(4)};
            controls.Children.Add(calculate); controls.Children.Add(_export);
            root.Children.Add(controls); root.Children.Add(_canvas); root.Children.Add(_status); root.Children.Add(_description);
            root.Children.Add(new TextBlock
            {
                Text="این نمودار، قانون ذخیرهٔ بار است؛ نه موج اندازه‌گیری‌شدهٔ مدار. جریان گذرا از اختلاف بار دو حالت پذیرفته‌شده محاسبه می‌شود. مدل بازیابی معکوس یا عمر حامل ندارد.",
                TextWrapping=TextWrapping.Wrap,FlowDirection=FlowDirection.RightToLeft,Foreground=Brushes.Goldenrod,Margin=new Thickness(5)
            });
            Content=new ScrollViewer {Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            calculate.Click+=(s,e)=>Calculate();
            _export.Click+=(s,e)=>Export();
            _quantity.SelectionChanged+=(s,e)=>Draw();
            _minimum.TextChanged+=(s,e)=>Invalidate();
            _canvas.SizeChanged+=(s,e)=>Draw();
            _canvas.MouseLeftButtonDown+=SelectPoint;
        }
        public void SetValue(PartValue value)
        {
            _model=value?.Junction?.Depletion;
            _minimum.Text=_model?.MinimumVoltage.Typ.ToString("G9",CultureInfo.InvariantCulture)??"";
            _description.Text=_model?.Describe()??"";
            Invalidate();
        }
        private void Invalidate()
        {
            _curve=null; _positions.Clear(); _canvas.Children.Clear(); _export.IsEnabled=false;
            _status.Text=_model==null?"این قطعه قانون صریح ذخیرهٔ بار معکوس ندارد.":"بازهٔ معکوس را انتخاب کنید و رسم را بزنید.";
        }
        private void Calculate()
        {
            Invalidate();
            try
            {
                if(_model==null) throw new ArgumentException("ابتدا واراکتور دارای مدل ذخیرهٔ بار انتخاب کنید.");
                if(!double.TryParse(_minimum.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double minimum)||!double.IsFinite(minimum))
                    throw new ArgumentException("ولتاژ باید عدد متناهی با اعشار نقطه باشد.");
                _curve=DepletionStorageCharacteristic.Sample(_model,minimum);
                _description.Text=_curve.Describe();
                _export.IsEnabled=true; _status.Text="روی یک نقطه کلیک کنید تا ظرفیت، بار و انرژی همان ولتاژ نمایش داده شود.";
                Draw();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            { _status.Text=ex.Message; }
        }
        private double Value(DepletionStoragePoint point)
        {
            return _quantity.SelectedIndex==1?point.ChargeCoulombs:_quantity.SelectedIndex==2?point.FieldEnergyJoules:point.DifferentialFarads;
        }
        private void Draw()
        {
            _canvas.Children.Clear(); _positions.Clear();
            if(_curve==null) return;
            const double left=70,top=20,bottom=222;
            double right=Math.Max(left+30,(_canvas.ActualWidth>0?_canvas.ActualWidth:500)-18);
            double minimum=0,maximum=0;
            foreach(var point in _curve.Points)
            { double value=Value(point); minimum=Math.Min(minimum,value); maximum=Math.Max(maximum,value); }
            double range=maximum-minimum;
            if(!double.IsFinite(range)||range<=0) { _status.Text="مقیاس نمودار متناهی و مثبت نیست."; return; }
            var path=new Polyline {Stroke=Brushes.Turquoise,StrokeThickness=1.6};
            foreach(var point in _curve.Points)
            {
                double x=left+(point.Voltage-_curve.MinimumVoltage)/(_curve.MaximumVoltage-_curve.MinimumVoltage)*(right-left);
                double y=bottom-(Value(point)-minimum)/range*(bottom-top);
                if(!double.IsFinite(x)||!double.IsFinite(y)) { _positions.Clear(); return; }
                var position=new Point(x,y); _positions.Add(position); path.Points.Add(position);
            }
            _canvas.Children.Add(new Line {X1=left,Y1=top,X2=left,Y2=bottom,Stroke=Brushes.SlateGray});
            _canvas.Children.Add(new Line {X1=left,Y1=bottom,X2=right,Y2=bottom,Stroke=Brushes.SlateGray});
            _canvas.Children.Add(path);
            Label(N(maximum),3,top); Label(N(minimum),3,bottom-16);
            Label(N(_curve.MinimumVoltage)+" V",left,bottom+6); Label("0 V",right-25,bottom+6);
        }
        private void Label(string text,double x,double y)
        {
            var label=new TextBlock {Text=text,Foreground=Brushes.LightSteelBlue,FontSize=10};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y); _canvas.Children.Add(label);
        }
        private void SelectPoint(object sender,MouseButtonEventArgs e)
        {
            if(_curve==null||_positions.Count!=_curve.Points.Count) return;
            var click=e.GetPosition(_canvas); int selected=-1; double best=double.MaxValue;
            for(int i=0;i<_positions.Count;i++)
            {
                double dx=click.X-_positions[i].X,dy=click.Y-_positions[i].Y,distance=dx*dx+dy*dy;
                if(distance<best) { best=distance; selected=i; }
            }
            if(selected<0) return;
            var point=_curve.Points[selected];
            _status.Text="V="+N(point.Voltage)+" V · Cdiff="+N(point.DifferentialFarads)+" F · Q="+N(point.ChargeCoulombs)
                +" C · E="+N(point.FieldEnergyJoules)+" J · C/Cj0="+N(point.CapacitanceFraction);
        }
        private void Export()
        {
            if(_curve==null) return;
            var dialog=new SaveFileDialog {Filter="CSV (*.csv)|*.csv",DefaultExt=".csv",AddExtension=true,FileName="reverse-depletion-storage.csv"};
            if(dialog.ShowDialog(Window.GetWindow(this))!=true) return;
            try { File.WriteAllText(dialog.FileName,_curve.ToCsv(),new UTF8Encoding(true)); _status.Text="جدول قانون بار ذخیره شد؛ این داده‌ها اندازه‌گیری مدار نیستند."; }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException) { _status.Text=ex.Message; }
        }
        private static string N(double x) { return x.ToString("G7",CultureInfo.InvariantCulture); }
    }
}
