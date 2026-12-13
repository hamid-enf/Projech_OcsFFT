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
    internal sealed class DiscreteJunctionChart : UserControl
    {
        private readonly Canvas _canvas=new Canvas {Height=260,ClipToBounds=true,Background=new SolidColorBrush(Color.FromRgb(13,25,37))};
        private readonly TextBox _minimum=new TextBox {Text="0",Width=65,MaxLength=32,Margin=new Thickness(3)};
        private readonly TextBox _maximum=new TextBox {Text="1",Width=65,MaxLength=32,Margin=new Thickness(3)};
        private readonly TextBox _temperature=new TextBox {Text="300",Width=65,MaxLength=32,Margin=new Thickness(3)};
        private readonly TextBlock _status=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(5)};
        private readonly Button _export=new Button {Content="خروجی نقاط",IsEnabled=false,Margin=new Thickness(3)};
        private readonly List<Point> _positions=new List<Point>();
        private DiscreteJunctionPreview _preview;
        private PartTemplate _template;
        private PartValue _value;
        public DiscreteJunctionChart()
        {
            var root=new StackPanel();
            root.Children.Add(new TextBlock
            {
                Text="منحنی جریان–ولتاژ مدل پیوند فعلی",Foreground=Brushes.Turquoise,FontSize=14,
                FontWeight=FontWeights.SemiBold,FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(5)
            });
            var inputs=new WrapPanel();
            Input(inputs,"V min",_minimum);
            Input(inputs,"V max",_maximum);
            Input(inputs,"K",_temperature);
            var calculate=new Button {Content="رسم پیوند",Margin=new Thickness(3)};
            inputs.Children.Add(calculate); inputs.Children.Add(_export);
            var ledger=new Button {Content="تراز توان الکتریکی",Margin=new Thickness(3)};
            inputs.Children.Add(ledger);
            ledger.Click+=(s,e)=>ShowPowerLedger();
            root.Children.Add(inputs); root.Children.Add(_canvas); root.Children.Add(_status);
            root.Children.Add(new TextBlock
            {
                Text="نقاط زرد: ادامهٔ خطیِ محدودشدهٔ قانون عددی؛ نه منحنی واقعی سازنده.\nشکست معکوس فقط با مدل صریح آن فعال است؛ بازیابی، ظرفیت پیوندی و طیف نور از این نمودار به دست نمی‌آیند.",
                Foreground=Brushes.Goldenrod,TextWrapping=TextWrapping.Wrap,FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(5)
            });
            Content=root;
            calculate.Click+=(s,e)=>Calculate();
            _export.Click+=(s,e)=>Export();
            _canvas.SizeChanged+=(s,e)=>Draw();
            _canvas.MouseLeftButtonDown+=SelectPoint;
            _minimum.TextChanged+=(s,e)=>Invalidate();
            _maximum.TextChanged+=(s,e)=>Invalidate();
            _temperature.TextChanged+=(s,e)=>Invalidate();
        }
        private static void Input(Panel parent,string label,UIElement input)
        {
            parent.Children.Add(new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3)});
            parent.Children.Add(input);
        }
        public void SetTemplate(PartTemplate template,PartValue value=null)
        {
            _template=template;
            _value=value??template?.NewValue();
            var extension=_value?.Junction;
            _minimum.Text=(extension?.Depletion!=null?extension.MinimumVoltage.Typ:extension?.HasBreakdown==true?Math.Max(extension.MinimumVoltage.Typ,-extension.BreakdownVoltage.Typ*1.2):0).ToString("G9",CultureInfo.InvariantCulture);
            _maximum.Text=extension?.Depletion!=null?"0":template?.Definition.Value.StartsWith("led.",StringComparison.Ordinal)==true?"2.5":"1";
            Invalidate();
        }
        private void Invalidate()
        {
            _preview=null; _positions.Clear(); _canvas.Children.Clear(); _export.IsEnabled=false;
            _status.Text=_template?.IsDiode==true?"بازه و دمای صریح را تنظیم کنید و رسم را بزنید.":"این نمودار مخصوص مدل دیود یا دیود نورانی است.";
        }
        private static double Number(TextBox box)
        {
            if(!double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)||!double.IsFinite(value))
                throw new ArgumentException("ورودی‌ها باید عدد متناهی با جداکنندهٔ اعشاری نقطه باشند.");
            return value;
        }
        private void Calculate()
        {
            Invalidate();
            try
            {
                var preview=DiscreteJunctionPreview.Sample(_template,_value,Number(_minimum),Number(_maximum),Number(_temperature));
                _preview=preview;
                _status.Text="نقاط نمونه‌برداری‌شده: "+preview.Points.Count+"؛ ادامهٔ خطی: "+preview.ContinuationPointCount+". روی نقطه کلیک کنید؛ نتیجهٔ مدار نیست.";
                _export.IsEnabled=true; Draw();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _status.Text=ex.Message;
            }
        }
        private void ShowPowerLedger()
        {
            try
            {
                if(_template?.IsDiode!=true) throw new ArgumentException("ابتدا یک دیود انتخاب کنید.");
                var sweep=JunctionOperatingSweep.Create(_value,Number(_minimum),Number(_maximum),Number(_temperature));
                var report=new TextBox
                {
                    Text=sweep.Describe(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(10),
                    FontFamily=new FontFamily("Consolas"),FlowDirection=FlowDirection.LeftToRight
                };
                var root=new DockPanel();
                var actions=new WrapPanel {Margin=new Thickness(7)};
                var save=new Button {Content="ذخیرهٔ جدول توان",Margin=new Thickness(4)};
                var close=new Button {Content="بستن",Margin=new Thickness(4),IsCancel=true};
                actions.Children.Add(save); actions.Children.Add(close);
                DockPanel.SetDock(actions,Dock.Bottom); root.Children.Add(actions); root.Children.Add(report);
                var window=new Window
                {
                    Title="تراز توان مدل پیوند؛ نه محاسبهٔ دمای قطعه",Owner=Window.GetWindow(this),
                    Width=760,Height=570,MinWidth=500,MinHeight=350,Content=root,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner
                };
                close.Click+=(s,e)=>window.Close();
                save.Click+=(s,e)=>SavePowerLedger(window,sweep);
                window.ShowDialog();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException||ex is OverflowException)
            {
                _status.Text=ex.Message;
            }
        }
        private void SavePowerLedger(Window owner,JunctionOperatingSweep sweep)
        {
            var dialog=new SaveFileDialog
            {
                Title="ذخیرهٔ نمونه‌های توان الکتریکی",Filter="CSV table (*.csv)|*.csv",
                FileName="junction-electrical-power.csv",AddExtension=true,DefaultExt=".csv"
            };
            if(dialog.ShowDialog(owner)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,sweep.ToCsv(),new UTF8Encoding(true));
                _status.Text="جدول توان الکتریکی ذخیره شد؛ این جدول برآورد گرمایش یا تأیید توان نامی نیست.";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
            {
                _status.Text="ذخیرهٔ جدول انجام نشد: "+ex.Message;
            }
        }
        private void Draw()
        {
            _canvas.Children.Clear(); _positions.Clear();
            if(_preview==null) return;
            double width=_canvas.ActualWidth>0?_canvas.ActualWidth:500;
            const double left=70,top=24,bottom=218;
            double right=Math.Max(left+40,width-20);
            double min=0,max=0;
            foreach(var point in _preview.Points) { min=Math.Min(min,point.CurrentAmps); max=Math.Max(max,point.CurrentAmps); }
            if(min==max) { min-=1e-12; max+=1e-12; }
            double range=max-min;
            if(!double.IsFinite(range)||range<=0) { _status.Text="مقیاس نمودار متناهی نیست؛ نمودار پنهان شد."; return; }
            min-=range*.04; max+=range*.04;
            for(int index=0;index<=4;index++)
            {
                double y=bottom-(bottom-top)*index/4;
                _canvas.Children.Add(new Line {X1=left,Y1=y,X2=right,Y2=y,Stroke=Brushes.DarkSlateGray,StrokeThickness=.6});
                Label(2,y-7,((min+(max-min)*index/4)*1000).ToString("G3",CultureInfo.InvariantCulture),Brushes.LightSlateGray);
                double x=left+(right-left)*index/4;
                double voltage=_preview.MinimumVoltage+(_preview.MaximumVoltage-_preview.MinimumVoltage)*index/4;
                Label(x-10,bottom+4,voltage.ToString("G3",CultureInfo.InvariantCulture),Brushes.LightSlateGray);
            }
            Label(4,3,"I / mA",Brushes.LightSteelBlue);
            Label(right-20,bottom+20,"V",Brushes.LightSteelBlue);
            foreach(var point in _preview.Points)
            {
                double x=left+(right-left)*(point.TerminalVoltage-_preview.MinimumVoltage)/(_preview.MaximumVoltage-_preview.MinimumVoltage);
                double y=bottom-(bottom-top)*(point.CurrentAmps-min)/(max-min);
                var position=new Point(x,y); _positions.Add(position);
                var dot=new Ellipse {Width=4,Height=4,Fill=(point.UsesLinearContinuation||point.UsesBreakdownContinuation)?Brushes.Goldenrod:Brushes.Turquoise,IsHitTestVisible=false};
                Canvas.SetLeft(dot,x-2); Canvas.SetTop(dot,y-2); _canvas.Children.Add(dot);
            }
        }
        private void Label(double x,double y,string text,Brush color)
        {
            var block=new TextBlock {Text=text,Foreground=color,FontSize=10,IsHitTestVisible=false};
            Canvas.SetLeft(block,x); Canvas.SetTop(block,y); _canvas.Children.Add(block);
        }
        private void SelectPoint(object sender,MouseButtonEventArgs e)
        {
            if(_preview==null) return;
            var cursor=e.GetPosition(_canvas); int selected=-1; double best=100;
            for(int index=0;index<_positions.Count;index++)
            {
                double dx=cursor.X-_positions[index].X,dy=cursor.Y-_positions[index].Y;
                double distance=dx*dx+dy*dy;
                if(distance<best) { best=distance; selected=index; }
            }
            if(selected<0) return;
            var point=_preview.Points[selected];
            _status.Text="V terminal = "+N(point.TerminalVoltage)+" V; V junction = "+N(point.JunctionVoltage)+" V; I = "+N(point.CurrentAmps)
                +" A; dI/dV = "+N(point.DifferentialConductance)+" S; "+(point.UsesLinearContinuation||point.UsesBreakdownContinuation?"NUMERIC CONTINUATION":"explicit junction law");
        }
        private void Export()
        {
            if(_preview==null) return;
            var dialog=new SaveFileDialog {Title="Export implemented junction-law points",Filter="CSV (*.csv)|*.csv",FileName="junction-model-preview.csv"};
            var owner=Window.GetWindow(this);
            if(dialog.ShowDialog(owner)!=true) return;
            try
            {
                File.WriteAllText(dialog.FileName,_preview.Csv(),new UTF8Encoding(false));
                _status.Text="نقاط قانون مدل صادر شدند؛ این خروجی، اندازه‌گیری یا نتیجهٔ پذیرفته‌شدهٔ مدار نیست.";
            }
            catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException)
            {
                _status.Text=ex.Message;
            }
        }
        private static string N(double value) { return value.ToString("G8",CultureInfo.InvariantCulture); }
    }
}
