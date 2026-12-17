using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcTwoPortSweepPoint
    {
        public double FrequencyHz { get; internal set; }
        public AcTwoPortReport Network { get; internal set; }
        public string Failure { get; internal set; }
        public double? MaximumScatteringSingularValue { get; internal set; }
        public string Qualification { get; internal set; }
    }
    public sealed partial class AcTwoPortSweepReport
    {
        public AcPort Port1 { get; internal set; }
        public AcPort Port2 { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public IReadOnlyList<AcTwoPortSweepPoint> Points { get; internal set; }
        public int Refused { get; internal set; }
        public int MissingScattering { get; internal set; }
        public double? WorstScatteringSingularValue { get; internal set; }
        public double? WorstScatteringFrequencyHz { get; internal set; }
        public double? MinimumHermitianEigenvalueOhms { get; internal set; }
        public double? MaximumReciprocityMismatch { get; internal set; }
        public bool CanExportTouchstone=>Refused==0&&MissingScattering==0&&Points!=null&&Points.Count>=2;
    }
    public static class AcTwoPortSweep
    {
        private static bool Finite(Complex value)=>double.IsFinite(value.Real)&&double.IsFinite(value.Imaginary)&&double.IsFinite(value.Magnitude);
        internal static double? ScatteringNorm(AcTwoPortReport report)
        {
            if(report==null||!report.S11.HasValue||!report.S12.HasValue||!report.S21.HasValue||!report.S22.HasValue)
                return null;
            var a=report.S11.Value; var b=report.S12.Value; var c=report.S21.Value; var d=report.S22.Value;
            if(!Finite(a)||!Finite(b)||!Finite(c)||!Finite(d))
                return null;
            double scale=Math.Max(Math.Max(a.Magnitude,b.Magnitude),Math.Max(c.Magnitude,d.Magnitude));
            if(scale==0)
                return 0;
            a/=scale; b/=scale; c/=scale; d/=scale;
            double aa=a.Magnitude*a.Magnitude+c.Magnitude*c.Magnitude;
            double bb=b.Magnitude*b.Magnitude+d.Magnitude*d.Magnitude;
            var off=Complex.Conjugate(a)*b+Complex.Conjugate(c)*d;
            double mean=.5*aa+.5*bb;
            double difference=.5*aa-.5*bb;
            double eigen=mean+new Complex(difference,off.Magnitude).Magnitude;
            double result=scale*Math.Sqrt(Math.Max(0,eigen));
            return double.IsFinite(result)?result:(double?)null;
        }
        public static AcTwoPortSweepReport Run(CircuitGraph graph,IList<LabElement> primitives,ValueMap values,IList<DiodeElement> diodes,
            double start,double stop,int points,double ambient,AcPort port1,AcPort port2,CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||primitives==null||values==null||port1==null||port2==null)
                throw new ArgumentNullException();
            if(!double.IsFinite(ambient)||ambient<=-273.15)
                throw new ArgumentException("Two-port sweep needs positive finite absolute temperature.");
            cancellation.ThrowIfCancellationRequested();
            var grid=AcBandMask.Grid(start,stop,points);
            var snapshot=new CircuitGraph();
            foreach(var net in graph.Nets)
                snapshot.AddNet(net.Id,net.IsGround);
            var elements=new List<LabElement>(primitives);
            var junctions=diodes==null?new List<DiodeElement>():new List<DiodeElement>(diodes);
            var captured=new ValueMap();
            foreach(var id in values.Ids)
            {
                PartValue value;
                if(values.TryGet(id,out value))
                    captured.Set(id,new PartValue(value.Primary,value.Source,value.SeriesResistance,value.Passive,value.SourceDefinition,value.Junction,value.Magnetic,value.Potentiometer));
            }
            var physical=PassiveNetwork.Compile(snapshot,elements,captured,ambient);
            int branches=0;
            foreach(var element in physical.Elements)
                if(element.Kind==ElementKind.VoltageSource||element.Kind==ElementKind.Inductor)
                    branches++;
            double order=Math.Max(1,physical.Graph.Nets.Count+branches);
            double work=grid.Count*Math.Pow(order,3)*(junctions.Count>0?104:4);
            if(!double.IsFinite(work)||work>2e8)
                throw new ArgumentException("Two-port sweep whole-band dense/bias work budget exceeded; reduce frequencies or circuit size.");
            var result=new AcTwoPortSweepReport {Port1=port1,Port2=port2,AmbientCelsius=ambient};
            var rows=new List<AcTwoPortSweepPoint>();
            // VH-06: compile and DC-bias ONCE for the whole grid. The bias
            // solve does not depend on frequency, so repeating it at every
            // point was the dominant cost of a nonlinear two-port sweep; the
            // LabElement/biased network it returns is immutable, so one
            // preparation serves every frequency. If preparation itself is
            // refused, fall back to the original per-frequency path so every
            // row reports exactly the refusal it always did.
            AcTwoPort.AcTwoPortPreparation prepared=null;
            try { prepared=AcTwoPort.Prepare(snapshot,elements,captured,junctions,ambient,port1,port2,cancellation); }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            { prepared=null; }
            foreach(double frequency in grid)
            {
                cancellation.ThrowIfCancellationRequested();
                var row=new AcTwoPortSweepPoint {FrequencyHz=frequency};
                try
                {
                    row.Network=prepared==null
                        ? AcTwoPort.Run(snapshot,elements,captured,junctions,frequency,ambient,port1,port2,cancellation)
                        : AcTwoPort.RunPrepared(prepared,frequency,ambient,port1,port2,cancellation);
                    row.MaximumScatteringSingularValue=ScatteringNorm(row.Network);
                    if(!row.Network.S11.HasValue||!row.Network.S12.HasValue||!row.Network.S21.HasValue||!row.Network.S22.HasValue)
                    {
                        result.MissingScattering++;
                        row.Qualification="Z solved but S unavailable; standard network export of the entire sweep is refused.";
                    }
                    else
                        row.Qualification="Sampled frequency only; S norm is not broadband stability/causality certification.";
                    if(row.MaximumScatteringSingularValue.HasValue&&(!result.WorstScatteringSingularValue.HasValue||row.MaximumScatteringSingularValue.Value>result.WorstScatteringSingularValue.Value))
                    {
                        result.WorstScatteringSingularValue=row.MaximumScatteringSingularValue;
                        result.WorstScatteringFrequencyHz=frequency;
                    }
                    double eigen=row.Network.MinimumHermitianEigenvalueOhms;
                    if(!result.MinimumHermitianEigenvalueOhms.HasValue||eigen<result.MinimumHermitianEigenvalueOhms.Value)
                        result.MinimumHermitianEigenvalueOhms=eigen;
                    var mismatch=row.Network.RelativeReciprocityMismatch;
                    if(mismatch.HasValue&&(!result.MaximumReciprocityMismatch.HasValue||mismatch.Value>result.MaximumReciprocityMismatch.Value))
                        result.MaximumReciprocityMismatch=mismatch;
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
                {
                    result.Refused++;
                    row.Network=null;
                    row.Failure=ex.Message;
                    row.Qualification="No substitute response; frequency retained in diagnostic CSV. No interpolation across refusal.";
                }
                rows.Add(row);
            }
            cancellation.ThrowIfCancellationRequested();
            result.Points=rows.AsReadOnly();
            return result;
        }
    }
}
