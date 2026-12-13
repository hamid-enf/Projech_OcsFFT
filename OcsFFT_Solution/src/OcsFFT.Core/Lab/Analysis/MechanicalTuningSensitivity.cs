using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MechanicalTuningSensitivityRow
    {
        public string Parameter { get; }
        public string ParameterUnit { get; }
        public double Value { get; }
        public double? PrimaryDerivativePerSiUnit { get; }
        public double? LogarithmicSensitivity { get; }
        public double? LegalIntegerDesignStep { get; }
        public double? IntegerDesignPrimaryChangeSi { get; }
        public string Interpretation { get; }
        internal MechanicalTuningSensitivityRow(ParameterSpec parameter,double primary,double? derivative,double? step,double? change,string interpretation)
        {
            Parameter=parameter.Name; ParameterUnit=parameter.Unit; Value=parameter.Typ;
            PrimaryDerivativePerSiUnit=derivative; LegalIntegerDesignStep=step; IntegerDesignPrimaryChangeSi=change; Interpretation=interpretation;
            if(derivative.HasValue)
            {
                double elasticity=derivative.Value*Value/primary;
                if(!double.IsFinite(derivative.Value)||!double.IsFinite(elasticity)) throw new ArgumentException("Nonfinite mechanical design sensitivity.");
                LogarithmicSensitivity=elasticity;
            }
        }
    }
    /// <summary>Local design sensitivities, not inferred tolerances. Integer
    /// inventories use an actual legal neighboring design instead of a fake
    /// fractional plate/turn derivative.</summary>
    public sealed class MechanicalTuningSensitivity
    {
        public IReadOnlyList<MechanicalTuningSensitivityRow> Rows { get; }
        public double PrimarySi { get; }
        private MechanicalTuningSensitivity(MechanicalTuningModel model,PartFootprint footprint)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            model.ValidatePackage(footprint);
            PrimarySi=model.ValueAt(model.Position);
            var rows=new List<MechanicalTuningSensitivityRow>();
            foreach(string key in model.Keys)
            {
                if(key=="turns"||key=="activeGaps")
                {
                    double? step=null,change=null;
                    foreach(int direction in new[] {1,-1})
                    {
                        var inputs=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
                        foreach(string name in model.Keys) inputs.Add(name,name==key?ParameterSpec.Exact(name,model[name].Unit,model[name].Typ+direction,
                            new Provenance(SourceKind.UserDefined,"Explicit neighboring integer mechanical design; original model unchanged")):model[name]);
                        try
                        {
                            var neighbor=new MechanicalTuningModel(model.Law,inputs); neighbor.ValidatePackage(footprint);
                            step=direction; change=neighbor.ValueAt(model.Position)-PrimarySi; break;
                        }
                        catch(ArgumentException) { }
                    }
                    rows.Add(new MechanicalTuningSensitivityRow(model[key],PrimarySi,null,step,change,
                        step.HasValue?"Exact difference for one legal neighboring integer design in the same package; not a differential tolerance":"No legal +/-1 integer design fits the same bounded geometry; no fractional inventory substituted"));
                    continue;
                }
                double derivative;
                if(model.Law==MechanicalTuningKind.AnnularSectorCapacitor)
                {
                    double active=PrimarySi-model["strayCapacitance"].Typ;
                    double factor=model["activeGaps"].Typ*MechanicalTuningModel.VacuumPermittivity*model["relativePermittivity"].Typ*Math.PI*(1-model.Position)/model["plateGap"].Typ;
                    derivative=key switch
                    {
                        "position"=>model.DerivativePerPhysicalTravel(model.Position)*Math.PI,
                        "outerRadius"=>factor*model["outerRadius"].Typ,
                        "hubRadius"=>-factor*model["hubRadius"].Typ,
                        "plateGap"=>-active/model["plateGap"].Typ,
                        "plateThickness"=>0,
                        "relativePermittivity"=>active/model["relativePermittivity"].Typ,
                        "strayCapacitance"=>1,
                        _=>throw new ArgumentException("Unknown sector design sensitivity input.")
                    };
                }
                else
                {
                    double insertion=model.InsertionMetres,mu=model["relativePermeability"].Typ;
                    double path=model["effectivePath"].Typ-insertion+insertion/mu+model["fixedAirGap"].Typ;
                    derivative=key switch
                    {
                        "position"=>model.DerivativePerPhysicalTravel(model.Position)*model["stroke"].Typ,
                        "coreArea"=>PrimarySi/model["coreArea"].Typ,
                        "effectivePath" or "fixedAirGap"=>-PrimarySi/path,
                        "relativePermeability"=>PrimarySi*insertion/(path*mu*mu),
                        "stroke"=>PrimarySi*model.Position*(1-1/mu)/path,
                        "wireDiameter" or "conductorDiameter" or "conductorResistivity" or "additionalLeadLength" or "windingRadius" or "windingLength"=>0,
                        _=>throw new ArgumentException("Unknown inserted-core design sensitivity input.")
                    };
                }
                string note=key=="position"?"One-sided travel derivative at end stops; two-sided only in the travel interior":
                    key=="wireDiameter"?"Outside diameter controls packing; DC conductor loss uses bare metal area separately. This derivative is only of the explicit magnetic field model":
                    key=="plateThickness"?"Surface gap is held fixed; changing thickness affects package fit, not this uniform-gap capacitance law":
                    "All other independent geometry/material inputs held fixed; no correlation or manufacturing uncertainty inferred";
                rows.Add(new MechanicalTuningSensitivityRow(model[key],PrimarySi,derivative,null,null,note));
            }
            Rows=new ReadOnlyCollection<MechanicalTuningSensitivityRow>(rows);
        }
        public static MechanicalTuningSensitivity Inspect(MechanicalTuningModel model,PartFootprint footprint)
        { return new MechanicalTuningSensitivity(model,footprint); }
        public string Describe()
        {
            var text=new StringBuilder("LOCAL STATIC GEOMETRY DESIGN SENSITIVITIES · NOT TOLERANCE PROPAGATION\n");
            foreach(var row in Rows)
            {
                text.Append(row.Parameter).Append(" = ").Append(N(row.Value)).Append(' ').Append(row.ParameterUnit);
                if(row.PrimaryDerivativePerSiUnit.HasValue) text.Append("; dPrimary/dInput ").Append(N(row.PrimaryDerivativePerSiUnit.Value)).Append("; logarithmic sensitivity ").Append(N(row.LogarithmicSensitivity.Value));
                if(row.LegalIntegerDesignStep.HasValue) text.Append("; legal integer step ").Append(N(row.LegalIntegerDesignStep.Value)).Append("; exact primary change ").Append(N(row.IntegerDesignPrimaryChangeSi.Value)).Append(" SI");
                text.Append(" · ").AppendLine(row.Interpretation);
            }
            text.AppendLine("These derivatives describe the declared approximate geometry law at this static setting. They are not measured parameter sensitivities, calibrated tuning accuracy, assembled-circuit transfer sensitivities or a summed error budget. Deterministic settings do not supply manufacturer distributions.");
            return text.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
