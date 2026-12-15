using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellLeadClearance
    {
        public string First { get; }
        public string Second { get; }
        public double EndpointDistance { get; }
        public double RadiusSum { get; }
        public double EndpointSurfaceGap => EndpointDistance-RadiusSum;
        internal ElectrochemicalCellLeadClearance(AssemblyAnalogPin first,AssemblyAnalogPin second)
        {
            First=first.Id;
            Second=second.Id;
            double dx=first.End.X-second.End.X,dy=first.End.Y-second.End.Y,dz=first.End.Z-second.End.Z;
            EndpointDistance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            RadiusSum=first.Radius+second.Radius;
        }
    }
    public sealed class ElectrochemicalCellPackageReview
    {
        public string Component { get; }
        public AssemblyAnalogEnvelope Package { get; }
        public IReadOnlyList<ElectrochemicalCellLeadClearance> Clearances { get; }
        public double MinimumEndpointGap => Clearances.Min(p=>p.EndpointSurfaceGap);
        public ElectrochemicalCellPackageReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            if(part.Analog?.ElectrochemicalCell==null) throw new ArgumentException("Actual independent two-terminal package required.");
            part.Analog.Package.RequirePins(ElectrochemicalCellModel.Pins);
            Component=component;
            Package=part.Analog.Package;
            var rows=new List<ElectrochemicalCellLeadClearance>();
            for(int i=0;i<Package.Pins.Count;i++)
                for(int j=i+1;j<Package.Pins.Count;j++) rows.Add(new ElectrochemicalCellLeadClearance(Package.Pins[i],Package.Pins[j]));
            Clearances=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual independent fixed two-pin package inventory\n");
            text.AppendLine("Package "+Package.Id+" | L/W/H "+N(Package.Length)+" / "+N(Package.Width)+" / "+N(Package.Height)+" m");
            foreach(var pin in Package.Pins)
                text.AppendLine(pin.Id+" | anchor ("+N(pin.Anchor.X)+", "+N(pin.Anchor.Y)+", "+N(pin.Anchor.Z)+") m | endpoint ("+N(pin.End.X)+", "+N(pin.End.Y)+", "+N(pin.End.Z)+") m | radius "+N(pin.Radius)+" m");
            text.AppendLine("Minimum terminal endpoint spherical-surface gap "+N(MinimumEndpointGap)+" m; pair count "+Clearances.Count);
            text.AppendLine("Evidence "+Package.Evidence.Source+" / "+Package.Evidence.Reference);
            text.AppendLine("This exact endpoint/radius inventory is not CAD collision checking, full swept-lead clearance, PCB footprint, creepage, dielectric withstand or a numbered commercial pinout. Explanatory die geometry does not determine electrical coefficients. Repositioning the body changes neither actual electrochemical law nor wiring; graph terminal identities remain authoritative.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("first_pin,second_pin,endpoint_distance_m,radius_sum_m,endpoint_surface_gap_m\n");
            foreach(var row in Clearances)
                text.AppendLine(string.Join(",",row.First,row.Second,N(row.EndpointDistance),N(row.RadiusSum),N(row.EndpointSurfaceGap)));
            return text.ToString();
        }
    }
}
