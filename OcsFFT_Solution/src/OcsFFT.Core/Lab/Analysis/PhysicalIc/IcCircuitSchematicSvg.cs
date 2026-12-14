using System;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class IcCircuitSchematicSvg
    {
        public static string Write(IcCircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            string N(double v) => v.ToString("G10",CultureInfo.InvariantCulture);
            string E(string s) => SecurityElement.Escape(s)??"";
            int columns=2;
            int rows=(int)Math.Ceiling(graph.Elements.Count/(double)columns);
            int width=1200,height=180+rows*112;
            var text=new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\""+width+"\" height=\""+height+"\" viewBox=\"0 0 "+width+" "+height+"\">\n");
            text.AppendLine("<rect width=\"100%\" height=\"100%\" fill=\"#162131\"/>");
            text.AppendLine("<g font-family=\"monospace\" fill=\"#dce9ed\" font-size=\"13\">");
            void Label(double x,double y,string label,string color="#dce9ed")
                => text.AppendLine("<text x=\""+N(x)+"\" y=\""+N(y)+"\" fill=\""+color+"\">"+E(label)+"</text>");
            void Line(double x1,double y1,double x2,double y2,string color="#9bb7c8",double stroke=1.5)
                => text.AppendLine("<line x1=\""+N(x1)+"\" y1=\""+N(y1)+"\" x2=\""+N(x2)+"\" y2=\""+N(y2)+"\" stroke=\""+color+"\" stroke-width=\""+N(stroke)+"\"/>");
            Label(24,30,graph.Component+" / "+graph.Function+" / actual endpoint #"+graph.Endpoint);
            Label(24,53,"Used interval word "+graph.IntervalWord+"; enabled "+graph.IntervalEnabled+"; ["+N(graph.Start)+", "+N(graph.End)+"] s");
            Label(24,76,"Equivalent branches, NOT manufacturer transistor layout. C fields and bias remain explicit.","#e2c58d");
            Label(24,99,"Each tile is an independent two-terminal branch; matching pin labels denote the SAME node.");
            for(int index=0;index<graph.Elements.Count;index++)
            {
                var e=graph.Elements[index];
                double x=24+(index%columns)*590,y=130+(index/columns)*112;
                text.AppendLine("<rect x=\""+N(x)+"\" y=\""+N(y)+"\" width=\"566\" height=\"100\" rx=\"5\" fill=\"#203044\"/>");
                Label(x+10,y+18,e.Id+" / "+e.Kind,"#81d7c4");
                Label(x+10,y+44,e.From);
                Label(x+475,y+44,e.To);
                double left=x+95,right=x+450,middle=(left+right)*.5,axis=y+40;
                Line(left,axis,middle-28,axis);
                Line(middle+28,axis,right,axis);
                if(e.Kind==IcCircuitElementKind.Resistor)
                {
                    text.AppendLine("<rect x=\""+N(middle-28)+"\" y=\""+N(axis-9)+"\" width=\"56\" height=\"18\" fill=\"none\" stroke=\"#dfb67b\"/>");
                    Label(x+10,y+66,N(e.Coefficient)+" ohm | "+N(e.Volts)+" V | "+N(e.Amps)+" A");
                }
                else if(e.Kind==IcCircuitElementKind.Capacitor)
                {
                    Line(middle-28,axis,middle-5,axis);
                    Line(middle+5,axis,middle+28,axis);
                    Line(middle-5,axis-13,middle-5,axis+13,"#a9c9f0",3);
                    Line(middle+5,axis-13,middle+5,axis+13,"#a9c9f0",3);
                    Label(x+10,y+66,N(e.Coefficient)+" F | "+N(e.Volts)+" V | "+N(e.Amps)+" A");
                }
                else
                {
                    text.AppendLine("<circle cx=\""+N(middle)+"\" cy=\""+N(axis)+"\" r=\"20\" fill=\"none\" stroke=\"#d5a9e8\"/>");
                    Line(middle-28,axis,middle-20,axis);
                    Line(middle+20,axis,middle+28,axis);
                    Line(middle-10,axis,middle+10,axis,"#d5a9e8");
                    Line(middle+10,axis,middle+4,axis-5,"#d5a9e8");
                    Line(middle+10,axis,middle+4,axis+5,"#d5a9e8");
                    Label(x+10,y+66,N(e.Coefficient)+" A bias | "+N(e.Volts)+" V");
                }
                Label(x+10,y+86,"Work "+N(e.TerminalWork)+" J | heat "+N(e.HeatWork)+" J | field "+N(e.FieldEnergy)+" J");
            }
            text.AppendLine("</g></svg>");
            return text.ToString();
        }
    }
}
