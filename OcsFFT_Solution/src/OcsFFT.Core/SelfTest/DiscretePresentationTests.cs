using System;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class DiscretePresentationTests
    {
        public static void Run()
        {
            foreach(var template in PartLibrary.All)
            {
                if(template.IsSource) continue;
                var card=DiscretePartCard.Create(template);
                SelfTestHost.Check(card.Sections.Count>=5,"discrete card separates identity, geometry, terminals, parameters and validity");
                SelfTestHost.Check(!card.SourceBound,"generic profile does not become manufacturer source data in rich view");
                SelfTestHost.Check(card.Title.Length>0&&card.Polarity.Length>0,"card has model identity and explicit pin orientation");
                bool missing=false;
                foreach(var section in card.Sections)
                    foreach(var row in section.Rows)
                        if(row.State==DiscretePropertyState.Unavailable) missing=true;
                SelfTestHost.Check(missing,"unimplemented/unavailable specifications remain visible rather than guessed");
            }
            var cap=PartLibrary.Find(new ComponentDefinitionId("capacitor.film.polypropylene.generic"));
            double priorDefault=cap.Default.Typ;
            var comparison=DiscreteFamilyComparison.AtFrequency(DiscreteFamily.Capacitor,1000,1e-7,cap.Definition.Value);
            SelfTestHost.Check(comparison.UsesCommonPrimary&&comparison.Rows.Count>1,"family comparison can hold primary constant while inspecting explicit parasitics");
            int selected=0;
            foreach(var row in comparison.Rows) if(row.IsSelected) selected++;
            SelfTestHost.Check(selected==1,"family comparison identifies exact selected definition");
            SelfTestHost.Check(cap.Default.Typ==priorDefault,"comparison does not modify source template defaults");
            foreach(var row in comparison.Rows)
                if(row.GeometryOwned) SelfTestHost.Check(!row.CommonPrimaryApplied,"physical geometry is not refitted to fabricate a common primary in family comparison");
            SelfTestHost.CheckThrows<ArgumentException>(()=>DiscreteFamilyComparison.AtFrequency(DiscreteFamily.Diode,1000,1e-9),"diodes cannot be normalized as linear passives");
            var diode=PartLibrary.Find(new ComponentDefinitionId("diode.rectifier.generic"));
            var originalDiodeValue=diode.NewValue();
            var voltageWindow=new JunctionExtension(
                new ParameterSpec("BV","V",0,0,0,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                new ParameterSpec("IBV","A",0,0,0,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                new ParameterSpec("VbrSlope","V",0,0,0,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                new ParameterSpec("BVtemp","V/K",0,0,0,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                new ParameterSpec("Iphoto","A",0,0,0,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                new ParameterSpec("Vmin","V",-.1,-.1,-.1,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                new ParameterSpec("Vmax","V",1,1,1,new Provenance(SourceKind.UserDefined,"explicit preview window")),
                "Explicit reverse validity range for preview regression");
            var boundedDiodeValue=new PartValue(originalDiodeValue.Primary,originalDiodeValue.Source,
                originalDiodeValue.SeriesResistance,junction:voltageWindow);
            var preview=DiscreteJunctionPreview.Sample(diode,boundedDiodeValue,0,1,300,17);
            SelfTestHost.Check(preview.Points.Count==17&&preview.Points[0].TerminalVoltage==0&&preview.Points[16].TerminalVoltage==1,"junction preview keeps explicit endpoint voltages");
            SelfTestHost.Check(preview.Points[0].CurrentAmps==0,"zero-terminal junction preview preserves exact zero current");
            double prior=double.NegativeInfinity;
            foreach(var point in preview.Points)
            {
                SelfTestHost.Check(point.CurrentAmps>=prior&&double.IsFinite(point.DifferentialConductance),"sampled implemented terminal law is monotone and finite");
                prior=point.CurrentAmps;
            }
            SelfTestHost.CheckThrows<InvalidOperationException>(()=>DiscreteJunctionPreview.Sample(diode,boundedDiodeValue,-1,1,300,17),"preview refuses to cross an explicitly declared reverse-validity boundary");
            SelfTestHost.CheckThrows<ArgumentException>(()=>DiscreteJunctionPreview.Sample(diode,diode.NewValue(),0,1,double.NaN,17),"preview refuses nonfinite temperature");
            SelfTestHost.Check(preview.Csv().Contains("uses_linear_continuation"),"junction preview exports its numerical continuation flag rather than hiding it");
        }
    }
}
