using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class SwitchTerminalInspection
    {
        public string TerminalId { get; internal set; }
        public string ElectricalRole { get; internal set; }
        public int Pole { get; internal set; }
        public double ExposedLengthMetres { get; internal set; }
        public double DiameterMetres { get; internal set; }
        public double NearestEndpointGapMetres { get; internal set; }
        public string NearestTerminalId { get; internal set; }
    }
    public sealed class SwitchPhysicalInspection
    {
        public IReadOnlyList<SwitchTerminalInspection> Terminals { get; }
        public double BoundingBoxVolumeCubicMetres { get; }
        public string ProvenanceText { get; }
        public SwitchPhysicalInspection(SwitchEducationalAssembly assembly)
        {
            if(assembly==null) throw new ArgumentNullException(nameof(assembly));
            var package=assembly.Physical;
            var model=assembly.Electrical;
            package.RequireBinding(model);
            BoundingBoxVolumeCubicMetres=package.Length*package.Width*package.Height;
            ProvenanceText=package.Provenance.ToString();
            var terminals=new List<SwitchTerminalInspection>();
            foreach(var pin in package.Pins)
            {
                var common=model.Routes.FirstOrDefault(r=>r.CommonPin==pin.Id);
                var contact=model.Routes.SingleOrDefault(r=>r.ThrowPin==pin.Id);
                if(common==null&&contact==null) throw new ArgumentException("Physical terminal has no explicit contact binding.");
                var nearest=package.Pins.Where(p=>p.Id!=pin.Id).OrderBy(p=>pin.TerminalEnd.Distance(p.TerminalEnd)).First();
                double gap=pin.TerminalEnd.Distance(nearest.TerminalEnd)-(pin.Diameter+nearest.Diameter)*.5;
                terminals.Add(new SwitchTerminalInspection {
                    TerminalId=pin.Id,
                    ElectricalRole=common!=null?"common":"throw "+contact.Throw,
                    Pole=(common??contact).Pole,
                    ExposedLengthMetres=pin.BodyAnchor.Distance(pin.TerminalEnd),
                    DiameterMetres=pin.Diameter,
                    NearestEndpointGapMetres=gap,
                    NearestTerminalId=nearest.Id
                });
            }
            Terminals=terminals.AsReadOnly();
        }
        public string Report()
        {
            var text=new StringBuilder("INDEPENDENT PHYSICAL TERMINAL INSPECTION\n");
            text.Append("Body bounding-box volume ").Append(N(BoundingBoxVolumeCubicMetres)).AppendLine(" m^3; not material volume, mass or displaced fluid.");
            text.AppendLine(ProvenanceText);
            foreach(var terminal in Terminals)
                text.Append(terminal.TerminalId).Append(": pole ").Append(terminal.Pole).Append(' ').Append(terminal.ElectricalRole)
                    .Append("; exposed straight length ").Append(N(terminal.ExposedLengthMetres)).Append(" m; diameter ")
                    .Append(N(terminal.DiameterMetres)).Append(" m; nearest endpoint gap ").Append(N(terminal.NearestEndpointGapMetres))
                    .Append(" m to ").Append(terminal.NearestTerminalId).AppendLine();
            text.AppendLine("Endpoint gap is a geometric endpoint-sphere estimate, not a shortest conductor-to-conductor distance, creepage, clearance or insulation rating.");
            text.AppendLine("Rendered cutaway internals are illustrative. Only retained external body, pin endpoints and actuator dimensions are explicit independent inputs.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Explicit endpoint geometry only; not an insulation qualification.\nterminal,pole,role,exposed_length_m,diameter_m,nearest_terminal,endpoint_gap_m\n");
            foreach(var t in Terminals)
                text.Append(t.TerminalId).Append(',').Append(t.Pole).Append(',').Append(t.ElectricalRole).Append(',').Append(N(t.ExposedLengthMetres))
                    .Append(',').Append(N(t.DiameterMetres)).Append(',').Append(t.NearestTerminalId).Append(',').Append(N(t.NearestEndpointGapMetres)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
