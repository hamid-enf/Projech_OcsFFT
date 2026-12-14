using System;
using System.Globalization;
using System.Security;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class IcPackageDrawing
    {
        public static string Svg(AssemblyAnalogEnvelope package)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            string N(double v) => v.ToString("G10",CultureInfo.InvariantCulture);
            string E(string v) => SecurityElement.Escape(v)??"";
            const double scale=12000;
            double width=Math.Max(900,package.Span*scale+150),height=Math.Max(700,package.Span*scale+220);
            double ox=width*.5,oy=height*.5;
            double X(double x) => ox+scale*x;
            double Y(double y) => oy-scale*y;
            var text=new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\""+N(width)+"\" height=\""+N(height)+"\" viewBox=\"0 0 "+N(width)+" "+N(height)+"\">\n");
            text.AppendLine("<rect width=\"100%\" height=\"100%\" fill=\"#fff\"/>");
            void Label(double x,double y,string caption)
                => text.AppendLine("<text x=\""+N(x)+"\" y=\""+N(y)+"\" font-family=\"monospace\" font-size=\"13\" fill=\"#243549\">"+E(caption)+"</text>");
            void Line(double x1,double y1,double x2,double y2,string color,double stroke)
                => text.AppendLine("<line x1=\""+N(x1)+"\" y1=\""+N(y1)+"\" x2=\""+N(x2)+"\" y2=\""+N(y2)+"\" stroke=\""+color+"\" stroke-width=\""+N(stroke)+"\"/>");
            Label(20,28,"Actual retained package "+package.Id+" / local top projection / metres");
            Label(20,51,"Educational geometry, NOT manufacturer pin numbering, PCB footprint or manufacturing drawing.");
            Label(20,74,"Body L/W/H "+N(package.Length)+" / "+N(package.Width)+" / "+N(package.Height)+" m");
            text.AppendLine("<rect x=\""+N(X(-package.Length*.5))+"\" y=\""+N(Y(package.Width*.5))+"\" width=\""+N(scale*package.Length)+"\" height=\""+N(scale*package.Width)+"\" fill=\"#e7edf2\" stroke=\"#263f59\" stroke-width=\"2\"/>");
            foreach(var pin in package.Pins)
            {
                Line(X(pin.Anchor.X),Y(pin.Anchor.Y),X(pin.End.X),Y(pin.End.Y),"#aa8153",2*pin.Radius*scale);
                text.AppendLine("<circle cx=\""+N(X(pin.End.X))+"\" cy=\""+N(Y(pin.End.Y))+"\" r=\""+N(pin.Radius*scale)+"\" fill=\"#4a6f8a\"/>");
                Label(X(pin.End.X)+7,Y(pin.End.Y)-6,pin.Id);
            }
            double dimensionY=Y(-package.Width*.5)-0+38;
            Line(X(-package.Length*.5),dimensionY,X(package.Length*.5),dimensionY,"#60758a",1);
            Line(X(-package.Length*.5),dimensionY-5,X(-package.Length*.5),dimensionY+5,"#60758a",1);
            Line(X(package.Length*.5),dimensionY-5,X(package.Length*.5),dimensionY+5,"#60758a",1);
            Label(X(-package.Length*.5),dimensionY+22,N(package.Length)+" m body length");
            double barX=25,barY=height-70,barLength=Math.Min(package.Length,.01);
            Line(barX,barY,barX+barLength*scale,barY,"#263f59",3);
            Label(barX,barY+22,"Scale bar "+N(barLength)+" m (native SVG units; resized display may differ)");
            Label(20,height-18,"Top projection discards Z; sloped lead true length and closest gaps require the 3D geometry review.");
            text.AppendLine("</svg>");
            return text.ToString();
        }
    }
}
