using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerRectifierSettings
    {
        public int Winding { get; }
        public double LoadResistanceOhms { get; }
        public double ReservoirFarads { get; }
        public double NegativeReferenceOhms { get; }
        public double DiodeSaturationAmps { get; }
        public double DiodeEmission { get; }
        public double DiodeSeriesOhms { get; }
        public double MinimumDiodeVolts { get; }
        public double MaximumDiodeVolts { get; }
        public TransformerRectifierSettings(int winding,double loadResistance,double reservoir,double negativeReference,double saturationAmps,double emission,double seriesOhms,double minimumDiodeVolts,double maximumDiodeVolts)
        {
            if(winding<0||winding>2) throw new ArgumentException("Explicit rectified winding index required.");
            Bound(loadResistance,.1,1e9,"rectifier load resistance");
            Bound(reservoir,1e-12,.1,"reservoir capacitance");
            Bound(negativeReference,1e3,1e12,"negative-output reference resistor");
            Bound(saturationAmps,1e-18,1e-5,"diode Is");
            Bound(emission,.5,4,"diode emission");
            Bound(seriesOhms,0,1000,"diode series resistance");
            Bound(minimumDiodeVolts,-1000,-.1,"explicit reverse validity");
            Bound(maximumDiodeVolts,.1,20,"explicit forward validity");
            Winding=winding;
            LoadResistanceOhms=loadResistance;
            ReservoirFarads=reservoir;
            NegativeReferenceOhms=negativeReference;
            DiodeSaturationAmps=saturationAmps;
            DiodeEmission=emission;
            DiodeSeriesOhms=seriesOhms;
            MinimumDiodeVolts=minimumDiodeVolts;
            MaximumDiodeVolts=maximumDiodeVolts;
        }
        private static void Bound(double value,double min,double max,string name)
        {
            if(!double.IsFinite(value)||value<min||value>max) throw new ArgumentException("Finite bounded rectifier input required: "+name);
        }
        public static TransformerRectifierSettings Educational(int winding)
        {
            return new TransformerRectifierSettings(winding,1000,1e-6,1e8,1e-12,1.7,.2,-100,2);
        }
    }
    public sealed class TransformerRectifierLoad
    {
        public TransformerRectifierSettings Settings { get; }
        public ComponentInstanceId ReservoirId { get; }=new ComponentInstanceId("transformer-fixture.rectifier.reservoir");
        public ComponentInstanceId LoadId { get; }=new ComponentInstanceId("transformer-fixture.rectifier.load");
        public IReadOnlyList<DiodeElement> Diodes { get; }
        public NetId Positive { get; }=new NetId("transformer-fixture.rectifier.positive");
        public NetId Negative { get; }=new NetId("transformer-fixture.rectifier.negative");
        public TransformerRectifierLoad(TransformerRectifierSettings settings,PassiveNetwork network,NetId acA,NetId acB,NetId reference)
        {
            Settings=settings??throw new ArgumentNullException(nameof(settings));
            if(network==null||acA.IsEmpty||acB.IsEmpty||reference.IsEmpty||acA==acB) throw new ArgumentException("Explicit full-bridge AC pair and reference required.");
            network.Graph.AddNet(Positive,false);
            network.Graph.AddNet(Negative,false);
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit transformer fixture bridge assumptions; not a manufacturer rectifier part or calibrated reverse-recovery model");
            var extension=JunctionExtension.Educational(0,0,0,0,settings.MinimumDiodeVolts,settings.MaximumDiodeVolts,"Explicit non-avalanche Shockley bridge voltage support; no recovery or breakdown model");
            var model=new DiodeModel(ParameterSpec.Exact("Is","A",settings.DiodeSaturationAmps,provenance),ParameterSpec.Exact("n","",settings.DiodeEmission,provenance),
                ParameterSpec.Exact("Rs","ohm",settings.DiodeSeriesOhms,provenance),298.15,298.15,extension);
            var diodes=new List<DiodeElement> {
                new DiodeElement(new ComponentInstanceId("transformer-fixture.rectifier.d1"),acA,Positive,model),
                new DiodeElement(new ComponentInstanceId("transformer-fixture.rectifier.d2"),acB,Positive,model),
                new DiodeElement(new ComponentInstanceId("transformer-fixture.rectifier.d3"),Negative,acA,model),
                new DiodeElement(new ComponentInstanceId("transformer-fixture.rectifier.d4"),Negative,acB,model)
            };
            network.Elements.Add(new LabElement(ReservoirId,ElementKind.Capacitor,Positive,Negative,ParameterSpec.Exact("C","F",settings.ReservoirFarads,provenance)));
            network.Elements.Add(new LabElement(LoadId,ElementKind.Resistor,Positive,Negative,ParameterSpec.Exact("R","ohm",settings.LoadResistanceOhms,provenance)));
            network.Elements.Add(new LabElement(new ComponentInstanceId("transformer-fixture.rectifier.reference"),ElementKind.Resistor,Negative,reference,ParameterSpec.Exact("R","ohm",settings.NegativeReferenceOhms,provenance)));
            Diodes=diodes.AsReadOnly();
        }
        public TransformerRectifierSample Inspect(TransientResult accepted)
        {
            if(accepted?.Ok!=true||accepted.Time==null||accepted.Time.Length==0) throw new ArgumentException("Successful accepted full-bridge state required.");
            double time=accepted.Time.Last();
            var reservoir=One(accepted,ReservoirId,time);
            var load=One(accepted,LoadId,time);
            if(reservoir.Kind!=ElementKind.Capacitor||reservoir.TerminalA!=Positive||reservoir.TerminalB!=Negative||load.Kind!=ElementKind.Resistor
                ||load.TerminalA!=Positive||load.TerminalB!=Negative||reservoir.VoltageAminusB!=load.VoltageAminusB)
                throw new ArgumentException("Accepted rectifier output does not preserve its capacitor/load terminal pair.");
            double expected=.5*Settings.ReservoirFarads*reservoir.VoltageAminusB*reservoir.VoltageAminusB;
            if(Math.Abs(reservoir.StoredEnergyJoules-expected)>1e-18+1e-8*expected) throw new ArgumentException("Accepted rectifier reservoir energy differs from actual C and V.");
            var currents=new List<double>();
            double diodePower=0;
            foreach(var diode in Diodes)
            {
                var state=One(accepted,diode.Owner,time);
                if(!state.IsDiode||state.TerminalA!=diode.Anode||state.TerminalB!=diode.Cathode||!state.IsCurrentDetermined)
                    throw new ArgumentException("Rectifier diode accepted publication is unavailable or misbound.");
                diode.Model.CheckValidity(state.VoltageAminusB);
                currents.Add(state.CurrentAtoBAmps);
                diodePower+=state.AbsorbedPowerWatts;
            }
            return new TransformerRectifierSample {
                OutputVolts=reservoir.VoltageAminusB,ReservoirAmps=reservoir.IsCurrentDetermined?(double?)reservoir.CurrentAtoBAmps:null,
                ReservoirJoules=reservoir.StoredEnergyJoules,LoadAmps=load.CurrentAtoBAmps,LoadWatts=load.AbsorbedPowerWatts,
                DiodeAmps=currents.AsReadOnly(),DiodeTerminalWatts=diodePower
            };
        }
        private static TransientBranchState One(TransientResult result,ComponentInstanceId id,double time)
        {
            var matches=result.BranchStates.Where(s=>s.Owner==id).ToList();
            if(matches.Count!=1||matches[0].PhysicalSeconds!=time) throw new ArgumentException("Missing/duplicate/stale bridge branch publication: "+id);
            return matches[0];
        }
    }
    public sealed class TransformerRectifierSample
    {
        public double OutputVolts { get; internal set; }
        public double? ReservoirAmps { get; internal set; }
        public double ReservoirJoules { get; internal set; }
        public double LoadAmps { get; internal set; }
        public double LoadWatts { get; internal set; }
        public IReadOnlyList<double> DiodeAmps { get; internal set; }
        public double DiodeTerminalWatts { get; internal set; }
    }
    public static class TransformerRectifierReport
    {
        public static string Csv(TransformerFixtureRun run)
        {
            if(run==null||run.Fixture.Rectifier==null||run.Samples.Any(s=>s.Rectifier==null)) throw new ArgumentException("A completed rectifier fixture history is required.");
            var text=new StringBuilder("# Actual accepted bridge branches; unavailable initial reservoir current stays empty. No recovery/avalanche rating.\ntime_s,output_V,reservoir_A,reservoir_J,load_A,load_W,d1_A,d2_A,d3_A,d4_A,diode_terminal_W\n");
            foreach(var sample in run.Samples)
            {
                var r=sample.Rectifier;
                text.Append(N(sample.Seconds)).Append(',').Append(N(r.OutputVolts)).Append(',').Append(r.ReservoirAmps.HasValue?N(r.ReservoirAmps.Value):"")
                    .Append(',').Append(N(r.ReservoirJoules)).Append(',').Append(N(r.LoadAmps)).Append(',').Append(N(r.LoadWatts));
                foreach(double current in r.DiodeAmps) text.Append(',').Append(N(current));
                text.Append(',').Append(N(r.DiodeTerminalWatts)).AppendLine();
            }
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
