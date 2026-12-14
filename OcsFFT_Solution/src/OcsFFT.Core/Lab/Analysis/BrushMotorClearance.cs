using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class BrushMotorClearance
    {
        public IReadOnlyDictionary<string,double> Metres { get; }
        public string Component { get; }
        public BrushMotorClearance(PhysicalAssemblyDocument graph,string component)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            var part=graph.Components.Single(p=>p.Id==component);
            var construction=part.Analog?.Motor??throw new ArgumentException("Actual independent motor body required.");
            construction.RequireEnvelope(part.Analog.Package);
            var b=construction.Body;
            Component=component;
            var values=new Dictionary<string,double>(StringComparer.Ordinal);
            values.Add("housing-outside-radius",b.V("diameter")*.5);
            values.Add("housing-inside-radius",b.V("diameter")*.5-b.V("wall"));
            values.Add("rotor-outside-radius",b.V("rotorRadius"));
            values.Add("shaft-outside-radius",b.V("shaftRadius"));
            values.Add("declared-noncontact-air-gap",b.V("airGap"));
            values.Add("declared-stationary-magnet-thickness",b.V("magnetThickness"));
            values.Add("remaining-radial-construction-fit",b.V("diameter")*.5-b.V("wall")-b.V("magnetThickness")-b.V("airGap")-b.V("rotorRadius"));
            values.Add("rotor-to-endcap-axial-fit-half",(b.V("length")-2*b.V("wall")-b.V("rotorLength"))*.5);
            values.Add("shaft-to-rotor-radial-fit",b.V("rotorRadius")-b.V("shaftRadius"));
            values.Add("exposed-shaft-reach",b.V("shaftReach"));
            values.Add("rotating-load-disk-radius",b.V("loadRadius"));
            values.Add("rotating-load-disk-thickness",b.V("loadThickness"));
            values.Add("fixed-lead-center-spacing",b.V("diameter")*.4);
            values.Add("fixed-lead-surface-spacing",b.V("diameter")*.4-2*b.V("leadRadius"));
            values.Add("fixed-lead-exposed-length",b.V("leadLength"));
            values.Add("envelope-width",b.EnvelopeWidth);
            values.Add("envelope-height",b.EnvelopeHeight);
            var plus=part.Analog.Package.Pins.Single(p=>p.Id=="M+");
            var minus=part.Analog.Package.Pins.Single(p=>p.Id=="M-");
            var p=part.Pose.Apply(plus.End.X,plus.End.Y,plus.End.Z);
            var n=part.Pose.Apply(minus.End.X,minus.End.Y,minus.End.Z);
            values.Add("actual-world-fixed-terminal-distance",Math.Sqrt((p.X-n.X)*(p.X-n.X)+(p.Y-n.Y)*(p.Y-n.Y)+(p.Z-n.Z)*(p.Z-n.Z)));
            Metres=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(values);
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual independent motor body fit dimensions / "+Component+"\n");
            foreach(var pair in Metres)
                text.AppendLine(pair.Key+" = "+pair.Value.ToString("G17",CultureInfo.InvariantCulture)+" m");
            text.AppendLine("These are analytic dimensions of the retained educational body, not a mesh collision proof, manufacturer CAD inspection, dielectric clearance/creepage certificate, bearing tolerance, rotor-balance result or mechanical strength check. The rotating disk is explanatory attached inertia; its drawn dimensions do not determine the independent physical load inertia. Shaft angle does not change fixed terminal separation. No geometry-derived resistance, magnetic flux, thermal capacity, density or torque constant is inserted into the electrical/mechanical equations.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,dimension,metres\n");
            foreach(var pair in Metres)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),pair.Key,pair.Value.ToString("G17",CultureInfo.InvariantCulture)));
            return text.ToString();
        }
    }
}
