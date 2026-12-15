using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class AssemblyConstructionLedger
    {
        public static string Csv(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var text=new StringBuilder("# Assumed exact model inputs are not manufacturer minimum/typical/maximum limits. Geometry does not qualify electrical behavior.\n");
            text.AppendLine("component,family,inventory,key,unit,exact_assumption_or_coordinate,description,source_kind,source_reference,page_or_figure,revision,uncertainty_percent,node");
            void Row(AssemblyComponent part,string inventory,string key,string unit,double? value,string meaning,Provenance source,string node="")
            {
                var row=new[] {part.Id,part.FamilyName,inventory,key,unit,value.HasValue?N(value.Value):"",meaning,source?.Source.ToString()??"",source?.Reference??"",source?.PageOrFigure??"",source?.Revision??"",source?.UncertaintyPct.HasValue==true?N(source.UncertaintyPct.Value):"",node};
                text.AppendLine(string.Join(",",row.Select(Quote)));
            }
            foreach(var part in document.Components)
            {
                if(part.Infrastructure!=null)
                {
                    foreach(var field in part.Infrastructure.MutualFields)
                    {
                        foreach(var coefficient in new[] {field.PrimaryInductance,field.Coupling,field.OriginalTurnsRatio}.Where(p=>p!=null))
                            Row(part,"mutual-field-input",field.Id+"."+coefficient.Name,coefficient.Unit,coefficient.Selected,field.Basis,new Provenance(coefficient.Source,coefficient.Reference,coefficient.Page,coefficient.UncertaintyPercent,coefficient.Revision));
                        for(int copperIndex=0;copperIndex<field.OriginalWindingResistances.Count;copperIndex++)
                        {
                            var coefficient=field.OriginalWindingResistances[copperIndex];
                            Row(part,"mutual-copper-original",field.Id+"."+field.Windings[copperIndex]+"."+coefficient.Name,coefficient.Unit,coefficient.Selected,"Original exact independently evidenced series copper path",new Provenance(coefficient.Source,coefficient.Reference,coefficient.Page,coefficient.UncertaintyPercent,coefficient.Revision));
                        }
                        for(int row=0;row<field.Windings.Count;row++)
                        {
                            var source=new Provenance(SourceKind.UserDefined,"Exact independently retained winding ratios and signed dot orientation; derived matrix is not manufacturer test data");
                            Row(part,"mutual-winding",field.Id+"."+field.Windings[row]+".ratio","1",field.Ratios[row],"Original turns ratio to winding one",source);
                            Row(part,"mutual-winding",field.Id+"."+field.Windings[row]+".dot","1",field.DotSigns[row],"Original signed dot orientation; not imposed actual excitation",source);
                            for(int column=0;column<field.Windings.Count;column++)
                                Row(part,"mutual-inductance-matrix",field.Id+"."+row+"."+column,"H",field.Inductance(row,column),"Symmetric shared-field matrix element",source);
                        }
                    }
                    foreach(var branch in part.Infrastructure.Branches)
                    {
                        var source=new Provenance(branch.EvidenceKind,branch.Evidence,uncertaintyPct:branch.EvidenceUncertaintyPercent);
                        string unit=branch.Kind==InfrastructureBranchKind.Resistance?"ohm":branch.Kind==InfrastructureBranchKind.Capacitance?"F":branch.Kind==InfrastructureBranchKind.Inductance?"H":"model-specific";
                        bool scalar=branch.Supply==null&&branch.Generator==null&&branch.JunctionLaw==null;
                        Row(part,"derived-infrastructure",branch.Id+".selected",unit,scalar?branch.Value:null,branch.Origin+" | "+branch.Kind,source,branch.Positive+" → "+branch.Negative);
                        if(scalar)
                        {
                            Row(part,"original-input-interval",branch.Id+".minimum",unit,branch.OriginalMinimum,"Original retained minimum, not an inferred manufacturer limit",source);
                            Row(part,"original-input-interval",branch.Id+".maximum",unit,branch.OriginalMaximum,"Original retained maximum, not an inferred manufacturer limit",source);
                        }
                        void Coefficient(string inventory,RetainedPhysicalScalar coefficient)
                        {
                            var evidence=new Provenance(coefficient.Source,coefficient.Reference,coefficient.Page,coefficient.UncertaintyPercent,coefficient.Revision);
                            Row(part,inventory,branch.Id+"."+coefficient.Name,coefficient.Unit,coefficient.Selected,"Retained independent constitutive input; not package-inferred or newly manufacturer-qualified",evidence);
                            Row(part,inventory+"-original-bounds",branch.Id+"."+coefficient.Name+".min",coefficient.Unit,coefficient.Minimum,"Original retained minimum",evidence);
                            Row(part,inventory+"-original-bounds",branch.Id+"."+coefficient.Name+".max",coefficient.Unit,coefficient.Maximum,"Original retained maximum",evidence);
                        }
                        if(branch.StorageLaw!=null)
                            foreach(var coefficient in branch.StorageLaw.Coefficients()) Coefficient("nonlinear-charge-or-flux",coefficient);
                        if(branch.ThermalLaw!=null)
                        {
                            foreach(var coefficient in branch.ThermalLaw.Coefficients()) Coefficient("primary-resistor-thermal",coefficient);
                            Row(part,"thermal-boundary",branch.Id+".ambient","degC",branch.ThermalLaw.AmbientCelsius,"Explicit retained ambient boundary, not forced body temperature",new Provenance(SourceKind.UserDefined,"Authoritative main project ambient at compilation"));
                            Row(part,"thermal-initial-state",branch.Id+".temperature","K",branch.ThermalLaw.InitialKelvin,"Primary resistor thermal mass initializes at retained ambient; no DC heat equilibrium is guessed",new Provenance(SourceKind.UserDefined,"Explicit shared-network thermal initial condition"));
                        }
                        if(branch.JunctionLaw!=null)
                        {
                            foreach(var coefficient in branch.JunctionLaw.Coefficients()) Coefficient("independent-junction-conduction",coefficient);
                            Row(part,"junction-temperature",branch.Id+".kelvin","K",branch.JunctionLaw.Kelvin,"Fixed actual junction temperature; no self-heating law is inferred",new Provenance(SourceKind.UserDefined,"Authoritative main ambient used by retained legacy junction law"));
                            Row(part,"junction-reference",branch.Id+".reference-kelvin","K",branch.JunctionLaw.ReferenceKelvin,"Original legacy diode-model saturation-current reference convention",new Provenance(SourceKind.UserDefined,"Retained original diode-model reference temperature, not a new manufacturer specification"));
                        }
                        if(branch.Supply!=null)
                        {
                            var supply=branch.Supply;
                            string key=branch.Id+".";
                            Row(part,"retained-bench-setting",key+"setpoint","V",supply.Voltage,"Explicit regulator command; not a hardware accuracy specification",source);
                            Row(part,"retained-bench-setting",key+"current-limit","A",supply.CurrentLimit,"Single-quadrant accepted-interval current clamp",source);
                            Row(part,"retained-bench-setting",key+"output-resistance","ohm",supply.Resistance,"Independent finite CV slope; never inferred from body geometry",source);
                            Row(part,"retained-bench-setting",key+"overvoltage","V",supply.OverVoltage,"Protection threshold; accepted decision affects NEXT interval",source);
                            Row(part,"retained-bench-setting",key+"enabled","1",supply.Enabled?1:0,"Retained initial output command",source);
                            Row(part,"retained-bench-setting",key+"trip-on-overcurrent","1",supply.TripOnOverCurrent?1:0,"Next-interval latch policy, not instant event localization",source);
                            Row(part,"retained-bench-setting",key+"initial-trip","1",(int)supply.InitialTrip,supply.InitialTrip.ToString(),source);
                            Row(part,"retained-bench-setting",key+"range","1",(int)supply.Range,supply.Range.ToString(),source);
                            Row(part,"retained-bench-setting",key+"noise-rms","V",supply.NoiseRms,"Retained deterministic mathematical source noise",source);
                            Row(part,"retained-bench-setting",key+"noise-knots","Hz",supply.NoiseHz,"Declared knot rate, not vendor noise spectrum",source);
                            Row(part,"retained-bench-setting",key+"noise-seed","1",supply.NoiseSeed,"Reproducible mathematical sequence seed",source);
                            Row(part,"represented-assumption",key+"off-resistance","ohm",1e12,"Disclosed shared-engine off/reverse leakage law",new Provenance(SourceKind.UserDefined,"Explicit fixed single-quadrant bench macro leakage assumption; no manufacturer qualification"));
                        }
                        if(branch.Generator!=null)
                        {
                            var generator=branch.Generator;
                            string key=branch.Id+".";
                            Row(part,"retained-bench-setting",key+"output-resistance","ohm",generator.OutputResistance,"Finite waveform source impedance; independent of package",source);
                            Row(part,"retained-bench-setting",key+"enabled","1",generator.Enabled?1:0,"Retained waveform output command",source);
                            Row(part,"retained-bench-setting",key+"waveform","1",(int)generator.Waveform,generator.Waveform.ToString(),source);
                            Row(part,"retained-bench-setting",key+"mode","1",(int)generator.Mode,generator.Mode.ToString(),source);
                            Row(part,"retained-bench-setting",key+"frequency","Hz",generator.FrequencyHz,"Declared mathematical carrier frequency",source);
                            Row(part,"retained-bench-setting",key+"maximum-frequency","Hz",generator.MaximumFrequencyHz,"Declared modulation sampling bound, not manufacturer analog bandwidth",source);
                            Row(part,"retained-bench-setting",key+"edge-percent","percent",generator.EdgePercent,"Declared finite mathematical edge fraction",source);
                            Row(part,"retained-bench-setting",key+"output-capacitance","F",generator.OutputCapacitanceFarads,"Separate actual retained output-capacitance branch",source);
                            Row(part,"retained-bench-setting",key+"noise-rms","V",generator.NoiseRmsVolts,"Seeded mathematical source noise",source);
                            Row(part,"retained-bench-setting",key+"noise-knots","Hz",generator.NoiseKnotRateHz,"Noise knot rate, not measured spectrum",source);
                            Row(part,"retained-bench-setting",key+"noise-seed","1",generator.NoiseSeed,"Reproducible source sequence seed",source);
                            Row(part,"represented-assumption",key+"disabled-resistance","ohm",1e6,"Disclosed disabled generator output law",new Provenance(SourceKind.UserDefined,"Explicit fixed legacy generator macro disabled-output assumption"));
                        }
                    }
                    foreach(var node in part.Infrastructure.Nodes)
                    {
                        var evidence=new Provenance(SourceKind.UserDefined,"Authoritative retained physical node/interface identity and prescribed initial potential");
                        Row(part,"infrastructure-node",node.Id+".initial","V",node.Initial,node.Origin,evidence,node.Pin==null?"private internal voltage unknown":part.Node(node.Pin));
                    }
                    if(part.Infrastructure.PhysicalLeads.Count>0)
                    {
                        Row(part,"physical","body-length","m",part.Length,"Independent retained legacy footprint body length; not an R/C/L-derived dimension",part.BodyEvidence);
                        Row(part,"physical","body-width","m",part.Width,"Independent retained legacy footprint body width",part.BodyEvidence);
                        Row(part,"physical","body-height","m",part.Height,"Independent retained legacy footprint body height",part.BodyEvidence);
                        foreach(var lead in part.Infrastructure.PhysicalLeads)
                        {
                            var evidence=new Provenance(SourceKind.UserDefined,lead.Evidence);
                            Row(part,"physical-terminal",lead.Pin+".x","m",lead.X,"Independent local retained footprint terminal coordinate",evidence,part.Node(lead.Pin));
                            Row(part,"physical-terminal",lead.Pin+".y","m",lead.Y,"Independent local retained footprint terminal coordinate",evidence,part.Node(lead.Pin));
                            Row(part,"physical-terminal",lead.Pin+".z","m",lead.Z,"Independent local retained footprint terminal coordinate",evidence,part.Node(lead.Pin));
                            Row(part,"physical-terminal",lead.Pin+".radius","m",lead.Radius,"Explicitly assumed lead cross section; not manufacturer CAD",evidence,part.Node(lead.Pin));
                        }
                    }
                    continue;
                }
                if(part.Analog!=null)
                {
                    foreach(var item in AssemblyAnalogEvidence.Rows(part)) Row(part,item.Inventory,item.Key,item.Unit,item.Value,item.Meaning,item.Source);
                    continue;
                }
                Provenance physical=part.Instrumented?.Package.Evidence??part.Coupled?.Package.Provenance??part.BodyEvidence;
                string body=part.Instrumented?.Package.BodyMaterial??part.BodyMaterial;
                string leadMaterial=part.Instrumented?.Package.LeadMaterial??part.LeadMaterial;
                Row(part,"physical","body-material","",null,part.Coupled==null?body:"Representative coupled-family body; material is not manufacturer-qualified",physical);
                Row(part,"physical","lead-material","",null,leadMaterial,physical);
                double length=part.Instrumented?.Package.Length??part.Coupled?.Package.Length??part.Length;
                double width=part.Instrumented?.Package.Width??part.Coupled?.Package.Width??part.Width;
                double height=part.Instrumented?.Package.Height??part.Coupled?.Package.Height??part.Height;
                Row(part,"physical","length","m",length,"Independent body dimension",physical);
                Row(part,"physical","width","m",width,"Independent body dimension",physical);
                Row(part,"physical","height","m",height,"Independent body dimension",physical);
                foreach(string pin in part.PinIds)
                {
                    var point=part.LocalEnd(pin,part.Instrumented?.Connector==null?0:part.Drive.Before);
                    Row(part,"terminal",pin+".x","m",point.X,"Local exposed endpoint at initial prescribed position",physical,part.Node(pin));
                    Row(part,"terminal",pin+".y","m",point.Y,"Local exposed endpoint at initial prescribed position",physical,part.Node(pin));
                    Row(part,"terminal",pin+".z","m",point.Z,"Local exposed endpoint at initial prescribed position",physical,part.Node(pin));
                }
                if(part.Value!=null)
                {
                    Row(part,"electrical",part.Value.Name,part.Value.Unit,part.Value.Typ,"Declared exact primitive coefficient; not a substituted manufacturer limit",part.Value.Provenance);
                    if(part.Primitive==AssemblyPrimitive.Inductor||part.Primitive==AssemblyPrimitive.VoltageDriver)
                        Row(part,"electrical","series-ohms","ohm",part.SeriesOhms,"Explicit assembly series resistance, not package-derived",new Provenance(SourceKind.UserDefined,"Explicit source/winding resistance entered in assembly document"));
                }
                if(part.Instrumented!=null)
                {
                    var values=part.Instrumented.Model.Export().ToDictionary(p=>p.Name,StringComparer.Ordinal);
                    foreach(var rule in part.Instrumented.Model.Rules)
                    {
                        var value=values[rule.Key];
                        bool ignoredFixtureGain=part.Instrumented.Amplifier!=null&&part.Instrumented.Family==InstrumentedFamily.InstrumentationAmplifier&&rule.Key=="gainResistor";
                        Row(part,ignoredFixtureGain?"standalone-fixture-only":"electrical",value.Name,value.Unit,value.Typ,ignoredFixtureGain?"NOT stamped: actual external RG network controls this assembly":rule.Meaning,value.Provenance);
                    }
                }
                if(part.Coupled?.RelayContacts!=null)
                    foreach(var item in RelayContactEvidence.Rows(part)) Row(part,item.Inventory,item.Key,item.Unit,item.Value,item.Meaning,item.Source);
                if(part.Coupled?.Dielectrics!=null)
                    foreach(var item in DielectricEvidence.Rows(part)) Row(part,item.Inventory,item.Key,item.Unit,item.Value,item.Meaning,item.Source);
                if(part.Coupled!=null)
                    foreach(var value in part.Coupled.ModelInputs)
                    {
                        bool unused=part.Coupled.RelayContacts!=null&&new[] {"closedOhms","coilCelsius","pickupFraction","releaseFraction"}.Contains(value.Name);
                        Row(part,unused?"preserved-original-not-stamped":"electrical",value.Name,value.Unit,value.Typ,unused?"Not used by compliant contact conduction/solved coil temperature; retained for lossless interchange":"Retained coupled-family educational coefficient",value.Provenance);
                    }
                Row(part,"boundary","drive-before","model-specific SI",part.Drive.Before,"Primitive EMF, optical W, signed field T, or prescribed connector depth m, as declared by family",part.Drive.Evidence);
                Row(part,"boundary","drive-during","model-specific SI",part.Drive.During,"Only declared family drive is used; no former fixture circuit is inserted",part.Drive.Evidence);
                Row(part,"boundary","environment-before","K",part.Environment.Before,"Explicit external ambient where the stamp declares thermal exchange",part.Environment.Evidence);
                Row(part,"boundary","environment-during","K",part.Environment.During,"Fuse ambient remains its separately attributed material-law coefficient",part.Environment.Evidence);
            }
            return text.ToString();
        }
        public static string Limits()
        {
            return "This ledger preserves independent law/package/boundary evidence and explicit pin-to-node mappings. It is not a BOM of purchasable manufacturer part numbers, CAD certification, min/typ/max extraction report, tolerance analysis, thermal qualification or safe-operating-area certificate. The old standalone fixture coefficients remain in embedded records for lossless interchange but only declared model and assembly boundaries are stamped.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
        private static string Quote(string text) => "\""+text.Replace("\"","\"\"")+"\"";
    }
}
