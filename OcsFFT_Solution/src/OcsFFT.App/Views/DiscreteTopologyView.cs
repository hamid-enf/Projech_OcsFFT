using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class DiscreteTopologyView : UserControl
    {
        private readonly Canvas _canvas=new Canvas {Width=620,Height=330,Background=new SolidColorBrush(Color.FromRgb(13,25,37))};
        private readonly TextBlock _note=new TextBlock {TextWrapping=TextWrapping.Wrap,FlowDirection=FlowDirection.RightToLeft,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(6)};
        private PartTemplate _template;
        private PartValue _value;
        public DiscreteTopologyView()
        {
            var root=new StackPanel();
            root.Children.Add(new TextBlock
            {
                Text="نقشهٔ مدار معادل همین پروفایل",FontSize=14,FontWeight=FontWeights.SemiBold,
                FlowDirection=FlowDirection.RightToLeft,Foreground=Brushes.Turquoise,Margin=new Thickness(6)
            });
            var box=new Viewbox {Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=_canvas};
            root.Children.Add(box); root.Children.Add(_note); Content=root;
            SetTemplate(null);
        }
        public void SetTemplate(PartTemplate template,PartValue value=null)
        {
            _template=template; _value=value??template?.NewValue();
            Draw();
        }
        private void Draw()
        {
            _canvas.Children.Clear();
            if(_template==null||_value?.Primary==null)
            {
                _note.Text="یک قطعه انتخاب کنید؛ نمایش شماتیک از مقادیر همان مدل ساخته می‌شود.";
                return;
            }
            const double left=30,right=590,y=70;
            Node(left,y,"A / 1"); Node(right,y,"B / 2");
            if(_template.IsDiode)
            {
                Wire(left,y,170,y);
                bool symmetric=_value.Junction?.SymmetricBreakdown==true;
                Element(170,y,270,symmetric?"symmetric clamp":"junction",symmetric?"BV="+N(_value.Junction.BreakdownVoltage.Typ)+" V":"Is="+N(_value.Primary.Typ)+" A",Brushes.Turquoise);
                Wire(270,y,360,y);
                Element(360,y,470,"Rs",N(_value.SeriesResistance?.Typ??0)+" Ω",Brushes.Goldenrod);
                Wire(470,y,right,y);
                Label(140,120,symmetric?"1 ↔ 2; no polarity":"anode → cathode",Brushes.LightSteelBlue);
                if(_value.Junction?.Depletion!=null)
                {
                    Wire(left,y,left,210); Wire(right,y,right,210);
                    Wire(left,210,240,210);
                    Element(240,210,390,"Q(V) depletion","Cj0="+N(_value.Junction.Depletion.ZeroBiasCapacitance.Typ)+" F",Brushes.LightGreen);
                    Wire(390,210,right,210);
                }
                _note.Text=_value.Junction?.Describe()??"پیوند مستقیم و مقاومت سری؛ شکل شماتیک به معنای وجود شکست معکوس، ذخیرهٔ بار، بازیابی یا ظرفیت پیوندی در این مدل نیست.";
                return;
            }
            var m=_value.Passive;
            if(m==null)
            {
                Wire(left,y,250,y);
                Element(250,y,370,_template.Symbol,N(_value.Primary.Typ)+" "+_value.Primary.Unit,Brushes.Turquoise);
                Wire(370,y,right,y);
                _note.Text="این مقدار، مدار معادل پارازیتی صریح ندارد. فقط عنصر اصلی نمایش داده شده است.";
                return;
            }
            double coreStart=360;
            if(m.Ideal)
            {
                Wire(left,y,coreStart,y);
                Element(coreStart,y,480,_template.Symbol,N(_value.Primary.Typ)+" "+_value.Primary.Unit,Brushes.Turquoise);
                Wire(480,y,right,y);
                _note.Text="مدل ایده‌آل صریح: همهٔ پارازیت‌ها غیرفعال‌اند؛ این انتخاب تأیید فیزیکی قطعه نیست.";
                return;
            }
            Wire(left,y,70,y);
            Element(70,y,180,"series R",N(m["seriesR"].Typ)+" Ω",Brushes.Goldenrod);
            Wire(180,y,210,y);
            Element(210,y,320,"series L",N(m["seriesL"].Typ)+" H",Brushes.Goldenrod);
            Wire(320,y,coreStart,y);
            Element(coreStart,y,480,_template.Symbol,N(_value.Primary.Typ)+" "+_value.Primary.Unit,Brushes.Turquoise);
            Wire(480,y,right,y);
            int branch=0;
            if(m["absorptionC"].Typ>0)
            {
                double by=150;
                Wire(coreStart,y,coreStart,by);
                Wire(right,y,right,by);
                Element(coreStart,by,450,"DA R",N(m["absorptionR"].Typ)+" Ω",Brushes.LightSalmon);
                Wire(450,by,475,by);
                Element(475,by,565,"DA C",N(m["absorptionC"].Typ)+" F",Brushes.LightSalmon);
                Wire(565,by,right,by);
                branch++;
            }
            if(m["parallelR"].Typ>0)
            {
                double start=m.LeakageAcrossPrimary?coreStart:left;
                double by=190;
                Wire(start,y,start,by);
                Wire(right,y,right,by);
                Wire(start,by,Math.Max(start+5,390),by);
                Element(Math.Max(start+5,390),by,510,"parallel R",N(m["parallelR"].Typ)+" Ω",Brushes.Plum);
                Wire(510,by,right,by);
                branch++;
            }
            if(m["parallelC"].Typ>0)
            {
                double by=270;
                Wire(left,y,left,by);
                Wire(right,y,right,by);
                Wire(left,by,250,by);
                Element(250,by,370,"parallel C",N(m["parallelC"].Typ)+" F",Brushes.LightGreen);
                Wire(370,by,right,by);
                branch++;
            }
            _note.Text="مسیر بالا: مقاومت سری، اندوکتانس سری و عنصر اصلی. شاخه‌های غیرفعال ترسیم نمی‌شوند. محل نشتی و شاخهٔ جذب دی‌الکتریک مطابق توپولوژی ذخیره‌شده است.\n"
                +"تعداد شاخه‌های پارازیتی موازی فعال: "+branch+". مقادیر ثابتِ مدار معادل، منحنی کامل وابستگی فرکانسی یا حرارتی سازنده نیستند.";
        }
        private void Element(double start,double y,double end,string name,string value,Brush color)
        {
            var box=new Rectangle {Width=end-start,Height=30,Stroke=color,StrokeThickness=1.2,Fill=new SolidColorBrush(Color.FromRgb(25,43,58))};
            Canvas.SetLeft(box,start); Canvas.SetTop(box,y-15); _canvas.Children.Add(box);
            var title=new TextBlock {Text=name,Foreground=color,FontSize=11,Width=end-start,TextAlignment=TextAlignment.Center};
            Canvas.SetLeft(title,start); Canvas.SetTop(title,y-9); _canvas.Children.Add(title);
            var detail=new TextBlock {Text=value,Foreground=Brushes.LightGray,FontSize=10,Width=end-start+20,TextAlignment=TextAlignment.Center};
            Canvas.SetLeft(detail,start-10); Canvas.SetTop(detail,y+18); _canvas.Children.Add(detail);
        }
        private void Wire(double x1,double y1,double x2,double y2)
        {
            _canvas.Children.Add(new Line {X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=Brushes.LightSlateGray,StrokeThickness=1.4});
        }
        private void Node(double x,double y,string text)
        {
            var dot=new Ellipse {Width=7,Height=7,Fill=Brushes.Turquoise};
            Canvas.SetLeft(dot,x-3.5); Canvas.SetTop(dot,y-3.5); _canvas.Children.Add(dot);
            Label(x-16,y-35,text,Brushes.LightSteelBlue);
        }
        private void Label(double x,double y,string text,Brush color)
        {
            var label=new TextBlock {Text=text,Foreground=color,FontSize=12};
            Canvas.SetLeft(label,x); Canvas.SetTop(label,y); _canvas.Children.Add(label);
        }
        private static string N(double value) { return value.ToString("G4",CultureInfo.InvariantCulture); }
    }
}
