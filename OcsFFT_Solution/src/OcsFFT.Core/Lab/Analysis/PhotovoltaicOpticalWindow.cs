using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicOpticalWindow
    {
        public const double ElementaryCoulombs=1.602176634e-19;
        public double PhotonJoules { get; }
        public double ActiveArea { get; }
        public double IncidentPhotons => IncidentJoules/PhotonJoules;
        public double ReflectedPhotons => ReflectedJoules/PhotonJoules;
        public double TransmittedPhotons => TransmittedJoules/PhotonJoules;
        public double AbsorbedPhotons => AbsorbedJoules/PhotonJoules;
        public double GeneratedPairs => GeneratedCoulombs/ElementaryCoulombs;
        public double CollectedPairs => CollectedCoulombs/ElementaryCoulombs;
        public double IncidentDose => IncidentJoules/ActiveArea;
        public double? ApparentExternalPairYield => IncidentPhotons>0?CollectedPairs/IncidentPhotons:null;
        public double Start { get; }
        public double End { get; }
        public double IncidentJoules { get; }
        public double ReflectedJoules { get; }
        public double TransmittedJoules { get; }
        public double AbsorbedJoules { get; }
        public double RadiationJoules { get; }
        public double ElectricalInput { get; }
        public double CollectedCoulombs { get; }
        public double GeneratedCoulombs { get; }
        public double CarrierChange { get; }
        public double FieldChange { get; }
        public double SensibleChange { get; }
        public double AmbientExport { get; }
        public double MethodDefect { get; }
        public double? ApparentIncidentConversion => IncidentJoules>0?-ElectricalInput/IncidentJoules:null;
        public double? ApparentCollectionRatio => GeneratedCoulombs>0?CollectedCoulombs/GeneratedCoulombs:null;
        public double PartitionResidual => IncidentJoules-ReflectedJoules-TransmittedJoules-AbsorbedJoules;
        public double EnergyResidual => IncidentJoules+ElectricalInput-ReflectedJoules-TransmittedJoules-RadiationJoules-CarrierChange-FieldChange-SensibleChange-AmbientExport-MethodDefect;
        public PhotovoltaicOpticalWindow(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual retained optical-work window required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent photovoltaic component required.");
            PhotonJoules=m.V("photonEv")*ElementaryCoulombs;
            ActiveArea=m.V("activeArea");
            Start=run.Samples[first].Seconds;
            End=run.Samples[end].Seconds;
            var history=new PhotovoltaicHistory(run,component,first,end);
            IncidentJoules=history.Intervals.Sum(p=>p.Step*p.Reconstructed.IncidentWatts);
            ReflectedJoules=IncidentJoules*(1-m.V("windowTransmission"));
            TransmittedJoules=IncidentJoules*m.V("windowTransmission")*(1-m.V("absorptivity"));
            AbsorbedJoules=history.OpticalWork;
            RadiationJoules=history.RadiationWork;
            ElectricalInput=history.TerminalWork;
            CollectedCoulombs=history.Intervals.Sum(p=>p.Step*p.Reconstructed.CollectedAmps);
            GeneratedCoulombs=history.Intervals.Sum(p=>p.Step*p.Reconstructed.GeneratedAmps);
            CarrierChange=history.CarrierIncrement;
            FieldChange=history.FieldIncrement;
            SensibleChange=history.ThermalIncrement;
            AmbientExport=history.AmbientWork;
            MethodDefect=history.FieldDefect;
        }
        public string PhotonBudget()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual monochromatic photon-number-equivalent dose budget\n");
            text.AppendLine("Single incident photon energy "+N(PhotonJoules)+" J; independent optical active area "+N(ActiveArea)+" m²");
            text.AppendLine("Incident / reflected / transmitted / absorbed photon-number equivalents "+N(IncidentPhotons)+" / "+N(ReflectedPhotons)+" / "+N(TransmittedPhotons)+" / "+N(AbsorbedPhotons));
            text.AppendLine("Generated / collected pair-number equivalents "+N(GeneratedPairs)+" / "+N(CollectedPairs)+"; incident dose "+N(IncidentDose)+" J/m²");
            text.AppendLine("Apparent collected-pairs/incident-photons "+(ApparentExternalPairYield.HasValue?N(ApparentExternalPairYield.Value):"undefined without incident photons"));
            text.AppendLine("These are continuous expectation-equivalent counts from retained energy/charge receipts, not discrete photon arrivals, shot noise or carrier counting statistics. Collected pairs may include initial stored population, so the apparent finite-window external yield is not a quantum-efficiency certification. Recombination radiation is not divided by the incident photon energy because its energy is the independently declared gap, not the illuminating photon energy.");
            return text.ToString();
        }
        public string PhotonCsv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,photon_J,active_area_m2,incident_photons,reflected_photons,transmitted_photons,absorbed_photons,generated_pairs,collected_pairs,incident_dose_J_m2,apparent_external_pair_yield\n");
            text.AppendLine(string.Join(",",N(Start),N(End),N(PhotonJoules),N(ActiveArea),N(IncidentPhotons),N(ReflectedPhotons),N(TransmittedPhotons),N(AbsorbedPhotons),N(GeneratedPairs),N(CollectedPairs),N(IncidentDose),ApparentExternalPairYield.HasValue?N(ApparentExternalPairYield.Value):""));
            return text.ToString();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string Ratio(double? v) => v.HasValue?N(v.Value):"undefined at zero denominator";
            var text=new StringBuilder("Actual optical-window work and explicitly non-certified conversion ratios\n");
            text.AppendLine("Window ["+N(Start)+", "+N(End)+"] s; incident / reflected / transmitted / absorbed "+N(IncidentJoules)+" / "+N(ReflectedJoules)+" / "+N(TransmittedJoules)+" / "+N(AbsorbedJoules)+" J");
            text.AppendLine("Electrical input / recombination radiation "+N(ElectricalInput)+" / "+N(RadiationJoules)+" J");
            text.AppendLine("Generated / collected excess-pair charge "+N(GeneratedCoulombs)+" / "+N(CollectedCoulombs)+" C");
            text.AppendLine("Apparent -electrical-input/incident-optical ratio "+Ratio(ApparentIncidentConversion)+"; apparent collected/generated ratio "+Ratio(ApparentCollectionRatio));
            text.AppendLine("Carrier / field / sensible changes "+N(CarrierChange)+" / "+N(FieldChange)+" / "+N(SensibleChange)+" J");
            text.AppendLine("Chamber export / field method defect "+N(AmbientExport)+" / "+N(MethodDefect)+" J; partition / complete energy residual "+N(PartitionResidual)+" / "+N(EnergyResidual)+" J");
            text.AppendLine("Finite-window ratios can exceed steady physical conversion fractions when initial carriers/fields release energy, and can be negative under electrical reverse-bias power input. Undefined dark-window ratios are not clamped to zero. These are accounting ratios, not detailed-balance efficiency, external quantum-efficiency certification, load maximum-power tracking, spectral solar conversion or manufacturer performance. Every stored-energy change and external boundary remains visible so transient inventory is not mistaken for generated optical energy.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,incident_J,reflected_J,transmitted_J,absorbed_J,electrical_input_J,radiation_J,generated_C,collected_C,carrier_increment_J,field_increment_J,sensible_increment_J,ambient_export_J,method_defect_J,apparent_optical_ratio,apparent_collection_ratio,partition_residual_J,energy_residual_J\n");
            text.AppendLine(string.Join(",",N(Start),N(End),N(IncidentJoules),N(ReflectedJoules),N(TransmittedJoules),N(AbsorbedJoules),N(ElectricalInput),N(RadiationJoules),N(GeneratedCoulombs),N(CollectedCoulombs),N(CarrierChange),N(FieldChange),N(SensibleChange),N(AmbientExport),N(MethodDefect),ApparentIncidentConversion.HasValue?N(ApparentIncidentConversion.Value):"",ApparentCollectionRatio.HasValue?N(ApparentCollectionRatio.Value):"",N(PartitionResidual),N(EnergyResidual)));
            return text.ToString();
        }
    }
}
