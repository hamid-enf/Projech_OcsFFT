using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class TwoPortReferenceComparisonTests
    {
        private static AcPort Port(string net)=>new AcPort(net,new NetId(net),new NetId("g"),50);
        private static AcTwoPortSweepReport Model(double first=100,double second=400,Complex? s21=null)
        {
            var a=Port("a"); var b=Port("b"); var rows=new List<AcTwoPortSweepPoint>();
            foreach(double f in new[]{first,second}) rows.Add(new AcTwoPortSweepPoint
            {
                FrequencyHz=f,Network=new AcTwoPortReport {FrequencyHz=f,Port1=a,Port2=b,S11=Complex.Zero,S12=Complex.Zero,S21=s21??Complex.One,S22=Complex.Zero}
            });
            return new AcTwoPortSweepReport {Port1=a,Port2=b,Points=rows.AsReadOnly()};
        }
        private static TouchstoneTwoPortData Reference(Complex? first=null,Complex? second=null,double r=50)
        {
            return new TouchstoneTwoPortData {Reference1Ohms=r,Reference2Ohms=50,Points=new List<TouchstoneTwoPortPoint>
            {
                new TouchstoneTwoPortPoint {FrequencyHz=100,S21=first??Complex.One},
                new TouchstoneTwoPortPoint {FrequencyHz=400,S21=second??Complex.One}
            }.AsReadOnly()};
        }
        public static void Run()
        {
            var report=TwoPortReferenceComparison.Compare(Model(),Reference(),new TwoPortComparisonOptions(0,0),"exact fixture");
            SelfTestHost.Check(report.Within==2&&report.Outside==0&&report.Indeterminate==0&&report.MaximumComplexError==0,
                "S comparison: exact reference accepts inclusive zero tolerance; zero-S entries do not invent relative/phase errors");
            var stats=TwoPortComparisonStatistics.Summarize(report);
            SelfTestHost.Check(stats[0].RootMeanSquaredComplexError==0&&stats[0].MaximumToleranceRatio==0,
                "S comparison: exact zero-error/zero-allowed ratio is well-defined zero, without treating a nonzero mismatch as finite");
            report=TwoPortReferenceComparison.Compare(Model(s21:new Complex(1.2,0)),Reference(),new TwoPortComparisonOptions(.01,.05),"mismatch");
            SelfTestHost.Check(report.Outside==2&&report.Within==0&&Math.Abs(report.MaximumComplexError.Value-.2)<1e-12
                &&report.Points[0].Entries[2].WithinTolerance==false,"S comparison: full complex error uses explicit absolute-plus-relative criterion, not only magnitude/phase display");
            report=TwoPortReferenceComparison.Compare(Model(200,400),Reference(new Complex(0,0),new Complex(2,0)),new TwoPortComparisonOptions(0,0),"no interpolation");
            SelfTestHost.Check(report.Indeterminate==1,"S comparison: unmatched frequency remains indeterminate by default, not silently interpolated");
            report=TwoPortReferenceComparison.Compare(Model(200,400),Reference(new Complex(0,0),new Complex(2,0)),new TwoPortComparisonOptions(0,0,true,4),"explicit interpolation");
            SelfTestHost.Check(report.Interpolated==1&&report.Points[0].Match.Interpolated&&report.Points[0].Entries[2].AbsoluteComplexError<1e-12,
                "S comparison: explicit complex RI versus log-frequency interpolation gives midpoint at geometric frequency and preserves bracket metadata");
            report=TwoPortReferenceComparison.Compare(Model(200,400),Reference(),new TwoPortComparisonOptions(.01,.05,true,2),"sparse gap");
            SelfTestHost.Check(report.Indeterminate==1&&report.Points[0].Failure.Contains("sparse gap"),"S comparison: wide reference gaps are not bridged despite interpolation opt-in");
            double angle=179*Math.PI/180;
            report=TwoPortReferenceComparison.Compare(Model(s21:Complex.FromPolarCoordinates(1,-angle)),Reference(Complex.FromPolarCoordinates(1,angle),Complex.FromPolarCoordinates(1,angle)),
                new TwoPortComparisonOptions(.1,0),"phase wrap");
            SelfTestHost.Check(Math.Abs(report.Points[0].Entries[2].WrappedPhaseDifferenceDegrees.Value-2)<1e-10,
                "S comparison: phase diagnostic wraps branch cut to signed two-degree difference, not 358 degrees");
            bool refused=false;
            try { TwoPortReferenceComparison.Compare(Model(),Reference(r:75),new TwoPortComparisonOptions(.1,0),"different references"); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"S comparison: unequal reference normalization refuses rather than comparing incompatible S entries");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); refused=false;
            try { TwoPortReferenceComparison.Compare(Model(),Reference(),new TwoPortComparisonOptions(.1,0),"cancelled",cancel.Token); } catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"S comparison: cancellation returns no partial report");
            SelfTestHost.Check(report.ToCsv().Contains("allowed_error")&&report.ToText().Contains("NOT CALIBRATION"),"S comparison export retains thresholds and non-calibration interpretation");
        }
    }
}
