using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BenchElectricalHistoryDot
    {
        public BenchElectricalTargetSample Sample { get; }
        public double XFraction { get; }
        public double? VoltageSignedFraction { get; }
        public double? CurrentSignedFraction { get; }
        public bool StartsSegment { get; }
        internal BenchElectricalHistoryDot(BenchElectricalTargetSample sample,double x,double voltageScale,double currentScale,bool boundary)
        {
            Sample=sample;
            XFraction=Math.Max(0,Math.Min(1,x));
            VoltageSignedFraction=sample.Item?.VoltageVolts/voltageScale;
            CurrentSignedFraction=sample.Item?.CurrentAmps/currentScale;
            StartsSegment=boundary;
        }
        public string Describe()
        {
            return "Publication "+Sample.Publication+", segment "+Sample.Segment+", accepted t="
                +BenchElectricalMotionCadence.Number(Sample.PhysicalSeconds)+" s; target "+(Sample.Present?"present":"absent")
                +"; V="+BenchElectricalMotionCadence.Number(Sample.Item?.VoltageVolts)+" V; I="
                +BenchElectricalMotionCadence.Number(Sample.Item?.CurrentAmps)+" A"
                +(Sample.LastAcceptedBeforeFault?"; last accepted BEFORE fault":"")
                +(StartsSegment?"; segment starts here, do not bridge previous gap":"");
        }
    }

    /// <summary>Time-proportional, signed, independently autoscaled dots. There
    /// are no connecting lines or invented samples between publications.</summary>
    public sealed class BenchElectricalHistoryPlot
    {
        private const string SvgNamespace="http://www.w3.org/2000/svg";
        public BenchElectricalTargetHistory History { get; }
        public IReadOnlyList<BenchElectricalHistoryDot> Dots { get; }
        public double VoltageScaleVolts { get; }
        public double CurrentScaleAmps { get; }
        public double? FirstSeconds { get; }
        public double? LastSeconds { get; }
        public bool HasVoltageData { get; }
        public bool HasCurrentData { get; }
        public BenchElectricalHistoryPlot(BenchElectricalTargetHistory history)
        {
            History=history??throw new ArgumentNullException(nameof(history));
            double volts=0,amps=0;
            bool haveVolts=false,haveAmps=false;
            foreach(var sample in history.Samples)
            {
                if(sample.Item?.VoltageVolts!=null)
                {
                    haveVolts=true;
                    volts=Math.Max(volts,Math.Abs(sample.Item.VoltageVolts.Value));
                }
                if(sample.Item?.CurrentAmps!=null)
                {
                    haveAmps=true;
                    amps=Math.Max(amps,Math.Abs(sample.Item.CurrentAmps.Value));
                }
            }
            HasVoltageData=haveVolts;
            HasCurrentData=haveAmps;
            // A zero-only numeric series needs a nonzero geometric denominator;
            // the axis explicitly says zero-only, not a measured 1 V/A range.
            VoltageScaleVolts=volts>0?volts:1;
            CurrentScaleAmps=amps>0?amps:1;
            var dots=new List<BenchElectricalHistoryDot>(history.Samples.Count);
            if(history.Samples.Count>0)
            {
                FirstSeconds=history.Samples[0].PhysicalSeconds;
                LastSeconds=history.Samples[history.Samples.Count-1].PhysicalSeconds;
                long? previousSegment=null;
                foreach(var sample in history.Samples)
                {
                    double x=TimeFraction(sample.PhysicalSeconds,FirstSeconds.Value,LastSeconds.Value);
                    dots.Add(new BenchElectricalHistoryDot(sample,x,VoltageScaleVolts,CurrentScaleAmps,
                        !previousSegment.HasValue||sample.Segment!=previousSegment.Value));
                    previousSegment=sample.Segment;
                }
            }
            Dots=dots.AsReadOnly();
        }
        public string VoltageAxisLabel
        {
            get { return AxisLabel(true); }
        }
        public string CurrentAxisLabel
        {
            get { return AxisLabel(false); }
        }
        private string AxisLabel(bool voltage)
        {
            if(voltage?!HasVoltageData:!HasCurrentData) return voltage?"V unavailable":"I undetermined";
            bool anyNonzero=false;
            foreach(var dot in Dots)
            {
                double? value=voltage?dot.Sample.Item?.VoltageVolts:dot.Sample.Item?.CurrentAmps;
                if(value.HasValue&&value.Value!=0) { anyNonzero=true; break; }
            }
            if(!anyNonzero) return voltage?"V: all known observations exactly zero":"I: all known observations exactly zero";
            return (voltage?"V ±":"I ±")+(voltage?VoltageScaleVolts:CurrentScaleAmps).ToString("G6",CultureInfo.InvariantCulture)
                +(voltage?" V":" A")+" · independent linear autoscale";
        }
        private static double TimeFraction(double value,double first,double last)
        {
            if(first==last) return .5;
            double span=last-first;
            if(double.IsFinite(span)&&span>0) return (value-first)/span;
            double scale=Math.Max(Math.Abs(first),Math.Abs(last));
            if(!double.IsFinite(scale)||scale==0) return .5;
            double low=first/scale,high=last/scale;
            return high>low?(value/scale-low)/(high-low):.5;
        }
        public string Svg()
        {
            var result=new StringBuilder();
            using(var xml=XmlWriter.Create(result,new XmlWriterSettings {OmitXmlDeclaration=true,Indent=true}))
            {
                xml.WriteStartElement("svg",SvgNamespace);
                xml.WriteAttributeString("viewBox","0 0 1000 420");
                xml.WriteAttributeString("role","img");
                xml.WriteElementString("title",SvgNamespace,History.Kind+" "+History.Id+" — original accepted publication dots");
                xml.WriteElementString("desc",SvgNamespace,"Independent signed V/I axes; physical accepted time. No connecting lines, interpolation, waveform reconstruction or frequency estimate. Missing/unknown observations are crosses below each axis. Segment boundaries are vertical separators, not electrical edges.");
                Element(xml,"rect",("x","0"),("y","0"),("width","1000"),("height","420"),("fill","#111d29"));
                Label(xml,18,24,History.Kind+" "+History.Id+" · accepted publications only","#ffffff");
                Label(xml,18,47,"No interpolation or waveform/bandwidth claim; crosses = absent/unknown, not zero.","#b7cbd8");
                Panel(xml,true,120);
                Panel(xml,false,270);
                Label(xml,70,375,"First t="+BenchElectricalMotionCadence.Number(FirstSeconds)+" s","#b7cbd8");
                Label(xml,560,375,"Last t="+BenchElectricalMotionCadence.Number(LastSeconds)+" s","#b7cbd8");
                Label(xml,18,402,"Retained "+Dots.Count+"; evicted "+History.EvictedPublications+(History.AwaitingPublication?"; INTERRUPTED — historical dots":""),"#ffda8c");
                xml.WriteEndElement();
            }
            return result.ToString();
        }
        private void Panel(XmlWriter xml,bool voltage,double center)
        {
            string color=voltage?"#ff9a77":"#ffe268";
            Label(xml,70,center-48,voltage?VoltageAxisLabel:CurrentAxisLabel,color);
            Element(xml,"line",("x1","70"),("x2","960"),("y1",N(center)),("y2",N(center)),("stroke","#72818c"));
            foreach(var dot in Dots)
            {
                double x=70+890*dot.XFraction;
                if(dot.StartsSegment)
                    Element(xml,"line",("x1",N(x)),("x2",N(x)),("y1",N(center-40)),("y2",N(center+40)),("stroke","#344b5c"),("stroke-dasharray","3 5"));
                double? value=voltage?dot.VoltageSignedFraction:dot.CurrentSignedFraction;
                xml.WriteStartElement("g",SvgNamespace);
                xml.WriteElementString("title",SvgNamespace,dot.Describe());
                if(value.HasValue)
                {
                    Element(xml,"circle",("cx",N(x)),("cy",N(center-36*value.Value)),("r","3"),("fill",color));
                }
                else
                {
                    Element(xml,"path",("d","M "+N(x-3)+" "+N(center+45)+" l 6 6 m -6 0 l 6 -6"),("stroke","#aab7c0"),("fill","none"));
                }
                xml.WriteEndElement();
            }
        }
        private static string N(double value)
        {
            return value.ToString("G12",CultureInfo.InvariantCulture);
        }
        private static void Label(XmlWriter xml,double x,double y,string value,string color)
        {
            xml.WriteStartElement("text",SvgNamespace);
            xml.WriteAttributeString("x",N(x));
            xml.WriteAttributeString("y",N(y));
            xml.WriteAttributeString("fill",color);
            xml.WriteAttributeString("font-family","sans-serif");
            xml.WriteAttributeString("font-size","13");
            xml.WriteString(value);
            xml.WriteEndElement();
        }
        private static void Element(XmlWriter xml,string name,params (string Name,string Value)[] attributes)
        {
            xml.WriteStartElement(name,SvgNamespace);
            foreach(var attribute in attributes) xml.WriteAttributeString(attribute.Name,attribute.Value);
            xml.WriteEndElement();
        }
    }
}
