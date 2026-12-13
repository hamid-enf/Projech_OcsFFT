using System;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class DiodeDiffusionNoise
    {
        public ComponentInstanceId Component { get; private set; }
        public double TerminalVoltage { get; private set; }
        public double JunctionVoltage { get; private set; }
        public double CurrentAmperes { get; private set; }
        public double JunctionKelvin { get; private set; }
        public double ForwardCarrierCurrent { get; private set; }
        public double ReverseCarrierCurrent { get; private set; }
        public double TerminalConductance { get; private set; }
        public double JunctionToTerminalFactor { get; private set; }
        public double JunctionShotDensity { get; private set; }
        public double TerminalShotDensity { get; private set; }
        public double SeriesResistorTerminalDensity { get; private set; }
        public static DiodeDiffusionNoise AtBias(DiodeElement diode,DiodeBiasReadback bias)
        {
            if(diode==null||bias==null||diode.Owner!=bias.Component)
                throw new ArgumentException("Diode noise requires matching solved bias identity.");
            var model=diode.Model;
            if(model.Extension!=null) throw new ArgumentException("Diffusion noise does not model avalanche multiplication or optical shot noise; extended junction refused.");
            if(model.Emission.Typ!=1)
                throw new ArgumentException("Diffusion shot-noise model requires ideality n exactly 1; recombination n != 1 is not silently assigned a Fano factor: "+diode.Owner);
            double rs=model.SeriesResistance?.Typ??0;
            double junction=bias.Voltage-bias.Current*rs;
            model.CheckValidity(junction);
            if(model.CriticalVoltage>0&&junction>model.CriticalVoltage)
                throw new ArgumentException("Noise refused above Shockley exponential validity/critical continuation; numerical linear continuation is not carrier physics: "+diode.Owner);
            double reverse=model.SaturationCurrentAt(model.TemperatureKelvin);
            double forward=reverse*Math.Exp(junction/model.Nvt);
            double gj=forward/model.Nvt;
            double denominator=1+rs*gj;
            if(!double.IsFinite(denominator)||denominator<=0||!double.IsFinite(forward)||forward<0||!double.IsFinite(reverse)||reverse<=0)
                throw new ArgumentException("Diode noise carrier currents/series attenuation exceed numeric support.");
            double factor=1/denominator;
            double expected=gj*factor;
            if(!double.IsFinite(expected)||Math.Abs(expected-bias.Conductance)>1e-8*Math.Max(expected,Math.Abs(bias.Conductance)))
                throw new ArgumentException("Solved diode derivative does not match diffusion-region noise transfer.");
            double shot=2*DiodeModel.ElementaryCharge*forward+2*DiodeModel.ElementaryCharge*reverse;
            double terminal=shot*factor*factor;
            double series=4*DiodeModel.Boltzmann*model.TemperatureKelvin*rs*expected*expected;
            if(!double.IsFinite(shot)||!double.IsFinite(terminal)||!double.IsFinite(series)||shot<0||terminal<0||series<0)
                throw new ArgumentException("Nonfinite/negative diode noise density.");
            return new DiodeDiffusionNoise
            {
                Component=diode.Owner,TerminalVoltage=bias.Voltage,JunctionVoltage=junction,CurrentAmperes=bias.Current,
                JunctionKelvin=model.TemperatureKelvin,ForwardCarrierCurrent=forward,ReverseCarrierCurrent=reverse,
                TerminalConductance=expected,JunctionToTerminalFactor=factor,JunctionShotDensity=shot,
                TerminalShotDensity=terminal,SeriesResistorTerminalDensity=series
            };
        }
    }
}
