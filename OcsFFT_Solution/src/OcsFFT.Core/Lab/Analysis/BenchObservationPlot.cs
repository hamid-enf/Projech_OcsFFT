using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BenchObservationPlotPoint
    {
        public BenchObservationPoint Observation { get; }
        public double XFraction { get; }
        public double? YFraction { get; }
        public bool IsViolation { get { return Observation.Violates; } }
        internal BenchObservationPlotPoint(BenchObservationPoint observation,double x,double? y)
        {
            Observation=observation;
            XFraction=x;
            YFraction=y;
        }
        public string Describe()
        {
            return "Original #"+Observation.Publication+" · accepted t="
                +Observation.AcceptedSeconds.ToString("G17",CultureInfo.InvariantCulture)+" s · "
                +Observation.State+" · value "+(Observation.Value?.ToString("G17",CultureInfo.InvariantCulture)??"unavailable")
                +" · orientation "+(Observation.Sample.Item?.Orientation??"target absent")
                +(Observation.Sample.LastAcceptedBeforeFault?" · LAST ACCEPTED BEFORE FAULT":"");
        }
    }

    /// <summary>Original endpoints and explicit limits, no interpolated line,
    /// animation timer, manufactured cursor value or continuous envelope.</summary>
    public sealed class BenchObservationPlot
    {
        public BenchObservationEvaluation Evaluation { get; }
        public IReadOnlyList<BenchObservationPlotPoint> Points { get; }
        public double ScaleMagnitude { get; }
        public double LowerLimitFraction { get; }
        public double UpperLimitFraction { get; }
        public string AxisLabel { get; }
        public BenchObservationPlot(BenchObservationEvaluation evaluation)
        {
            Evaluation=evaluation??throw new ArgumentNullException(nameof(evaluation));
            double scale=Math.Max(Math.Abs(evaluation.Rule.LowerLimit),Math.Abs(evaluation.Rule.UpperLimit));
            foreach(var point in evaluation.Points)
            {
                if(point.Comparable&&point.Value.HasValue)
                    scale=Math.Max(scale,Math.Abs(point.Value.Value));
            }
            if(scale==0) scale=1;
            ScaleMagnitude=scale;
            LowerLimitFraction=Fraction(evaluation.Rule.LowerLimit,scale);
            UpperLimitFraction=Fraction(evaluation.Rule.UpperLimit,scale);
            var points=new List<BenchObservationPlotPoint>();
            double interval=evaluation.Rule.EndSeconds-evaluation.Rule.StartSeconds;
            foreach(var point in evaluation.Points)
            {
                double x=(point.AcceptedSeconds-evaluation.Rule.StartSeconds)/interval;
                double? y=point.Comparable&&point.Value.HasValue?Fraction(point.Value.Value,scale):null;
                points.Add(new BenchObservationPlotPoint(point,x,y));
            }
            Points=points.AsReadOnly();
            AxisLabel="Original "+evaluation.Rule.Quantity+" endpoints ["+evaluation.Rule.Unit+"] · symmetric ±"
                +scale.ToString("G6",CultureInfo.InvariantCulture)+" · no interpolation";
        }

        private static double Fraction(double value,double scale)
        {
            return 0.5-0.45*(value/scale);
        }

        public string Svg()
        {
            var text=new StringBuilder();
            using(var writer=XmlWriter.Create(new StringWriter(text,CultureInfo.InvariantCulture),new XmlWriterSettings {OmitXmlDeclaration=true,Indent=true}))
            {
                writer.WriteStartElement("svg","http://www.w3.org/2000/svg");
                writer.WriteAttributeString("viewBox","0 0 1000 430");
                writer.WriteAttributeString("role","img");
                writer.WriteElementString("title","Pinned original-publication limit check: "+Evaluation.Rule.Name);
                writer.WriteElementString("desc",Evaluation.Summary+". No connecting curve, interpolation or continuous-signal result. Gray crosses are unavailable/noncomparable.");
                writer.WriteStartElement("rect");
                writer.WriteAttributeString("width","1000");
                writer.WriteAttributeString("height","430");
                writer.WriteAttributeString("fill","#101c28");
                writer.WriteEndElement();
                Label(writer,30,25,AxisLabel,"#dceaf8");
                Label(writer,30,48,Evaluation.Outcome+"; coverage issues "+Evaluation.CoverageIssues.Count,"#dceaf8");
                Line(writer,60,210,960,210,"#64748b",1);
                Limit(writer,LowerLimitFraction,"lower "+Evaluation.Rule.LowerLimit.ToString("G6",CultureInfo.InvariantCulture));
                Limit(writer,UpperLimitFraction,"upper "+Evaluation.Rule.UpperLimit.ToString("G6",CultureInfo.InvariantCulture));
                foreach(var point in Points)
                {
                    double x=60+900*point.XFraction;
                    if(point.YFraction.HasValue)
                    {
                        writer.WriteStartElement("circle");
                        writer.WriteAttributeString("cx",N(x));
                        writer.WriteAttributeString("cy",N(70+280*point.YFraction.Value));
                        writer.WriteAttributeString("r",point.IsViolation?"5":"3.5");
                        writer.WriteAttributeString("fill",point.IsViolation?"#fb7185":"#67e8f9");
                        writer.WriteElementString("title",point.Describe());
                        writer.WriteEndElement();
                    }
                    else
                    {
                        Line(writer,x-4,352,x+4,360,"#a3a3a3",2);
                        Line(writer,x-4,360,x+4,352,"#a3a3a3",2);
                    }
                }
                Label(writer,60,385,"t="+Evaluation.Rule.StartSeconds.ToString("G17",CultureInfo.InvariantCulture)+" s","#dceaf8");
                Label(writer,670,385,"end="+Evaluation.Rule.EndSeconds.ToString("G17",CultureInfo.InvariantCulture)+" s","#dceaf8");
                Label(writer,30,415,"Dots: original signed observations. Cross: absent/unknown/orientation mismatch. Limits: user supplied, not manufacturer verified.","#cbd5e1");
                writer.WriteEndElement();
            }
            return text.ToString();
        }

        private static void Limit(XmlWriter writer,double fraction,string label)
        {
            double y=70+280*fraction;
            writer.WriteStartElement("line");
            writer.WriteAttributeString("x1","60");
            writer.WriteAttributeString("x2","960");
            writer.WriteAttributeString("y1",N(y));
            writer.WriteAttributeString("y2",N(y));
            writer.WriteAttributeString("stroke","#fbbf24");
            writer.WriteAttributeString("stroke-dasharray","4 4");
            writer.WriteEndElement();
            Label(writer,65,y-5,label,"#fbbf24");
        }

        private static void Line(XmlWriter writer,double x1,double y1,double x2,double y2,string color,int width)
        {
            writer.WriteStartElement("line");
            writer.WriteAttributeString("x1",N(x1));
            writer.WriteAttributeString("y1",N(y1));
            writer.WriteAttributeString("x2",N(x2));
            writer.WriteAttributeString("y2",N(y2));
            writer.WriteAttributeString("stroke",color);
            writer.WriteAttributeString("stroke-width",width.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
        }

        private static void Label(XmlWriter writer,double x,double y,string label,string color)
        {
            writer.WriteStartElement("text");
            writer.WriteAttributeString("x",N(x));
            writer.WriteAttributeString("y",N(y));
            writer.WriteAttributeString("fill",color);
            writer.WriteAttributeString("font-size","12");
            writer.WriteString(label);
            writer.WriteEndElement();
        }

        private static string N(double value)
        {
            return value.ToString("0.###",CultureInfo.InvariantCulture);
        }
    }
}
