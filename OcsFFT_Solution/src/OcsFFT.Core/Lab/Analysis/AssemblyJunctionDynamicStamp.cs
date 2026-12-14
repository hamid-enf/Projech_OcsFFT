using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class AssemblyJunctionDynamicStamp
    {
        public static double Apply(AssemblyEvaluation evaluation,AssemblyUnknownLayout layout,AssemblyComponent component,InfrastructureBranch branch,AssemblyInterval interval,double voltage,double previousVoltage)
        {
            var law=branch.JunctionLaw??throw new ArgumentException("Actual retained junction required.");
            string prefix=branch.Id+".";
            void Observe(string name,string unit,double value) => evaluation.Observe(component,prefix+name,unit,value);
            double conduction,conductance,storage=0,defect=0,chargeCurrent=0,dissipation;
            if(law.PinLaw!=null)
            {
                string key="population-"+branch.Id;
                double charge=evaluation.State(component,key);
                double previousCharge=layout.State(interval.Previous,component,key);
                var point=evaluation.Strict?law.PinLaw.Accepted(voltage,charge):law.PinLaw.Evaluate(voltage,charge);
                var before=law.PinLaw.Evaluate(previousVoltage,previousCharge);
                evaluation.Equation(component,key,(charge-previousCharge)/interval.Step-point.ChargeRate);
                conduction=point.TerminalAmps;
                conductance=point.TerminalVoltageDerivative;
                storage=point.ElectricalStorageJoules;
                double increment=charge-previousCharge;
                defect=point.JunctionPotential*increment-(storage-before.ElectricalStorageJoules);
                dissipation=point.DissipationWatts;
                Observe("carrier-charge","C",charge);
                Observe("previous-carrier-charge","C",previousCharge);
                Observe("carrier-rate","A",point.ChargeRate);
                Observe("carrier-state-residual","A",increment/interval.Step-point.ChargeRate);
                Observe("carrier-potential","V",point.JunctionPotential);
                Observe("transport-current","A",point.TransportAmps);
                Observe("leakage-current","A",point.LeakageAmps);
                Observe("recombination-current","A",point.RecombinationAmps);
                Observe("intrinsic-field","V/m",point.IntrinsicFieldVoltsPerMetre);
                Observe("intrinsic-conductance","S",point.EffectiveIntrinsicConductance);
                Observe("contact-loss","W",point.ContactDissipationWatts);
                Observe("bulk-loss","W",point.BulkDissipationWatts);
                Observe("recombination-loss","W",point.RecombinationDissipationWatts);
                Observe("leakage-loss","W",point.LeakageDissipationWatts);
                Observe("storage-before","J",before.ElectricalStorageJoules);
                Observe("junction-voltage","V",voltage);
                Observe("series-joule","W",point.ContactDissipationWatts);
                Observe("junction-power","W",voltage*conduction-point.ContactDissipationWatts);
                Observe("numerical-continuation","1",0);
            }
            else
            {
                conduction=law.Current(voltage,out conductance,evaluation.Strict);
                double junctionVoltage=voltage-conduction*law.SeriesResistance.Selected;
                double series=conduction*conduction*law.SeriesResistance.Selected;
                dissipation=voltage*conduction;
                Observe("junction-voltage","V",junctionVoltage);
                Observe("series-joule","W",series);
                Observe("junction-power","W",junctionVoltage*conduction);
                Observe("numerical-continuation","1",law.UsesContinuation(voltage,conduction)?1:0);
                if(law.Dynamics!=null)
                {
                    double charge,previousCharge,differential,previousEnergy=0;
                    if(law.Dynamics.Depletion!=null)
                    {
                        var model=law.Dynamics.Depletion;
                        double nominal=model.ZeroBiasCapacitance.Typ;
                        charge=model.Charge(nominal,voltage);
                        previousCharge=model.Charge(nominal,previousVoltage);
                        differential=model.Differential(nominal,voltage);
                        if(evaluation.Strict)
                        {
                            storage=model.Energy(nominal,voltage);
                            previousEnergy=model.Energy(nominal,previousVoltage);
                        }
                    }
                    else
                    {
                        var model=law.DiffusionLaw??throw new ArgumentException("Complete actual charge binding required.");
                        double nominal=model.Model.BaseCapacitance.Typ;
                        charge=model.Charge(nominal,voltage);
                        previousCharge=model.Charge(nominal,previousVoltage);
                        differential=model.Differential(nominal,voltage);
                        if(evaluation.Strict)
                        {
                            storage=model.Energy(nominal,voltage);
                            previousEnergy=model.Energy(nominal,previousVoltage);
                            Observe("mobile-charge","C",model.StoredCarrierCharge(voltage));
                        }
                    }
                    chargeCurrent=(charge-previousCharge)/interval.Step;
                    if(evaluation.Strict) defect=voltage*(charge-previousCharge)-(storage-previousEnergy);
                    Observe("charge","C",charge);
                    Observe("previous-charge","C",previousCharge);
                    Observe("differential-capacitance","F",differential);
                    Observe("storage-before","J",previousEnergy);
                }
            }
            double opticalExport=0;
            if(law.Optics!=null)
            {
                var optical=law.Optics.Model;
                double photocurrent=optical.TotalPhotocurrent();
                opticalExport=-voltage*photocurrent;
                // Dark electrical conduction is separated from the prescribed
                // optical current source. Optical conversion is not called heat.
                dissipation+=voltage*photocurrent;
                Observe("photocurrent","A",photocurrent);
                Observe("incident-transmitted-power","W",optical.TotalTransmittedPower());
                Observe("optical-electrical-export","W",opticalExport);
                Observe("optical-remainder","W",optical.TotalTransmittedPower()-opticalExport);
            }
            double current=conduction+chargeCurrent;
            Observe("conduction-current","A",conduction);
            Observe("charge-current","A",chargeCurrent);
            Observe("conductance","S",conductance);
            Observe("stored","J",storage);
            Observe("method-defect","J",defect);
            Observe("joule","W",dissipation);
            Observe("optical-source-work-rate","W",opticalExport);
            return current;
        }
    }
}
