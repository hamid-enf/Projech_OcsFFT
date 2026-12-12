using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class DiodeDiffusionNoiseTests
    {
        private static ParameterSpec P(string n,string u,double x)=>NonlinearStorageModelTests.P(n,u,x);
        private static DiodeElement Diode(double rs=0,double n=1)
        {
            return new DiodeElement(new ComponentInstanceId("d"),new NetId("n"),new NetId("g"),
                new DiodeModel(P("Is","A",1e-6),P("n","",n),rs>0?P("Rs","ohm",rs):null,298.15,298.15));
        }
        private static DiodeDiffusionNoise At(DiodeElement diode,double voltage)
        {
            double conductance; double current=diode.Model.Current(voltage,out conductance);
            return DiodeDiffusionNoise.AtBias(diode,new DiodeBiasReadback(diode,voltage,current,conductance));
        }
        public static void Run()
        {
            var ideal=At(Diode(),0);
            double expected=4*DiodeModel.ElementaryCharge*1e-6;
            SelfTestHost.Check(Math.Abs(ideal.JunctionShotDensity/expected-1)<1e-12&&ideal.CurrentAmperes==0&&ideal.TerminalShotDensity>0,
                "diffusion noise: zero net current retains bidirectional carrier noise, not the incorrect zero from 2q|Inet|");
            // Exact-origin series solve regression: no tolerance-sized current
            // may turn a true equilibrium bias into a merely near-zero bias.
            foreach (double rs in new[] { .01, 50.0, 1e6 })
                foreach (double emission in new[] { 1.0, 2.0 })
                {
                    var model = Diode(rs, emission).Model;
                    double current = model.Current(0, out double conductance);
                    double gj = model.SaturationCurrentAt(model.TemperatureKelvin) / model.Nvt;
                    double terminal = gj / (1 + rs * gj);
                    SelfTestHost.Check(current == 0 && Math.Abs(conductance / terminal - 1) < 1e-14,
                        "diode series solve: exact zero-terminal bias has exact zero current and shielded analytic tangent");
                    foreach (double voltage in new[] { -1e-6, 1e-6 })
                    {
                        double nonzero = model.Current(voltage, out double localConductance);
                        SelfTestHost.Check(nonzero * voltage > 0 && localConductance > 0 &&
                            Math.Abs(nonzero / (terminal * voltage) - 1) < 1e-4,
                            "diode series solve: nearby nonzero bias is not snapped to the equilibrium special case");
                    }
                }
            var series=At(Diode(50),0);
            double equilibrium=4*DiodeModel.Boltzmann*298.15*series.TerminalConductance;
            SelfTestHost.Check(Math.Abs((series.TerminalShotDensity+series.SeriesResistorTerminalDensity)/equilibrium-1)<1e-12,
                "diffusion noise: junction attenuation plus internal Rs thermal source obeys equilibrium 4kT terminal conductance identity");
            var forward=At(Diode(),.1);
            SelfTestHost.Check(Math.Abs(forward.JunctionShotDensity/(2*DiodeModel.ElementaryCharge*(forward.ForwardCarrierCurrent+forward.ReverseCarrierCurrent))-1)<1e-12,
                "diffusion noise: forward and reverse streams add as independent one-sided shot spectra");
            bool refused=false; try { At(Diode(n:2),0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"diffusion noise: non-unity ideality refuses instead of inventing recombination noise calibration");
            var diode=Diode(); refused=false;
            try { At(diode,diode.Model.CriticalVoltage+.01); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"diffusion noise: numerical critical-voltage continuation is not extrapolated as exponential carrier physics");
            var graph=new CircuitGraph(); var node=new NetId("n"); var ground=new NetId("g"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var resistor=new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,node,ground,P("R","ohm",1000));
            var report=DiffusionNoiseSpectrum.Integrate(graph,new[]{resistor},new ValueMap(),new[]{Diode(50)},100,1000,5,25,node,ground);
            double g=report.Diodes[0].TerminalConductance;
            double expectedVariance=4*DiodeModel.Boltzmann*298.15/(.001+g)*900;
            SelfTestHost.Check(Math.Abs(report.Variance/expectedVariance-1)<1e-8&&report.Contributions.Count==3&&report.SourceSpectra.Count==3,
                "combined noise: equilibrium diode parallel resistor reproduces analytic Johnson equivalent without double-counting diode tangent or internal Rs");
            double sum=0; foreach(var source in report.SourceSpectra) sum+=source.IntegratedVariance;
            SelfTestHost.Check(Math.Abs(sum/report.Variance-1)<1e-12&&report.ToCsv().Contains("junction_shot_A2_per_Hz")&&report.ToText().Contains("NOT used near equilibrium"),
                "diffusion noise ledger: per-source spectra close to integrated total and qualified carrier assumptions survive export");
            var ledger=new NoiseSpectrumLedger();
            ledger.Append(100,new[]{new CircuitNoiseRow {Primitive=new ComponentInstanceId("a"),Model="source",OutputPowerDensity=1}}); refused=false;
            try { ledger.Append(200,new[]{new CircuitNoiseRow {Primitive=new ComponentInstanceId("b"),Model="source",OutputPowerDensity=1}}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused&&ledger.PointCount==1,"noise ledger: source identity changes refuse before partial attribution append");
        }
    }
}
