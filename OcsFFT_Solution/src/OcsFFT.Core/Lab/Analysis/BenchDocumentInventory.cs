using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    /// <summary>Readable inventories beside the authoritative JSON, so an
    /// owner can compare saved values/endpoints without opening a solver.</summary>
    public static class BenchDocumentInventory
    {
        public static IReadOnlyDictionary<string,string> Create(LabProject document)
        {
            if(document==null||document.Graph==null) throw new ArgumentException("An inventory needs a document graph.");
            var files=new SortedDictionary<string,string>(StringComparer.Ordinal)
            {
                ["inventory-parts.csv"]=Parts(document),
                ["inventory-parameters.csv"]=Parameters(document),
                ["inventory-jumpers.csv"]=Jumpers(document),
                ["inventory-instruments.csv"]=Instruments(document),
                ["inventory-boards.csv"]=Boards(document)
            };
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(files);
        }
        private static string Parts(LabProject document)
        {
            var text=new StringBuilder();
            Row(text,"component","definition","reference","pin","logical_net","physical_hole","primary_typ","primary_unit","primary_source_kind","primary_provenance","source_typ","source_unit","series_typ_ohm","passive_technology","thermal_enabled","x_m","y_m","z_m","rotation_rad");
            var parts=new List<ComponentInstance>(document.Graph.Components);
            parts.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id.Value,b.Id.Value));
            foreach(var part in parts)
            {
                PartValue value=null;
                if(document.Values!=null) document.Values.TryGet(part.Id,out value);
                Placement placement=default(Placement);
                bool placed=document.Placements!=null&&document.Placements.TryGet(part.Id,out placement);
                // One row per pin preserves ordered polarity names, not an
                // ambiguous two-hole string sorted by screen coordinates.
                foreach(var pinDefinition in part.Pins)
                {
                    var pin=PinId.Of(part.Id,pinDefinition.Name);
                    BreadboardContactLocation location=default(BreadboardContactLocation);
                    bool seated=document.BreadboardSeats!=null&&document.BreadboardSeats.TryGet(pin,out location);
                    Row(text,part.Id.Value,part.Definition.Value,part.Reference,pinDefinition.Name,
                        document.Graph.NetOf(pin).Value,seated?location.ToString():"",
                        Number(value?.Primary?.Typ),value?.Primary?.Unit,
                        value?.Primary?.Provenance.Source.ToString(),ProvenanceText(value?.Primary),
                        Number(value?.Source?.Typ),value?.Source?.Unit,Number(value?.SeriesResistance?.Typ),
                        value?.Passive?.Technology,(value?.Passive?.Thermal!=null).ToString(),
                        placed?Number(placement.X):"",placed?Number(placement.Y):"",placed?Number(placement.Z):"",placed?Number(placement.RotationRadians):"");
                }
            }
            return text.ToString();
        }
        private static string Parameters(LabProject document)
        {
            var text=new StringBuilder();
            Row(text,"document_object","parameter_index","name","unit","min","typ","max","source_kind","reference","page_or_figure","uncertainty_pct","revision");
            if(document.Values==null) return text.ToString();
            var parts=new List<ComponentInstance>(document.Graph.Components);
            parts.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id.Value,b.Id.Value));
            foreach(var part in parts)
            {
                PartValue value;
                if(!document.Values.TryGet(part.Id,out value)) continue;
                int index=0;
                foreach(var parameter in value.All())
                {
                    var provenance=parameter.Provenance;
                    Row(text,part.Id.Value,(index++).ToString(CultureInfo.InvariantCulture),parameter.Name,parameter.Unit,
                        Number(parameter.Min),Number(parameter.Typ),Number(parameter.Max),provenance.Source.ToString(),
                        provenance.Reference,provenance.PageOrFigure,Number(provenance.UncertaintyPct),provenance.Revision);
                }
            }
            if(document.Breadboards!=null)
            {
                var boards=new List<BreadboardInstance>(document.Breadboards.Boards);
                boards.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id.Value,b.Id.Value));
                foreach(var board in boards)
                {
                    var profile=board.ElectricalProfile;
                    var parameters=new[]{profile.ContactResistance,profile.CopperResistancePerPitch,
                        profile.CopperInductancePerPitch,profile.AdjacentContactCapacitance};
                    int index=0;
                    foreach(var parameter in parameters)
                    {
                        if(parameter==null) continue;
                        var provenance=parameter.Provenance;
                        Row(text,"board:"+board.Id.Value,(index++).ToString(CultureInfo.InvariantCulture),parameter.Name,parameter.Unit,
                            Number(parameter.Min),Number(parameter.Typ),Number(parameter.Max),provenance.Source.ToString(),
                            provenance.Reference,provenance.PageOrFigure,Number(provenance.UncertaintyPct),provenance.Revision);
                    }
                }
                var jumpers=new List<BreadboardJumper>(document.Breadboards.Jumpers);
                jumpers.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));
                foreach(var jumper in jumpers)
                {
                    var parameter=jumper.Resistance;
                    var provenance=parameter.Provenance;
                    Row(text,"jumper:"+jumper.Id,"0",parameter.Name,parameter.Unit,
                        Number(parameter.Min),Number(parameter.Typ),Number(parameter.Max),provenance.Source.ToString(),
                        provenance.Reference,provenance.PageOrFigure,Number(provenance.UncertaintyPct),provenance.Revision);
                }
            }
            return text.ToString();
        }
        private static string Jumpers(LabProject document)
        {
            var text=new StringBuilder();
            Row(text,"id","start_hole","end_hole","role_not_voltage","color_not_connectivity","resistance_typ_ohm","source_kind","provenance","conductor_model","authored_path","bend_count");
            if(document.Breadboards==null) return text.ToString();
            var jumpers=new List<BreadboardJumper>(document.Breadboards.Jumpers);
            jumpers.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id,b.Id));
            foreach(var wire in jumpers)
                Row(text,wire.Id,wire.Start.ToString(),wire.End.ToString(),wire.Role.ToString(),wire.ColorHex,
                    Number(wire.Resistance.Typ),wire.Resistance.Provenance.Source.ToString(),ProvenanceText(wire.Resistance),
                    (wire.Conductor!=null).ToString(),wire.HasAuthoredPath.ToString(),wire.Bends.Count.ToString(CultureInfo.InvariantCulture));
            return text.ToString();
        }
        private static string Boards(LabProject document)
        {
            var text=new StringBuilder();
            Row(text,"board","name","definition","contact_typ_ohm","strip_typ_ohm_per_pitch","rail_split_column_zero_continuous","estimated_parameters","x_m","y_m","z_m","rotation_rad");
            if(document.Breadboards==null) return text.ToString();
            var boards=new List<BreadboardInstance>(document.Breadboards.Boards);
            boards.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Id.Value,b.Id.Value));
            foreach(var board in boards)
                Row(text,board.Id.Value,board.Name,board.DefinitionId,
                    Number(board.ElectricalProfile.ContactResistance.Typ),Number(board.ElectricalProfile.CopperResistancePerPitch.Typ),
                    board.ElectricalProfile.RailSecondSegmentStartsAtColumn.ToString(CultureInfo.InvariantCulture),board.ElectricalProfile.UsesEstimatedParameters.ToString(),
                    Number(board.Placement.X),Number(board.Placement.Y),Number(board.Placement.Z),Number(board.Placement.RotationRadians));
            return text.ToString();
        }
        private static string Instruments(LabProject document)
        {
            var text=new StringBuilder();
            Row(text,"instrument","channel","setting","value","unit_or_qualification");
            if(document.DcSupply!=null)
            {
                foreach(var channel in document.DcSupply.Channels)
                {
                    string n=channel.Number.ToString(CultureInfo.InvariantCulture);
                    Setting(text,"PSU",n,"enabled",channel.Settings.Enabled.ToString());
                    Setting(text,"PSU",n,"positive_hole",channel.Positive?.ToString()??"");
                    Setting(text,"PSU",n,"negative_hole",channel.Negative?.ToString()??"");
                    Setting(text,"PSU",n,"voltage_setpoint",Number(channel.Settings.Voltage),"V, not measured readback");
                    Setting(text,"PSU",n,"current_limit",Number(channel.Settings.CurrentLimit),"A");
                    Setting(text,"PSU",n,"output_resistance",Number(channel.Settings.OutputResistance),"ohm");
                    Setting(text,"PSU",n,"overvoltage",Number(channel.Settings.OverVoltage),"V");
                    Setting(text,"PSU",n,"trip_on_overcurrent",channel.Settings.TripOnOverCurrent.ToString());
                    Setting(text,"PSU",n,"bond_negative",channel.Settings.BondNegativeToGround.ToString());
                    Setting(text,"PSU",n,"output_capacitance",Number(channel.Settings.OutputCapacitanceFarads),"F");
                    Setting(text,"PSU",n,"noise_setting",Number(channel.Settings.NoiseRmsVolts),"V RMS requested, not measured noise");
                }
            }
            if(document.Generator!=null)
            {
                foreach(var channel in document.Generator.Channels)
                {
                    string n=channel.Number.ToString(CultureInfo.InvariantCulture);
                    var settings=channel.Settings;
                    Setting(text,"GEN",n,"enabled",settings.Enabled.ToString());
                    Setting(text,"GEN",n,"positive_hole",channel.Positive?.ToString()??"");
                    Setting(text,"GEN",n,"negative_hole",channel.Negative?.ToString()??"");
                    Setting(text,"GEN",n,"waveform",settings.Waveform.ToString());
                    Setting(text,"GEN",n,"mode",settings.Mode.ToString());
                    Setting(text,"GEN",n,"frequency",Number(settings.FrequencyHz),"Hz");
                    Setting(text,"GEN",n,"amplitude",Number(settings.AmplitudeVpp),"Vpp / "+settings.LoadDisplay);
                    Setting(text,"GEN",n,"offset",Number(settings.OffsetVolts),"V");
                    Setting(text,"GEN",n,"phase",Number(settings.PhaseDegrees),"deg");
                    Setting(text,"GEN",n,"output_resistance",Number(settings.OutputResistance),"ohm");
                    Setting(text,"GEN",n,"bond_negative",settings.BondNegative.ToString());
                    Setting(text,"GEN",n,"output_capacitance",Number(settings.OutputCapacitanceFarads),"F");
                }
            }
            if(document.Scope!=null)
            {
                var scope=document.Scope;
                Setting(text,"SCOPE","all","topology",scope.InputTopology.ToString());
                Setting(text,"SCOPE","all","mode",scope.Settings.Mode.ToString());
                Setting(text,"SCOPE","all","timebase",Number(scope.Settings.SecondsPerDivision),"s/div");
                Setting(text,"SCOPE","all","sample_request",Number(scope.Settings.StepSeconds),"s, not execution proof");
                Setting(text,"SCOPE","all","trigger_channel",scope.Settings.TriggerChannel.ToString(CultureInfo.InvariantCulture));
                Setting(text,"SCOPE","all","trigger_level",Number(scope.Settings.TriggerLevelVolts),"V");
                Setting(text,"SCOPE","all","bond_common",scope.Settings.BondCommonToGround.ToString());
                foreach(var channel in scope.Channels)
                {
                    string n=channel.Number.ToString(CultureInfo.InvariantCulture);
                    var settings=channel.Settings;
                    Setting(text,"SCOPE",n,"enabled",settings.Enabled.ToString(),"disabled display does not remove load");
                    Setting(text,"SCOPE",n,"tip_hole",channel.Tip?.ToString()??"");
                    Setting(text,"SCOPE",n,"return_hole",channel.Ground?.ToString()??"");
                    Setting(text,"SCOPE",n,"coupling",settings.Coupling.ToString());
                    Setting(text,"SCOPE",n,"probe_factor",settings.ProbeFactor.ToString(CultureInfo.InvariantCulture));
                    Setting(text,"SCOPE",n,"volts_per_div",Number(settings.VoltsPerDivision),"V/div");
                    Setting(text,"SCOPE",n,"input_R",Number(settings.InputResistanceOhms),"ohm");
                    Setting(text,"SCOPE",n,"input_C",Number(settings.InputCapacitanceFarads),"F");
                    Setting(text,"SCOPE",n,"receiver_bandwidth",Number(settings.ReceiverBandwidthHz),"Hz, 0=unbounded numerical receiver");
                    Setting(text,"SCOPE",n,"adc_bits",settings.AdcBits.ToString(CultureInfo.InvariantCulture),"0=disabled");
                }
            }
            return text.ToString();
        }
        private static void Setting(StringBuilder text,string instrument,string channel,string name,string value,string qualification="")
        {
            Row(text,instrument,channel,name,value,qualification);
        }
        private static string Number(double? value)
        {
            return value.HasValue?value.Value.ToString("G17",CultureInfo.InvariantCulture):"";
        }
        private static string ProvenanceText(ParameterSpec value)
        {
            return value==null?"":value.Provenance.ToString();
        }
        private static void Row(StringBuilder text,params string[] fields)
        {
            for(int i=0;i<fields.Length;i++)
            {
                if(i>0) text.Append(',');
                string field=fields[i]??"";
                // Explicit quoting handles paths, custom names, newlines and
                // Unicode. This is literal CSV; import string columns as text.
                text.Append('"').Append(field.Replace("\"","\"\"")).Append('"');
            }
            text.Append('\n');
        }
    }
}
