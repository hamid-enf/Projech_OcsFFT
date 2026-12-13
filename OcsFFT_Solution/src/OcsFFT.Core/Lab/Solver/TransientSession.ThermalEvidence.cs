using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class TransientSession
    {
        private IReadOnlyList<TransientThermalState> _thermalStates=Array.Empty<TransientThermalState>();
        private TransientThermalStep _lastThermalStep;
        private TransientThermalLedger _thermalLedger;
        private TransientThermalHistory _thermalHistory;

        private IReadOnlyList<TransientThermalState> PrepareThermalStates(double time,IReadOnlyDictionary<ComponentInstanceId,double> temperatures,
            IList<LabElement> live,IReadOnlyDictionary<ComponentInstanceId,double> volts,IReadOnlyDictionary<ComponentInstanceId,double> currents)
        {
            if(_thermal.Count==0) return Array.Empty<TransientThermalState>();
            var states=new List<TransientThermalState>(_thermal.Count);
            foreach(var binding in _thermal)
            {
                var element=live[_primitivePositions[binding.Primitive]];
                double voltage=volts[binding.Primitive];
                double power=voltage*voltage/element.Primary.Typ;
                states.Add(new TransientThermalState(binding,time,temperatures[binding.Owner],element.Primary.Typ,power));
            }
            return states.AsReadOnly();
        }

        private TransientThermalStep PrepareThermalStep(double end,IReadOnlyDictionary<ComponentInstanceId,double> temperatures,
            IList<LabElement> live,IReadOnlyDictionary<ComponentInstanceId,double> volts,IReadOnlyDictionary<ComponentInstanceId,double> currents,TransientStepWork electricalWork)
        {
            if(_thermal.Count==0) return null;
            var workByPrimitive=new Dictionary<ComponentInstanceId,TransientBranchWork>();
            if(electricalWork!=null) foreach(var branch in electricalWork.Branches) workByPrimitive.Add(branch.Owner,branch);
            var rows=new List<TransientThermalInterval>(_thermal.Count);
            foreach(var binding in _thermal)
            {
                var element=live[_primitivePositions[binding.Primitive]];
                double voltage=volts[binding.Primitive];
                double power=voltage*voltage/element.Primary.Typ;
                workByPrimitive.TryGetValue(binding.Primitive,out var work);
                rows.Add(new TransientThermalInterval(binding,Time,end,_temperatures[binding.Owner],temperatures[binding.Owner],
                    power,element.Primary.Typ,work?.AbsorbedWorkJoules));
            }
            return new TransientThermalStep(Time,end,rows);
        }
    }
}
