using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentedResponsePoint
    {
        public double Hertz { get; }
        public Complex Transfer { get; }
        public string Unit { get; }
        public double Magnitude => Transfer.Magnitude;
        public double PhaseDegrees => Math.Atan2(Transfer.Imaginary,Transfer.Real)*180/Math.PI;
        public InstrumentedResponsePoint(double hertz,Complex transfer,string unit)
        {
            InstrumentedInputs.Range(hertz,0,1e10,"Characterization frequency");
            if(!double.IsFinite(transfer.Real)||!double.IsFinite(transfer.Imaginary)||string.IsNullOrWhiteSpace(unit)) throw new ArgumentException("Finite dimensional transfer required.");
            Hertz=hertz;
            Transfer=transfer;
            Unit=unit;
        }
    }
    public static class InstrumentedCharacterization
    {
        private static double TemperatureEquilibrium(InstrumentedExperiment e,double ambient)
        {
            var p=e.Model;
            var f=e.Fixture;
            var m=e.Temperature;
            if(m.MaximumPowerSlope(f["sourceV"],f["seriesR"])>=p["thermalConductance"]) throw new InvalidOperationException("Unique static sensor thermal equilibrium is not certified by the conservative slope bound; transient history may still be supported.");
            double Residual(double kelvin)
            {
                double r=m.Resistance(kelvin),i=f["sourceV"]/(f["seriesR"]+r);
                return p["thermalConductance"]*(kelvin-ambient)-i*i*r;
            }
            double t=InstrumentedNumerics.Root(Residual,p["minimumKelvin"],p["maximumKelvin"]);
            m.DividerCurrent(f["sourceV"],f["seriesR"],t);
            return t;
        }
        public static InstrumentedResponsePoint Response(InstrumentedExperiment e,double hertz)
        {
            if(e==null) throw new ArgumentNullException(nameof(e));
            InstrumentedInputs.Range(hertz,0,1e10,"Small-signal frequency");
            var p=e.Model;
            var f=e.Fixture;
            Complex s=new Complex(0,2*Math.PI*hertz),transfer;
            string unit;
            if(e.Temperature!=null)
            {
                double t=TemperatureEquilibrium(e,f["ambientLow"]),r=e.Temperature.Resistance(t),dr=e.Temperature.Derivative(t);
                double source=f["sourceV"],series=f["seriesR"];
                double dPower=source*source*dr*(series-r)/Math.Pow(series+r,3);
                double dVolts=source*series*dr/Math.Pow(series+r,2);
                transfer=dVolts*p["thermalConductance"]/(p["thermalConductance"]-dPower+s*p["heatCapacity"]);
                unit="V/K ambient";
            }
            else if(e.Photodiode!=null)
            {
                double bias=f["biasV"];
                // Solve in junction coordinates: (bias + limit) - bias can
                // round outside the declared voltage support at either endpoint.
                double Residual(double junction) => (junction+bias)/f["loadR"]+e.Photodiode.TrialCurrent(junction,0);
                double junctionVolts=InstrumentedNumerics.Root(Residual,-p["maximumReverseV"],p["maximumForwardV"]);
                e.Photodiode.ConductiveCurrent(junctionVolts,0);
                double g=e.Photodiode.Conductance(junctionVolts);
                transfer=p["responsivity"]/((1+s*p["collectionTau"])*(1/f["loadR"]+g+s*p["junctionC"]));
                unit="V/W incident";
            }
            else if(e.Hall!=null)
            {
                double unclipped=f["supplyV"]*(p["offsetFraction"]+p["sensitivity"]*f["fieldLow"]);
                if(unclipped<=p["outputHeadroom"]||unclipped>=f["supplyV"]-p["outputHeadroom"]) throw new InvalidOperationException("Hall operating point is clipped; no fictitious linear sensitivity returned.");
                transfer=f["supplyV"]*p["sensitivity"]/((1+s*p["responseTau"])*(1+p["outputOhms"]/f["loadR"]+s*p["outputOhms"]*f["outputC"]));
                unit="V/T";
            }
            else if(e.Amplifier!=null)
            {
                double rin=p["inputOhms"],ro=p["outputOhms"];
                double plusAttenuation=rin/(rin+f["plusSourceR"]);
                double cm=1/Math.Pow(10,p["cmrrDb"]/20);
                Complex gain=e.Amplifier.Gain/(1+s*e.Amplifier.FirstTau);
                if(e.Amplifier.SecondTau>0) gain/=1+s*e.Amplifier.SecondTau;
                Complex outputAdmittance=1/f["loadR"]+s*f["outputC"];
                if(e.Family==InstrumentedFamily.HighSpeedAmplifier)
                {
                    double rs=f["groundR"]+f["minusSourceR"],rf=f["feedbackR"];
                    double beta=(1/rf)/(1/rf+1/rs+1/rin);
                    double feedbackAdmittance=(1-beta)/rf;
                    transfer=gain*(1+cm*.5)*plusAttenuation/(1+ro*(outputAdmittance+feedbackAdmittance)+gain*(1-cm*.5)*beta);
                }
                else transfer=gain*(1+cm*.5)*plusAttenuation/(1+ro*outputAdmittance);
                unit="V/V plus-source perturbation";
            }
            else throw new InvalidOperationException("No small-signal transfer is declared for this switched/thermal power construction.");
            return new InstrumentedResponsePoint(hertz,transfer,unit);
        }
        public static IReadOnlyList<InstrumentedResponsePoint> Sweep(InstrumentedExperiment e,double firstHz,double lastHz,int count)
        {
            InstrumentedInputs.Range(firstHz,1e-6,1e10,"First logarithmic frequency");
            InstrumentedInputs.Range(lastHz,firstHz,1e10,"Last logarithmic frequency");
            if(count<2||count>2000) throw new ArgumentException("Two to two thousand deterministic frequency samples supported.");
            var result=new List<InstrumentedResponsePoint>();
            double logFirst=Math.Log(firstHz),span=Math.Log(lastHz)-logFirst;
            for(int i=0;i<count;i++) result.Add(Response(e,i==count-1?lastHz:Math.Exp(logFirst+span*i/(count-1))));
            return result.AsReadOnly();
        }
        public static string SweepCsv(InstrumentedExperiment e,double firstHz,double lastHz,int count)
        {
            var response=Sweep(e,firstHz,lastHz,count);
            var text=new StringBuilder("# Linearized educational law, not manufacturer AC data, stability proof or finite-amplitude response.\nfrequency_Hz,real,imaginary,magnitude,phase_degrees,unit\n");
            foreach(var point in response)
                text.AppendLine(N(point.Hertz)+","+N(point.Transfer.Real)+","+N(point.Transfer.Imaginary)+","+N(point.Magnitude)+","+N(point.PhaseDegrees)+",\""+point.Unit+"\"");
            return text.ToString();
        }
        public static string DcReport(InstrumentedExperiment e)
        {
            if(e==null) throw new ArgumentNullException(nameof(e));
            var text=new StringBuilder("Educational construction DC characterization. These are explicitly assumed laws, not manufacturer measurements.\n");
            var p=e.Model;
            var f=e.Fixture;
            if(e.Temperature!=null)
            {
                foreach(double ambient in new[] {f["ambientLow"],f["ambientHigh"]}.Distinct())
                {
                    double kelvin=TemperatureEquilibrium(e,ambient),r=e.Temperature.Resistance(kelvin),i=e.Temperature.DividerCurrent(f["sourceV"],f["seriesR"],kelvin);
                    text.AppendLine("ambient_K="+N(ambient)+"; element_K="+N(kelvin)+"; self_heating_K="+N(kelvin-ambient)+"; R_ohm="+N(r)+"; actual_A="+N(i));
                }
            }
            else if(e.Regulator!=null)
            {
                foreach(double input in new[] {f["inputLow"],f["inputHigh"]}.Distinct())
                {
                    foreach(bool shutdown in new[] {false,true})
                    {
                        double Residual(double candidate) => candidate/f["loadR"]+candidate/p["offOhms"]-e.Regulator.PassCurrent(input,candidate,shutdown);
                        double output=InstrumentedNumerics.Root(Residual,0,p["maximumOutputV"]);
                        double current=e.Regulator.PassCurrent(input,output,shutdown),watts=e.Regulator.PassHeat(input,output,current);
                        double kelvin=f["ambientK"]+watts*p["thermalResistance"];
                        bool supported=kelvin>=p["minimumKelvin"]&&kelvin<=p["maximumKelvin"];
                        bool consistent=supported&&e.Regulator.NextShutdown(shutdown,kelvin)==shutdown;
                        text.AppendLine("input_V="+N(input)+"; assumed_shutdown="+shutdown+"; output_V="+N(output)+"; current_A="+N(current)+"; junction_K="+N(kelvin)+"; supported_static_state="+consistent);
                    }
                }
                text.AppendLine("If neither thermal mode is self-consistent there is no declared static equilibrium: use the transient hysteresis fixture, not an averaged invented output.");
            }
            else if(e.Connector!=null)
            {
                for(int index=0;index<e.Connector.Paths.Count;index++)
                {
                    int i=index;
                    var path=e.Connector.Paths[i];
                    double external=f["sourceR"]+f["loadR"],source=f["sourceV"],depth=p["fullEngagement"];
                    double slope=source*source*e.Connector.ResistanceSlope(i,p["minimumEngagement"],true)/(external*external);
                    if(slope>=path.AmbientConductance) throw new InvalidOperationException("Connector DC thermal uniqueness bound not satisfied.");
                    double Residual(double t)
                    {
                        double r=e.Connector.Resistance(i,t,depth,true),current=source/(external+r);
                        return path.AmbientConductance*(t-f["ambientK"])-current*current*r;
                    }
                    double kelvin=InstrumentedNumerics.Root(Residual,p["minimumKelvin"],p["maximumKelvin"]);
                    double amps=e.Connector.Current(i,source,external,kelvin,depth,true);
                    text.AppendLine(path.Id+"; full_engagement_K="+N(kelvin)+"; actual_A="+N(amps)+"; load_V="+N(amps*f["loadR"]));
                }
            }
            else if(e.Buck!=null)
            {
                text.AppendLine("PWM buck has no declared static DC replacement. Solve the actual switched L/R/C fixture and inspect retained cycle ripple and signed energy history.");
                text.AppendLine("Duty is sampled and held per cycle; a target/input ratio alone is not the implemented conversion law.");
                text.AppendLine("Input source is explicitly regenerative, common return is GND, EN is held logically high. Gate-drive/EN current is outside this macro model.");
            }
            else
            {
                var dc=Response(e,0);
                text.AppendLine("Local assumed-law DC differential transfer="+N(dc.Transfer.Real)+" "+dc.Unit);
                text.AppendLine("Not a finite-amplitude DC output or proof that input/output clipping/current limits remain inactive.");
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
