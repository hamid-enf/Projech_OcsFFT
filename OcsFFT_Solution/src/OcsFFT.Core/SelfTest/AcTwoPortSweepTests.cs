using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcTwoPortSweepTests
    {
        private static AcTwoPortSweepReport Sweep(bool validity=false)
        {
            var graph=new CircuitGraph(); var a=new NetId("a"); var b=new NetId("b"); var g=new NetId("g");
            graph.AddNet(a,false); graph.AddNet(b,false); graph.AddNet(g,true);
            var r=NonlinearStorageModelTests.P("R","ohm",100);
            if(validity) r.ValidWithinFrequency(100,500);
            var elements=new[]{new LabElement(new ComponentInstanceId("ra"),ElementKind.Resistor,a,g,r),
                new LabElement(new ComponentInstanceId("rb"),ElementKind.Resistor,b,g,NonlinearStorageModelTests.P("R","ohm",100)),
                new LabElement(new ComponentInstanceId("ab"),ElementKind.Resistor,a,b,NonlinearStorageModelTests.P("R","ohm",100))};
            return AcTwoPortSweep.Run(graph,elements,new ValueMap(),null,100,1000,5,25,new AcPort("a",a,g,25),new AcPort("b",b,g,100));
        }
        public static void Run()
        {
            var report=Sweep();
            bool flat=report.Refused==0&&report.MissingScattering==0&&report.CanExportTouchstone;
            var reference=report.Points[0].Network;
            foreach(var point in report.Points)
                flat&=(point.Network.Z21-reference.Z21).Magnitude<1e-10&&point.MaximumScatteringSingularValue.HasValue&&point.MaximumScatteringSingularValue.Value<1;
            SelfTestHost.Check(flat,"two-port sweep: resistor bridge remains frequency-flat, reciprocal and non-amplifying across actual basis solves");
            string text; var culture=CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture=new CultureInfo("sv-SE"); text=report.ToTouchstone2(); }
            finally { CultureInfo.CurrentCulture=culture; }
            var parsed=TouchstoneTwoPortReader.Read(text);
            bool same=parsed.Points.Count==5&&parsed.Reference1Ohms==25&&parsed.Reference2Ohms==100;
            for(int i=0;i<parsed.Points.Count;i++)
                same&=parsed.Points[i].FrequencyHz==report.Points[i].FrequencyHz&&parsed.Points[i].S21==report.Points[i].Network.S21.Value&&parsed.Points[i].S12==report.Points[i].Network.S12.Value;
            SelfTestHost.Check(same&&text.Contains("[Two-Port Data Order] 21_12"),"Touchstone: exact invariant RI round trip retains unequal references and correct column order");
            var incompleteReport=Sweep(true); bool refused=false;
            try { incompleteReport.ToTouchstone2(); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(incompleteReport.Refused>0&&!incompleteReport.CanExportTouchstone&&refused&&incompleteReport.ToCsv().Contains("refused"),
                "two-port sweep: out-of-validity frequencies remain diagnostics and block whole standard export, not silently dropped");
            refused=false;
            try { TouchstoneTwoPortReader.Read(text.Replace("Hz S RI","GHz S DB")); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"Touchstone inspector refuses unsupported units/format rather than interpreting dB as linear complex data");
            refused=false;
            try { TouchstoneTwoPortReader.Read(text.Replace("[End]","")); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"Touchstone inspector requires explicit complete data/end state");
            var synthetic=new AcTwoPortReport {S11=Complex.Zero,S12=new Complex(2,0),S21=new Complex(.5,0),S22=Complex.Zero};
            SelfTestHost.Check(Math.Abs(AcTwoPortSweep.ScatteringNorm(synthetic).Value-2)<1e-12,
                "two-port diagnostics: max S singular value detects amplification not visible from only forward transmission");
        }
    }
}
