using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class PeripheralStatePanel : FrameworkElement
    {
        private PhysicalAssemblyRun _run;
        private string _id;
        private int _index;
        private int _address=-1;
        private Rect _memoryArea;
        private static readonly Brush BackgroundBrush=new SolidColorBrush(Color.FromRgb(19,27,39));
        private static readonly Brush Accent=new SolidColorBrush(Color.FromRgb(83,204,156));
        public PeripheralStatePanel()
        {
            MinHeight=320;
            ClipToBounds=true;
            MouseMove+=(sender,args)=>
            {
                var point=args.GetPosition(this);
                int address=-1;
                if(_memoryArea.Contains(point)&&_memoryArea.Width>0&&_memoryArea.Height>0)
                {
                    int col=Math.Clamp((int)(16*(point.X-_memoryArea.Left)/_memoryArea.Width),0,15);
                    int row=Math.Clamp((int)(16*(point.Y-_memoryArea.Top)/_memoryArea.Height),0,15);
                    address=row*16+col;
                }
                if(address!=_address)
                {
                    _address=address;
                    InvalidateVisual();
                }
            };
            MouseLeave+=(sender,args)=> {_address=-1;InvalidateVisual();};
        }
        public void Set(PhysicalAssemblyRun run,string id,int index)
        {
            if(run==null||index<0||index>=run.Samples.Count) throw new ArgumentException("Existing actual endpoint required.");
            _run=run;
            _id=id;
            _index=index;
            _address=-1;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(BackgroundBrush,null,new Rect(RenderSize));
            _memoryArea=Rect.Empty;
            if(_run==null||ActualWidth<350||ActualHeight<250) return;
            var part=_run.Document.Components.Single(p=>p.Id==_id);
            var model=part.Analog.GeneralIc;
            if(!PeripheralIcDefinition.IsPeripheral(model.Function))
            {
                Text(drawing,"Select an explicit ADC / DAC / SPI SRAM / PWM / bridge function.",16,20,Brushes.LightGray);
                return;
            }
            var state=new PeripheralIcSnapshot(_run,_id,_index);
            Text(drawing,model.Function+" / "+_id+" / actual accepted "+N(state.Seconds)+" s",16,14,Brushes.White);
            Text(drawing,"Committed logical state, not microscopic die imaging or preceding-interval output.",16,36,Brushes.LightSlateGray);
            if(model.Function==GeneralIcFunction.SpiSram256)
                Memory(drawing,state);
            else
                Words(drawing,state,model);
        }
        private void Memory(DrawingContext drawing,PeripheralIcSnapshot state)
        {
            double side=Math.Min(ActualWidth-100,ActualHeight-170);
            if(side<80) return;
            _memoryArea=new Rect(48,78,side,side);
            double cell=side/16;
            for(int row=0;row<16;row++)
                for(int col=0;col<16;col++)
                {
                    int address=row*16+col;
                    byte value=state.MemoryBytes[address];
                    double f=value/255.0;
                    var brush=new SolidColorBrush(Color.FromRgb((byte)(47+145*f),(byte)(83+112*f),(byte)(137-46*f)));
                    var rect=new Rect(_memoryArea.Left+col*cell+1,_memoryArea.Top+row*cell+1,Math.Max(1,cell-2),Math.Max(1,cell-2));
                    drawing.DrawRectangle(brush,null,rect);
                    if(cell>=25) Text(drawing,value.ToString("X2",CultureInfo.InvariantCulture),rect.Left+2,rect.Top+2,Brushes.White,Math.Min(12,cell*.4));
                    if(address==_address||state.SpiSelected&&address==state.SpiAddress)
                        drawing.DrawRectangle(null,new Pen(address==_address?Brushes.White:Brushes.Orange,2),rect);
                }
            for(int index=0;index<16;index++)
            {
                Text(drawing,index.ToString("X1",CultureInfo.InvariantCulture),_memoryArea.Left+(index+.2)*cell,58,Brushes.LightSlateGray);
                Text(drawing,index.ToString("X1",CultureInfo.InvariantCulture),20,_memoryArea.Top+(index+.2)*cell,Brushes.LightSlateGray);
            }
            double bottom=_memoryArea.Bottom+12;
            Text(drawing,"Rows = address high nibble; columns = low nibble; color = byte / 255.",16,bottom,Brushes.LightGray);
            Text(drawing,"Selected="+state.SpiSelected+"   WEL="+state.SpiWriteEnabled+"   opcode=0x"+state.SpiOpcode.ToString("X2",CultureInfo.InvariantCulture)+"   staged="+state.SpiStagedBytes,16,bottom+22,Accent);
            if(_address>=0)
            {
                byte value=state.MemoryBytes[_address];
                Text(drawing,"Address 0x"+_address.ToString("X2",CultureInfo.InvariantCulture)+" = "+value+" = "+Convert.ToString(value,2).PadLeft(8,'0')+" binary",16,bottom+44,Brushes.White);
            }
        }
        private void Words(DrawingContext drawing,PeripheralIcSnapshot state,GeneralIcModel model)
        {
            double width=Math.Max(200,ActualWidth-150);
            int bits=model.Function==GeneralIcFunction.ParallelAdc8?10:model.Function==GeneralIcFunction.ParallelDac8?9:model.Function==GeneralIcFunction.HBridgeDriver?4:2;
            Text(drawing,"Next driven",16,85,Brushes.LightGray);
            BitRow(drawing,state.DrivenWord,bits,new Rect(120,80,width,32));
            Text(drawing,"Storage",16,137,Brushes.LightGray);
            BitRow(drawing,state.StoredCode,8,new Rect(120,132,width,32));
            double y=190;
            if(model.Function==GeneralIcFunction.ParallelAdc8)
            {
                Text(drawing,"Held AIN="+N(state.SampledInput)+" V   held VREF="+N(state.SampledReference)+" V   sampled code="+state.SampledCode,16,y,Brushes.White);
                Text(drawing,"Busy="+state.Busy+"   apertures="+N(state.Apertures)+"   completions="+N(state.Completions),16,y+24,Accent);
                if(state.Busy&&state.ConversionDue.HasValue)
                    Text(drawing,"Completion due at "+N(state.ConversionDue.Value)+" s; output-path delay is separate.",16,y+48,Brushes.Orange);
            }
            if(model.Function==GeneralIcFunction.ParallelDac8)
            {
                var point=_run.Samples[_index];
                var part=_run.Document.Components.Single(p=>p.Id==_id);
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                Text(drawing,"Actual OUT="+N(V("OUT"))+" V   actual VREF="+N(V("VREF"))+" V",16,y,Brushes.White);
                Text(drawing,"Loaded passive output; next control bit 8 enables the weighted resistor network.",16,y+24,Brushes.LightGray);
            }
            if(model.Function==GeneralIcFunction.ExternalRampPwm)
            {
                Text(drawing,"Gate request bit 0; fault indication bit 1. Actual pin voltage is finite/load dependent.",16,y,Brushes.LightGray);
                Text(drawing,"Accepted sense-fault latch="+state.Fault,16,y+24,state.Fault?Brushes.Orange:Accent);
            }
            if(model.Function==GeneralIcFunction.HBridgeDriver)
            {
                Text(drawing,"Bits 0/1=high legs, 2=coast, 3=fault. Leg state is not mechanical rotation.",16,y,Brushes.LightGray);
                Text(drawing,"Fault="+state.Fault+"   coast="+((state.DrivenWord&4)!=0),16,y+24,state.Fault?Brushes.Orange:Accent);
                if(state.BridgeDue.HasValue)
                    Text(drawing,"Accepted dead interval ends at "+N(state.BridgeDue.Value)+" s; finite output delay follows.",16,y+48,Brushes.Orange);
            }
            Text(drawing,"Operating supply="+state.Powered+"   thermal shutdown="+state.Shutdown,16,Math.Max(y+84,ActualHeight-54),Brushes.LightSlateGray);
        }
        private void BitRow(DrawingContext drawing,int word,int bits,Rect area)
        {
            double step=area.Width/bits;
            for(int column=0;column<bits;column++)
            {
                int bit=bits-1-column;
                bool high=(word&(1<<bit))!=0;
                var cell=new Rect(area.Left+column*step,area.Top,Math.Max(1,step-4),area.Height);
                drawing.DrawRectangle(high?Accent:new SolidColorBrush(Color.FromRgb(47,63,84)),null,cell);
                Text(drawing,high?"1":"0",cell.Left+5,cell.Top+4,high?Brushes.Black:Brushes.White);
                Text(drawing,"b"+bit,cell.Left+3,cell.Bottom+2,Brushes.LightSlateGray,10);
            }
        }
        private static string N(double value) => value.ToString("G8",CultureInfo.InvariantCulture);
        private void Text(DrawingContext drawing,string value,double x,double y,Brush brush,double size=12)
        {
            var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text,new Point(x,y));
        }
    }
}
