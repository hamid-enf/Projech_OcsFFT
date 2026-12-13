using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Binds saved coefficients, current compiled topology and an
    /// immutable accepted electrical endpoint. Never re-solves a carrier state.</summary>
    public sealed class PinCarrierEvidence
    {
        public PinCarrierReadback Endpoint { get; }
        public PinCarrierBinding Binding { get; }
        public ComponentInstanceId Owner => Binding.Owner;
        private PinCarrierEvidence(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes,CircuitGraph physical)
        {
            if(owner.IsEmpty||value?.Junction?.Pin==null||run?.Time==null||run.Time.Length==0||elements==null||diodes==null||physical==null)
                throw new ArgumentException("PIN evidence needs configured coefficients, compiled inventory, physical connectivity and an accepted publication.");
            if(!run.PinCarrierByComponent.TryGetValue(owner,out var endpoint)) throw new ArgumentException("No accepted independent PIN carrier readback for the selected owner.");
            var binding=endpoint.Binding;
            if(!value.Junction.Pin.SameCoefficients(binding.Law.Model)||value.Source.Typ!=binding.Law.ElectricalModel.Emission.Typ
                ||value.SeriesResistance?.Min!=0||value.SeriesResistance.Max!=0)
                throw new ArgumentException("Selected PIN electrical/carrier coefficients differ from the accepted law.");
            var component=physical.Component(owner);
            if(component==null||component.Pins.Count!=2||PartLibrary.Find(component.Definition)?.IsDiode!=true
                ||physical.NetOf(PinId.Of(owner,component.Pins[0].Name))!=binding.Anode
                ||physical.NetOf(PinId.Of(owner,component.Pins[1].Name))!=binding.Cathode)
                throw new ArgumentException("Accepted PIN carrier binding does not match the selected physical diode terminals.");
            int stateCount=0,diodeCount=0;
            foreach(var e in elements) if(e?.Owner==binding.Primitive)
            {
                stateCount++;
                if(e.Kind!=ElementKind.Capacitor||!ReferenceEquals(e.PinCarrier,binding)||e.NetA!=binding.StateNet||e.NetB!=binding.Reference
                    ||e.Primary.Typ!=binding.Law.Model.ChargeScale.Typ)
                    throw new ArgumentException("PIN numerical state marker, normalization or reference changed since acceptance.");
            }
            foreach(var d in diodes) if(d?.Owner==owner)
            {
                diodeCount++;
                if(!ReferenceEquals(d.Pin,binding)||!ReferenceEquals(d.Model,binding.Law.ElectricalModel)||d.Anode!=binding.Anode||d.Cathode!=binding.Cathode)
                    throw new ArgumentException("PIN terminal law is not the same compiled carrier binding as the accepted readback.");
            }
            if(stateCount!=1||diodeCount!=1) throw new ArgumentException("Missing/duplicate PIN numerical state or physical terminal law.");
            double time=run.Time[run.Time.Length-1];
            if(endpoint.PhysicalSeconds!=time) throw new ArgumentException("PIN carrier readback is not the publication's physical endpoint.");
            TransientBranchState accepted=null;
            foreach(var state in run.BranchStates)
            {
                if(state.Owner==binding.Primitive) throw new ArgumentException("A numerical PIN state capacitor leaked into physical electrical branch balances.");
                if(state.Owner!=owner) continue;
                if(accepted!=null) throw new ArgumentException("Duplicate accepted physical PIN terminal branch.");
                accepted=state;
            }
            if(accepted==null||accepted.PhysicalSeconds!=time||accepted.TerminalA!=binding.Anode||accepted.TerminalB!=binding.Cathode
                ||!accepted.IsDiode||!accepted.IsStorage||!accepted.IsCurrentDetermined||accepted.CurrentAtoBAmps!=endpoint.TerminalAmps
                ||accepted.VoltageAminusB!=endpoint.Voltage||accepted.StoredEnergyJoules!=endpoint.ElectricalCarrierEnergyJoules
                ||accepted.StorageDissipationWatts!=endpoint.ElectricalDissipationWatts)
                throw new ArgumentException("Physical accepted PIN branch and independent carrier evidence disagree.");
            double[] numerical=run.Voltage(binding.Primitive),terminal=run.Voltage(owner);
            if(numerical.Length!=run.Time.Length||terminal.Length!=run.Time.Length
                ||numerical[numerical.Length-1]*binding.Law.Model.ChargeScale.Typ!=endpoint.ChargeCoulombs||terminal[terminal.Length-1]!=endpoint.Voltage)
                throw new ArgumentException("Retained PIN numerical/terminal endpoint histories differ from accepted evidence.");
            Binding=binding; Endpoint=endpoint;
        }
        public static PinCarrierEvidence Create(ComponentInstanceId owner,PartValue value,TransientResult run,IList<LabElement> elements,IList<DiodeElement> diodes,CircuitGraph physical)
        {
            return new PinCarrierEvidence(owner,value,run,elements,diodes,physical);
        }
    }
}
