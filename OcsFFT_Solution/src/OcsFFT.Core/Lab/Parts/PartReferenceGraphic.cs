using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public enum PartGraphicShape { Line, PadRectangle, Circle, Label }
    public sealed class PartGraphicPrimitive
    {
        public PartGraphicShape Shape { get; }
        public double X { get; }
        public double Y { get; }
        public double X2 { get; }
        public double Y2 { get; }
        public double Width { get; }
        public double Height { get; }
        public int Layer { get; }
        public string Pad { get; }
        public string Text { get; }
        internal PartGraphicPrimitive(PartGraphicShape shape,double x,double y,double x2,double y2,double width,double height,int layer,string pad,string text)
        {
            Shape=shape;
            X=x;
            Y=y;
            X2=x2;
            Y2=y2;
            Width=width;
            Height=height;
            Layer=layer;
            Pad=pad;
            Text=text;
        }
    }

    /// <summary>One source-derived 2D graphic shared by WPF and SVG. All input
    /// geometry is in CAD millimetres; no undocumented 3D extrusion is added.</summary>
    public sealed class PartReferenceGraphic
    {
        private const string SvgNamespace="http://www.w3.org/2000/svg";
        public PartNumberReference Part { get; }
        public bool IsSchematic { get; }
        public IReadOnlyList<PartGraphicPrimitive> Primitives { get; }
        public double MinimumX { get; }
        public double MaximumX { get; }
        public double MinimumY { get; }
        public double MaximumY { get; }
        public string Caption { get; }
        public PartReferenceGraphic(PartNumberReference part,bool schematic)
        {
            Part=part??throw new ArgumentNullException(nameof(part));
            IsSchematic=schematic;
            var shapes=new List<PartGraphicPrimitive>();
            if(schematic)
            {
                foreach(var gate in part.Gates)
                {
                    foreach(var line in gate.Lines) AddLine(shapes,line,gate.Xmm,gate.Ymm);
                    foreach(var pin in gate.Pins)
                    {
                        PartCadConnection connection=null;
                        foreach(var candidate in part.Connections)
                            if(candidate.Gate==gate.Name&&candidate.Signal==pin.Signal) { connection=candidate; break; }
                        string pad=connection?.Pad;
                        string label=gate.Name+"."+pin.Signal+" → pad "+(pad??"unmapped");
                        shapes.Add(new PartGraphicPrimitive(PartGraphicShape.Circle,gate.Xmm+pin.Xmm,gate.Ymm+pin.Ymm,0,0,.35,.35,94,pad,label));
                        shapes.Add(new PartGraphicPrimitive(PartGraphicShape.Label,gate.Xmm+pin.Xmm+.5,gate.Ymm+pin.Ymm+.6,0,0,0,0,94,pad,label));
                    }
                }
                Caption="Source schematic symbols and pin endpoints · no inferred internal circuit or pin-lead length";
            }
            else
            {
                foreach(var line in part.PackageLines) AddLine(shapes,line,0,0);
                foreach(var circle in part.PackageCircles)
                    shapes.Add(new PartGraphicPrimitive(PartGraphicShape.Circle,circle.Xmm,circle.Ymm,0,0,circle.RadiusMm*2,circle.WidthMm,circle.Layer,null,"Source CAD circle"));
                foreach(var pad in part.Pads)
                {
                    var connection=part.ConnectionAt(pad.Number);
                    string label="Pad "+pad.Number+" · "+connection.Gate+"."+connection.Signal;
                    shapes.Add(new PartGraphicPrimitive(PartGraphicShape.PadRectangle,pad.Xmm,pad.Ymm,0,0,pad.WidthMm,pad.HeightMm,1,pad.Number,label));
                    shapes.Add(new PartGraphicPrimitive(PartGraphicShape.Label,pad.Xmm,pad.Ymm,0,0,0,0,1,pad.Number,pad.Number));
                }
                Caption="Source top-view PCB lands/artwork in mm · not a physical body envelope, 3D model or photograph";
            }
            Primitives=Array.AsReadOnly(shapes.ToArray());
            double minX=double.PositiveInfinity,maxX=double.NegativeInfinity,minY=double.PositiveInfinity,maxY=double.NegativeInfinity;
            foreach(var shape in shapes)
            {
                if(shape.Shape==PartGraphicShape.Label) continue;
                double halfX=shape.Shape==PartGraphicShape.Line?0:shape.Width/2;
                double halfY=shape.Shape==PartGraphicShape.Circle?shape.Width/2:shape.Shape==PartGraphicShape.PadRectangle?shape.Height/2:0;
                minX=Math.Min(minX,shape.X-halfX);
                maxX=Math.Max(maxX,shape.X+halfX);
                minY=Math.Min(minY,shape.Y-halfY);
                maxY=Math.Max(maxY,shape.Y+halfY);
                if(shape.Shape==PartGraphicShape.Line)
                {
                    minX=Math.Min(minX,shape.X2); maxX=Math.Max(maxX,shape.X2);
                    minY=Math.Min(minY,shape.Y2); maxY=Math.Max(maxY,shape.Y2);
                }
            }
            if(!double.IsFinite(minX)||!double.IsFinite(maxX)||!double.IsFinite(minY)||!double.IsFinite(maxY))
                throw new ArgumentException("No finite source geometry available for this drawing; no generic image substituted.");
            MinimumX=minX;
            MaximumX=maxX;
            MinimumY=minY;
            MaximumY=maxY;
        }
        private static void AddLine(List<PartGraphicPrimitive> shapes,PartCadLine line,double x,double y)
        {
            shapes.Add(new PartGraphicPrimitive(PartGraphicShape.Line,line.X1mm+x,line.Y1mm+y,line.X2mm+x,line.Y2mm+y,line.WidthMm,0,line.Layer,null,"Source CAD layer "+line.Layer));
        }
        public string Svg(string highlightedPad=null,string measurementFirstPad=null)
        {
            var text=new StringBuilder();
            using(var xml=XmlWriter.Create(text,new XmlWriterSettings {Indent=true,OmitXmlDeclaration=true}))
            {
                xml.WriteStartElement("svg",SvgNamespace);
                xml.WriteAttributeString("viewBox","0 0 1100 650");
                xml.WriteAttributeString("role","img");
                xml.WriteElementString("title",SvgNamespace,Part.Manufacturer+" "+Part.PartNumber+" · reference only");
                xml.WriteElementString("desc",SvgNamespace,Caption+". Source: "+Part.Source.Url+". "+Part.Source.License+"; adapted CAD facts, not manufacturer verified.");
                xml.WriteStartElement("rect",SvgNamespace);
                Attr(xml,"width","1100"); Attr(xml,"height","650"); Attr(xml,"fill","#101c28");
                xml.WriteEndElement();
                SvgText(xml,20,25,Part.ToString(),"#ffffff",15);
                SvgText(xml,20,48,Caption,"#c6d6e2",12);
                double scale=Math.Min(850/Math.Max(.1,MaximumX-MinimumX),470/Math.Max(.1,MaximumY-MinimumY));
                double centerX=(MinimumX+MaximumX)/2,centerY=(MinimumY+MaximumY)/2;
                foreach(var shape in Primitives)
                {
                    double x=500+(shape.X-centerX)*scale,y=310-(shape.Y-centerY)*scale;
                    string color=shape.Pad!=null&&shape.Pad==highlightedPad?"#ffff88":shape.Pad!=null&&shape.Pad==measurementFirstPad?"#70efff":shape.Layer==1?"#d9aa62":shape.Layer==51?"#557f94":"#a7c9df";
                    if(shape.Shape==PartGraphicShape.Label)
                    {
                        SvgText(xml,x+(IsSchematic?0:4),y-4,shape.Text,color,IsSchematic?10:14);
                        continue;
                    }
                    xml.WriteStartElement(shape.Shape==PartGraphicShape.Line?"line":shape.Shape==PartGraphicShape.Circle?"circle":"rect",SvgNamespace);
                    if(shape.Shape==PartGraphicShape.Line)
                    {
                        Attr(xml,"x1",N(x)); Attr(xml,"y1",N(y));
                        Attr(xml,"x2",N(500+(shape.X2-centerX)*scale)); Attr(xml,"y2",N(310-(shape.Y2-centerY)*scale));
                        Attr(xml,"stroke-width",N(Math.Max(1,shape.Width*scale)));
                    }
                    else if(shape.Shape==PartGraphicShape.Circle)
                    {
                        Attr(xml,"cx",N(x)); Attr(xml,"cy",N(y)); Attr(xml,"r",N(shape.Width*scale/2));
                        Attr(xml,"stroke-width",N(Math.Max(1,(IsSchematic ? .05 : shape.Height)*scale)));
                    }
                    else
                    {
                        Attr(xml,"x",N(x-shape.Width*scale/2)); Attr(xml,"y",N(y-shape.Height*scale/2));
                        Attr(xml,"width",N(shape.Width*scale)); Attr(xml,"height",N(shape.Height*scale));
                    }
                    Attr(xml,"stroke",color);
                    Attr(xml,"fill",shape.Shape==PartGraphicShape.PadRectangle||shape.Shape==PartGraphicShape.Circle&&!IsSchematic&&shape.Height==0?color:"none");
                    xml.WriteElementString("title",SvgNamespace,shape.Text);
                    xml.WriteEndElement();
                }
                SvgText(xml,20,600,"REFERENCE ONLY — no placement, electrical rating, 3D height or manufacturer validation implied.","#ffd285",13);
                SvgText(xml,20,625,"Adapted from "+Part.Source.Publisher+" · "+Part.Source.License+" · source revision "+Part.Source.Revision,"#a2b7c6",11);
                xml.WriteEndElement();
            }
            return text.ToString();
        }
        private static void SvgText(XmlWriter xml,double x,double y,string text,string color,int size)
        {
            xml.WriteStartElement("text",SvgNamespace);
            Attr(xml,"x",N(x)); Attr(xml,"y",N(y)); Attr(xml,"fill",color);
            Attr(xml,"font-family","sans-serif"); Attr(xml,"font-size",size.ToString(CultureInfo.InvariantCulture));
            xml.WriteString(text);
            xml.WriteEndElement();
        }
        private static void Attr(XmlWriter xml,string key,string value) { xml.WriteAttributeString(key,value); }
        private static string N(double value) { return value.ToString("G12",CultureInfo.InvariantCulture); }
    }
}
