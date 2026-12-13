using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscreteImpedanceChart : UserControl
    {
        private readonly Canvas _canvas=new Canvas {Height=240,MinWidth=240,ClipToBounds=true,Background=new SolidColorBrush(Color.FromRgb(13,25,37))};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(4)};
        private readonly TextBox _minimum=new TextBox {Text="1",Width=85,Margin=new Thickness(3),MaxLength=32};
        private readonly TextBox _maximum=new TextBox {Text="1000000",Width=85,Margin=new Thickness(3),MaxLength=32};
        private readonly List<DiscreteImpedancePoint> _points=new List<DiscreteImpedancePoint>();
        private readonly List<Point> _positions=new List<Point>();
        private readonly List<int> _indices=new List<int>();
        private PartValue _value;
        private double _low,_high;
        public DiscreteImpedanceChart()
        {
            var root=new StackPanel();
            root.Children.Add(new TextBlock {Text="پیش‌نمایش مدار معادل؛ نه منحنی اندازه‌گیری‌شده",Foreground=Brushes.Turquoise,FlowDirection=FlowDirection.RightToLeft,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4)});
            var inputs=new WrapPanel();
            inputs.Children.Add(new TextBlock {Text="Hz: ",VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.LightGray});
            inputs.Children.Add(_minimum); inputs.Children.Add(_maximum);
            var calculate=new Button {Content="رسم امپدانس",Margin=new Thickness(4)};
            inputs.Children.Add(calculate); root.Children.Add(inputs);
            root.Children.Add(_canvas); root.Children.Add(_status); Content=root;
            calculate.Click+=(s,e)=>Calculate();
            _canvas.SizeChanged+=(s,e)=>Draw();
            _canvas.MouseLeftButtonDown+=OnSelectPoint;
            _minimum.TextChanged+=(s,e)=>InvalidatePoints();
            _maximum.TextChanged+=(s,e)=>InvalidatePoints();
            SetValue(null);
        }
        public void SetValue(PartValue value)
        {
            _value=value;
            InvalidatePoints();
            _status.Text=value?.Passive==null?"برای این پیوند، پیش‌نمایش خطی امپدانس فعال نیست.":"بازهٔ فرکانس را مشخص کنید و رسم را بزنید. این داده‌ها وارد حل مدار یا انیمیشن نمی‌شوند.";
        }
        private void InvalidatePoints()
        {
            _points.Clear(); _positions.Clear(); _indices.Clear(); _canvas.Children.Clear();
            _status.Text="بازه یا مدل تغییر کرد؛ نمودار قبلی حذف شد.";
        }
        private void Calculate()
        {
            InvalidatePoints();
            try
            {
                if(_value?.Passive==null) throw new ArgumentException("یک مدل صریح خازن، سلف یا مقاومت انتخاب کنید.");
                if(!double.TryParse(_minimum.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double low)
                    ||!double.TryParse(_maximum.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double high)
                    ||!double.IsFinite(low)||!double.IsFinite(high)||low<=0||high<=low||high>1e9)
                    throw new ArgumentException("بازه باید مثبت و صعودی باشد؛ سقف عددی یک گیگاهرتز، تأیید پهنای‌باند قطعه نیست.");
                _low=low; _high=high;
                var staged=new List<DiscreteImpedancePoint>();
                for(int index=0;index<65;index++)
                {
                    double frequency=index==0?low:index==64?high:Math.Exp(Math.Log(low)+(Math.Log(high)-Math.Log(low))*index/64);
                    staged.Add(DiscreteImpedancePreview.AtFrequency(_value,frequency));
                }
                _points.AddRange(staged);
                _status.Text="۶۵ نقطه از مدار معادل اسمی؛ روی یک نقطه کلیک کنید. بدون درون‌یابی، بایاس یا محاسبهٔ حرارتی.";
                Draw();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { _status.Text=ex.Message; }
        }
        private void Draw()
        {
            _canvas.Children.Clear(); _positions.Clear(); _indices.Clear();
            if(_points.Count==0) return;
            double width=_canvas.ActualWidth>0?_canvas.ActualWidth:500;
            const double left=66,top=22,bottom=200;
            double right=Math.Max(left+40,width-20);
            var finite=new List<double>();
            foreach(var point in _points)
                if(point.MagnitudeOhms.HasValue&&point.MagnitudeOhms.Value>0) finite.Add(Math.Log10(point.MagnitudeOhms.Value));
            if(finite.Count==0)
            {
                Label(left,80,"تمام نقاط باز یا اتصال کوتاه دقیق هستند؛ لگاریتم دامنه تعریف ندارد.",Brushes.Goldenrod);
                return;
            }
            double min=finite[0],max=finite[0];
            foreach(double value in finite) { min=Math.Min(min,value); max=Math.Max(max,value); }
            if(max-min<.1) { min-=.5; max+=.5; }
            double margin=(max-min)*.08; min-=margin; max+=margin;
            for(int tick=0;tick<=4;tick++)
            {
                double y=bottom-(bottom-top)*tick/4;
                Line(left,y,right,y,Brushes.DarkSlateGray,.6);
                double magnitude=Math.Pow(10,min+(max-min)*tick/4);
                Label(2,y-7,magnitude.ToString("G3",CultureInfo.InvariantCulture),Brushes.LightSlateGray);
                double x=left+(right-left)*tick/4;
                Line(x,top,x,bottom,Brushes.DarkSlateGray,.6);
                double frequency=Math.Exp(Math.Log(_low)+(Math.Log(_high)-Math.Log(_low))*tick/4);
                Label(x-14,bottom+5,frequency.ToString("G3",CultureInfo.InvariantCulture),Brushes.LightSlateGray);
            }
            Label(4,2,"|Z| Ω",Brushes.LightSteelBlue);
            Label(right-20,bottom+22,"Hz",Brushes.LightSteelBlue);
            for(int index=0;index<_points.Count;index++)
            {
                var point=_points[index];
                if(!point.MagnitudeOhms.HasValue||point.MagnitudeOhms.Value<=0) continue;
                double x=left+(right-left)*(Math.Log(point.FrequencyHz)-Math.Log(_low))/(Math.Log(_high)-Math.Log(_low));
                double y=bottom-(bottom-top)*(Math.Log10(point.MagnitudeOhms.Value)-min)/(max-min);
                var dot=new Ellipse {Width=4,Height=4,Fill=Brushes.Turquoise,IsHitTestVisible=false};
                Canvas.SetLeft(dot,x-2); Canvas.SetTop(dot,y-2); _canvas.Children.Add(dot);
                _positions.Add(new Point(x,y)); _indices.Add(index);
            }
        }
        private void OnSelectPoint(object sender,MouseButtonEventArgs e)
        {
            Point cursor=e.GetPosition(_canvas);
            double best=100; int selected=-1;
            for(int index=0;index<_positions.Count;index++)
            {
                double dx=_positions[index].X-cursor.X,dy=_positions[index].Y-cursor.Y;
                double distance=dx*dx+dy*dy;
                if(distance<best) { best=distance; selected=index; }
            }
            if(selected<0) return;
            var point=_points[_indices[selected]];
            _status.Text="f = "+N(point.FrequencyHz)+" Hz   |Z| = "+N(point.MagnitudeOhms.Value)+" Ω   Re = "+N(point.Ohms.Value.Real)
                +" Ω   Im = "+N(point.Ohms.Value.Imaginary)+" Ω   phase = "+(point.PhaseDegrees.HasValue?N(point.PhaseDegrees.Value):"undefined")+"°";
        }
        private void Line(double x1,double y1,double x2,double y2,Brush brush,double thickness)
        {
            _canvas.Children.Add(new System.Windows.Shapes.Line {X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness,IsHitTestVisible=false});
        }
        private void Label(double x,double y,string text,Brush brush)
        {
            var label=new TextBlock {Text=text,Foreground=brush,FontSize=10,IsHitTestVisible=false,MaxWidth=Math.Max(100,_canvas.ActualWidth-80),TextWrapping=TextWrapping.Wrap};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y); _canvas.Children.Add(label);
        }
        private static string N(double value) { return value.ToString("G7",CultureInfo.InvariantCulture); }
    }
}
