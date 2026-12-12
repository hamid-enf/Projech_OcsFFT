using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcSensitivityPoint
    {
        public double ParameterValue { get; internal set; }
        public AcPoint? Response { get; internal set; }
        public string Failure { get; internal set; }
    }
    public sealed class AcLocalSensitivityRow
    {
        public AcUncertaintyParameter Parameter { get; internal set; }
        public AcSensitivityPoint Lower { get; internal set; }
        public AcSensitivityPoint Upper { get; internal set; }
        public AcSensitivityPoint HalfLower { get; internal set; }
        public AcSensitivityPoint HalfUpper { get; internal set; }
        public double? MagnitudeSlope { get; internal set; }
        public double? RealSlope { get; internal set; }
        public double? ImaginarySlope { get; internal set; }
        public double? IntervalScaledMagnitudeSlope { get; internal set; }
        public double? RelativeMagnitudeElasticity { get; internal set; }
        public double? StepDisagreement { get; internal set; }
        public double? NormalizedCurvature { get; internal set; }
        public string Stencil { get; internal set; }
        public string Qualification { get; internal set; }
    }
    public sealed class AcLocalSensitivityResult
    {
        public AcPoint Baseline { get; internal set; }
        public IReadOnlyList<AcLocalSensitivityRow> Rows { get; internal set; }
        public IReadOnlyList<string> HeldFixed { get; internal set; }
        public double StepFraction { get; internal set; }
        public double AmbientCelsius { get; internal set; }
        public NetId Measured { get; internal set; }
        public NetId Reference { get; internal set; }
        public int SolveAttempts { get; internal set; }
        public string ExcitationDescription { get; internal set; }
    }
    public static class AcLocalSensitivity
    {
        private static AcSensitivityPoint Evaluate(CircuitGraph graph,AcUncertaintyCatalog catalog,
            IReadOnlyDictionary<string,double> typical,AcUncertaintyParameter parameter,double value,double frequency,double ambient,
            NetId measured,NetId reference,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> drive,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var assignments=new Dictionary<string,double>(typical,StringComparer.Ordinal);
            assignments[parameter.Key]=value;
            var point=new AcSensitivityPoint {ParameterValue=value};
            try
            {
                var circuit=catalog.Instantiate(assignments);
                point.Response=AcUncertaintyCampaign.Solve(graph,circuit,frequency,ambient,measured,reference,drive);
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                point.Failure=ex.Message;
            }
            return point;
        }
        private static bool Finite(double value)
        {
            return double.IsFinite(value);
        }
        private static double? Difference(AcSensitivityPoint a,AcSensitivityPoint b,Func<AcPoint,double> select)
        {
            if(!a.Response.HasValue||!b.Response.HasValue)
                return null;
            double slope=(select(b.Response.Value)-select(a.Response.Value))/(b.ParameterValue-a.ParameterValue);
            return Finite(slope)?slope:(double?)null;
        }
        private static double? Scale(double? value,double scale)
        {
            if(!value.HasValue)
                return null;
            double result=value.Value*scale;
            return Finite(result)?result:(double?)null;
        }
        private static void Summarize(AcLocalSensitivityRow row,AcPoint baseline)
        {
            row.MagnitudeSlope=Difference(row.HalfLower,row.HalfUpper,p=>p.Magnitude);
            row.RealSlope=Difference(row.HalfLower,row.HalfUpper,p=>p.Real);
            row.ImaginarySlope=Difference(row.HalfLower,row.HalfUpper,p=>p.Imaginary);
            double width=row.Parameter.Specification.Max-row.Parameter.Specification.Min;
            row.IntervalScaledMagnitudeSlope=Scale(row.MagnitudeSlope,width);
            if(baseline.Magnitude>0)
                row.RelativeMagnitudeElasticity=Scale(row.MagnitudeSlope,row.Parameter.Specification.Typ/baseline.Magnitude);
            var full=Difference(row.Lower,row.Upper,p=>p.Magnitude);
            if(full.HasValue&&row.MagnitudeSlope.HasValue)
            {
                double norm=Math.Max(Math.Abs(full.Value),Math.Abs(row.MagnitudeSlope.Value));
                row.StepDisagreement=norm==0?0:Math.Abs(full.Value/norm-row.MagnitudeSlope.Value/norm);
            }
            var notes=new List<string>();
            if(row.Lower.Response.HasValue&&row.Upper.Response.HasValue&&row.HalfLower.Response.HasValue&&row.HalfUpper.Response.HasValue)
            {
                double left=row.Lower.Response.Value.Magnitude;
                double right=row.Upper.Response.Value.Magnitude;
                double middle=baseline.Magnitude;
                double dl=row.Parameter.Specification.Typ-row.Lower.ParameterValue;
                double dr=row.Upper.ParameterValue-row.Parameter.Specification.Typ;
                if(dl>0&&dr>0)
                {
                    double chord=(dr/(dl+dr))*left+(dl/(dl+dr))*right;
                    double norm=Math.Max(Math.Max(left,right),middle);
                    if(norm>0)
                        row.NormalizedCurvature=Math.Abs(chord/norm-middle/norm);
                }
            }
            else
                notes.Add("At least one perturbation refused; no replacement or extrapolated value was substituted.");
            if(!row.MagnitudeSlope.HasValue)
                notes.Add("Fine-step magnitude slope undefined (refusal, unresolvable step or numeric overflow).");
            if(row.StepDisagreement.HasValue&&row.StepDisagreement.Value>.1)
                notes.Add("Coarse/fine slope disagreement exceeds 10%; local linear interpretation is step-sensitive.");
            if(!row.RelativeMagnitudeElasticity.HasValue)
                notes.Add("Relative elasticity undefined at zero baseline magnitude or outside finite numeric support.");
            notes.Add("Other parameters held at typical: local derivative estimate, not joint uncertainty attribution or global extrema.");
            row.Qualification=string.Join(" ",notes);
        }
        public static AcLocalSensitivityResult Run(CircuitGraph graph,AcUncertaintyCatalog catalog,double frequency,double ambient,
            NetId measured,NetId reference,double stepFraction=.01,IReadOnlyDictionary<ComponentInstanceId,AcExcitation> excitation=null,
            CancellationToken cancellation=default(CancellationToken))
        {
            if(graph==null||catalog==null)
                throw new ArgumentNullException();
            if(!Finite(stepFraction)||stepFraction<1e-6||stepFraction>.25)
                throw new ArgumentException("Sensitivity step fraction must be within 0.000001..0.25 of each declared interval width.");
            if(!Finite(frequency)||frequency<=0||!Finite(ambient)||ambient<=-273.15)
                throw new ArgumentException("Sensitivity needs finite positive frequency and absolute temperature.");
            cancellation.ThrowIfCancellationRequested();
            var snapshot=new CircuitGraph();
            foreach(var net in graph.Nets)
                snapshot.AddNet(net.Id,net.IsGround);
            var drive=excitation==null?null:new ReadOnlyDictionary<ComponentInstanceId,AcExcitation>(new Dictionary<ComponentInstanceId,AcExcitation>(excitation));
            var typical=catalog.TypicalAssignments();
            var circuit=catalog.Instantiate(typical);
            var compiled=PassiveNetwork.Compile(snapshot,circuit.Elements,circuit.Values,ambient);
            int branches=0;
            foreach(var element in compiled.Elements)
                if(element.Kind==ElementKind.VoltageSource||element.Kind==ElementKind.Inductor)
                    branches++;
            double order=compiled.Graph.Nets.Count+branches+4*catalog.Parameters.Count;
            double work=(1+4.0*catalog.Parameters.Count)*Math.Pow(Math.Max(1,order),3)*(circuit.Diodes.Count>0?100:2);
            if(!Finite(work)||work>2e8)
                throw new ArgumentException("Local sensitivity exceeds conservative dense/topology work budget; reduce varying parameters.");
            var baseline=AcUncertaintyCampaign.Solve(snapshot,circuit,frequency,ambient,measured,reference,drive);
            var rows=new List<AcLocalSensitivityRow>();
            int attempts=1;
            foreach(var parameter in catalog.Parameters)
            {
                cancellation.ThrowIfCancellationRequested();
                var spec=parameter.Specification;
                double width=spec.Max-spec.Min;
                if(!Finite(width)||width<=0)
                    throw new ArgumentException("Sensitivity interval width outside finite positive numeric support: "+parameter.Key);
                double h=stepFraction*width;
                double lo=Math.Max(spec.Min,spec.Typ-h);
                double hi=Math.Min(spec.Max,spec.Typ+h);
                double halfLo=spec.Typ+.5*(lo-spec.Typ);
                double halfHi=spec.Typ+.5*(hi-spec.Typ);
                if(!(hi>lo)||!(halfHi>halfLo)||halfLo==halfHi||
                    (lo<spec.Typ&&halfLo==spec.Typ)||(hi>spec.Typ&&halfHi==spec.Typ))
                    throw new ArgumentException("Sensitivity step is not representable at typical parameter scale: "+parameter.Key);
                var cache=new Dictionary<double,AcSensitivityPoint>();
                cache.Add(spec.Typ,new AcSensitivityPoint {ParameterValue=spec.Typ,Response=baseline});
                AcSensitivityPoint At(double x)
                {
                    AcSensitivityPoint point;
                    if(cache.TryGetValue(x,out point))
                        return point;
                    point=Evaluate(snapshot,catalog,typical,parameter,x,frequency,ambient,measured,reference,drive,cancellation);
                    attempts++;
                    cache.Add(x,point);
                    return point;
                }
                var row=new AcLocalSensitivityRow
                {
                    Parameter=parameter,
                    Lower=At(lo),
                    Upper=At(hi),
                    HalfLower=At(halfLo),
                    HalfUpper=At(halfHi),
                    Stencil=lo==spec.Typ?"forward secant (typical at lower bound)":hi==spec.Typ?"backward secant (typical at upper bound)":
                        Math.Abs((spec.Typ-lo)-(hi-spec.Typ))>h*1e-10?"asymmetric clipped secant":"centered secant"
                };
                Summarize(row,baseline);
                rows.Add(row);
            }
            cancellation.ThrowIfCancellationRequested();
            rows.Sort((a,b)=>
            {
                int orderByEffect=(b.IntervalScaledMagnitudeSlope.HasValue?Math.Abs(b.IntervalScaledMagnitudeSlope.Value):-1)
                    .CompareTo(a.IntervalScaledMagnitudeSlope.HasValue?Math.Abs(a.IntervalScaledMagnitudeSlope.Value):-1);
                return orderByEffect!=0?orderByEffect:string.CompareOrdinal(a.Parameter.Key,b.Parameter.Key);
            });
            return new AcLocalSensitivityResult
            {
                Baseline=baseline,Rows=rows.AsReadOnly(),HeldFixed=catalog.HeldFixed,StepFraction=stepFraction,
                AmbientCelsius=ambient,Measured=measured,Reference=reference,SolveAttempts=attempts,
                ExcitationDescription=AcUncertaintyCampaign.DescribeDrive(drive)
            };
        }
    }
}
