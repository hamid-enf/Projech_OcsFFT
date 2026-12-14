using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpDifferentialWitness
    {
        public string Path { get; }
        public string Output { get; }
        public string Variable { get; }
        public string Unit { get; }
        public double Analytic { get; }
        public double Central { get; }
        public double Probe { get; }
        public double AbsoluteResidual => Math.Abs(Analytic-Central);
        internal PumpDifferentialWitness(string path,string output,string variable,string unit,double analytic,double central,double probe)
        {
            Path=path;
            Output=output;
            Variable=variable;
            Unit=unit;
            Analytic=analytic;
            Central=central;
            Probe=probe;
        }
    }
    public sealed class ChargePumpDifferentialReview
    {
        public IReadOnlyList<PumpDifferentialWitness> Witnesses { get; }
        public double Seconds { get; }
        public ChargePumpPhase Phase { get; }
        public ChargePumpDifferentialReview(PhysicalAssemblyRun run,string component,int index,double voltageProbe,double thermalProbe)
        {
            if(run==null||index<1||index>=run.Samples.Count||!double.IsFinite(voltageProbe)||voltageProbe<=0||voltageProbe>1||!double.IsFinite(thermalProbe)||thermalProbe<=0||thermalProbe>10)
                throw new ArgumentException("Actual accepted pump endpoint and explicit positive bounded central probes required.");
            var part=run.Document.Components.Single(item=>item.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual independent pump required.");
            var p=new ChargePumpInterval(run,component,index);
            model.RequireKelvin(p.Kelvin+thermalProbe);
            model.RequireKelvin(p.Kelvin-thermalProbe);
            var rows=new List<PumpDifferentialWitness>();
            foreach(var path in p.Paths)
            {
                if(Math.Abs(path.Volts)+voltageProbe>model.V("maximumPathVolts")) throw new ArgumentException("Independent central path voltage probe leaves actual pump support.");
                double resistance=path.Ohms;
                double factor=1+model.V("switchAlpha")*(p.Kelvin-model.V("referenceKelvin"));
                double dRdT=path.Active?model.V("onOhms")*model.V("switchAlpha"):0;
                double dIdT=-path.Volts*dRdT/(resistance*resistance);
                double I(double volts,double kelvin)
                {
                    double r=path.Active?model.V("onOhms")*(1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin"))):model.V("offOhms");
                    return volts/r;
                }
                double Heat(double volts,double kelvin) => volts*I(volts,kelvin);
                double C(Func<double,double> law,double value,double probe) => (law(value+probe)-law(value-probe))/(2*probe);
                rows.Add(new PumpDifferentialWitness(path.Id,"current","voltage","A/V",1/resistance,C(v=>I(v,p.Kelvin),path.Volts,voltageProbe),voltageProbe));
                rows.Add(new PumpDifferentialWitness(path.Id,"current","temperature","A/K",dIdT,C(t=>I(path.Volts,t),p.Kelvin,thermalProbe),thermalProbe));
                rows.Add(new PumpDifferentialWitness(path.Id,"heat","voltage","W/V",2*path.Volts/resistance,C(v=>Heat(v,p.Kelvin),path.Volts,voltageProbe),voltageProbe));
                rows.Add(new PumpDifferentialWitness(path.Id,"heat","temperature","W/K",path.Volts*dIdT,C(t=>Heat(path.Volts,t),p.Kelvin,thermalProbe),thermalProbe));
                if(path.Active&&factor<=0) throw new ArgumentException("No derivative is defined for an unsupported nonpositive path resistance.");
            }
            Seconds=p.End;
            Phase=p.Phase;
            Witnesses=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent local pump path differential reconstruction\n");
            text.AppendLine("Actual endpoint "+N(Seconds)+" s; interval-used frozen phase "+Phase);
            foreach(var p in Witnesses)
                text.AppendLine(p.Path+" d("+p.Output+")/d("+p.Variable+") | analytic "+N(p.Analytic)+" | central "+N(p.Central)+" "+p.Unit+" | absolute residual "+N(p.AbsoluteResidual)+" | probe "+N(p.Probe));
            text.AppendLine("Independent central laws are reconstructed from explicit selected R(T)/off resistance and actual differential voltage, not by calling the stamp. All paths remain visible, including off leakage. Probes keep phase frozen and refuse model support escape. They are infinitesimal local constitutive checks, not derivative of oscillator timing, startup, UVLO, charge-transfer cycle map, averaged pump impedance or a dynamic MAIN rerun. A numerical residual is not an executed regression pass or a calibrated manufacturer tolerance.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("path,output,variable,unit,analytic,central,probe,absolute_residual\n");
            foreach(var p in Witnesses)
                text.AppendLine(string.Join(",",p.Path,p.Output,p.Variable,p.Unit,N(p.Analytic),N(p.Central),N(p.Probe),N(p.AbsoluteResidual)));
            return text.ToString();
        }
    }
}
