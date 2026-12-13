using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Snapshot of solved node potentials with their own reference
    /// identity. A local zero is a gauge, never an inferred earth connection.</summary>
    public sealed class OperatingPointReferenceRow
    {
        public NetId Net { get; }
        public NetId Datum { get; }
        public double? LocalVolts { get; }
        public bool IsDatum { get; }
        public bool IsInPrimaryDomain { get; }
        public string Status { get; }
        internal OperatingPointReferenceRow(NetId net,NetId datum,double? volts,bool primary)
        {
            Net=net;
            Datum=datum;
            LocalVolts=volts;
            IsDatum=!datum.IsEmpty&&net==datum;
            IsInPrimaryDomain=primary;
            Status=volts.HasValue?IsDatum?"Numerical local datum, not an earth bond":"Solved relative to the named local datum"
                :"No accepted solved voltage row or local datum for this net; not assumed zero";
        }
    }

    public sealed class OperatingPointReferenceReport
    {
        public IReadOnlyList<OperatingPointReferenceRow> Nodes { get; }
        public int DomainCount { get; }
        public double MatrixResidual { get; }
        public int Iterations { get; }
        public bool ContainsIdealShortSubstitute { get; }
        public string Interpretation { get; }="Simulated static operating point. Local numerical reference choices do not bond independent networks or establish earth/common-mode voltage. Differential voltages between independent domains are withheld. A small mixed-equation matrix residual is not calibrated voltage accuracy, transient settling, electrical safety or manufacturer fidelity. Generator and supply settings are evaluated by the static solver, not replayed as a waveform.";
        private readonly Dictionary<NetId,OperatingPointReferenceRow> _byNet;

        public OperatingPointReferenceReport(OperatingPointResult result,CircuitGraph graph)
        {
            if(result==null||!result.Ok||result.System==null||result.X==null||graph==null)
                throw new ArgumentException("A reference report requires an accepted static solve and its compiled graph.");
            var system=result.System;
            if(result.X.Length!=system.Order||system.NodeRows<0||system.NodeRows>result.X.Length)
                throw new ArgumentException("Accepted solution dimensions do not match the matrix.");
            var solved=new Dictionary<NetId,double>();
            for(int row=0;row<system.NodeRows;row++)
            {
                if(!double.IsFinite(result.X[row])||!solved.TryAdd(system.RowNet[row],result.X[row]))
                    throw new ArgumentException("Accepted static node rows must be unique and finite.");
            }
            MatrixResidual=result.Residual;
            Iterations=result.Iterations;
            ContainsIdealShortSubstitute=system.ContainsIdealShort;
            var domains=system.ReferenceDomains;
            DomainCount=domains?.Count??(graph.Ground==null?0:1);
            var nodes=new List<OperatingPointReferenceRow>();
            _byNet=new Dictionary<NetId,OperatingPointReferenceRow>();
            foreach(var net in graph.Nets)
            {
                NetId datum=domains!=null?domains.DatumOf(net.Id):graph.Ground?.Id??default(NetId);
                double value;
                double? volts=null;
                if(!datum.IsEmpty)
                {
                    if(net.Id==datum) volts=0;
                    else if(solved.TryGetValue(net.Id,out value)) volts=value;
                }
                bool primary=domains==null?!datum.IsEmpty:domains.SameDomain(net.Id,domains.PrimaryDatum);
                var node=new OperatingPointReferenceRow(net.Id,datum,volts,primary);
                nodes.Add(node);
                _byNet.Add(net.Id,node);
            }
            nodes.Sort((a,b)=>string.CompareOrdinal(a.Net.Value,b.Net.Value));
            Nodes=nodes.AsReadOnly();
        }

        public double? VoltageBetween(NetId a,NetId b)
        {
            OperatingPointReferenceRow left,right;
            if(!_byNet.TryGetValue(a,out left)||!_byNet.TryGetValue(b,out right)
                ||!left.LocalVolts.HasValue||!right.LocalVolts.HasValue||left.Datum.IsEmpty||left.Datum!=right.Datum) return null;
            double difference=left.LocalVolts.Value-right.LocalVolts.Value;
            return double.IsFinite(difference)?difference:(double?)null;
        }

        public string Describe(int maximumRows=128)
        {
            if(maximumRows<1||maximumRows>2048) throw new ArgumentException("Reference report display budget must be 1..2048 rows.");
            var text=new StringBuilder("DC OPERATING POINT · SIMULATED\n");
            text.Append(DomainCount).Append(" independent local reference domain(s)\n");
            text.Append("Mixed-equation matrix residual ").Append(N(MatrixResidual)).Append(" · iterations ").Append(Iterations).Append('\n');
            int shown=0;
            foreach(var row in Nodes)
            {
                if(shown++>=maximumRows) break;
                text.Append("  ").Append(row.Net).Append(" − ").Append(row.Datum.IsEmpty?"[no datum]":row.Datum.ToString())
                    .Append(" = ").Append(row.LocalVolts.HasValue?N(row.LocalVolts.Value)+" V":"unavailable")
                    .Append(row.IsDatum?" · LOCAL ZERO":"").Append('\n');
            }
            if(Nodes.Count>maximumRows) text.Append(Nodes.Count-maximumRows).Append(" further net rows omitted from this display; full report export retains them.\n");
            if(ContainsIdealShortSubstitute) text.Append("Finite ideal-short substitute is present; this is not an ideal constraint or a manufacturer-calibrated conductor.\n");
            text.Append(Interpretation).Append('\n');
            return text.ToString();
        }

        public IReadOnlyDictionary<string,string> ExportFiles()
        {
            var csv=new StringBuilder("net,local_datum,local_V,is_local_datum,in_primary_domain,status\n");
            foreach(var row in Nodes)
                csv.Append(Cell(row.Net.Value)).Append(',').Append(Cell(row.Datum.Value)).Append(',')
                    .Append(row.LocalVolts.HasValue?N(row.LocalVolts.Value):"").Append(',').Append(row.IsDatum?"true":"false")
                    .Append(',').Append(row.IsInPrimaryDomain?"true":"false").Append(',').Append(Cell(row.Status)).Append('\n');
            string metadata=JsonSerializer.Serialize(new
            {
                format="Circuit Laboratory static local reference report",formatVersion=1,simulated=true,
                DomainCount,Iterations,
                matrixResidual=double.IsFinite(MatrixResidual)?MatrixResidual:(double?)null,
                ContainsIdealShortSubstitute,Interpretation,
                nodeCount=Nodes.Count,
                physicalTimeSeconds=(double?)null,
                rawTransientSamplesIncluded=false,
                crossDomainVoltageAvailable=false
            },new JsonSerializerOptions {WriteIndented=true});
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>
            {
                {"operating-point-local-potentials.csv",csv.ToString()},
                {"operating-point-reference.json",metadata}
            });
        }

        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
        private static string Cell(string value)
        {
            value=value??"";
            string trimmed=value.TrimStart();
            if(trimmed.Length>0&&"=+-@".IndexOf(trimmed[0])>=0) value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
    }
}
