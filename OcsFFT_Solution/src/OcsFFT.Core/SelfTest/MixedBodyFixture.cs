using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MixedBodyFixture
    {
        internal static PartTemplate SimpleNative()
        {
            return PartLibrary.All.First(t=>t.Footprint!=null&&t.Footprint.Style==FootprintStyle.Axial&&
                t.NewValue().Passive?.Tuning==null&&t.NewValue().Passive?.Construction==null&&
                t.NewValue().Passive?.Winding==null&&t.NewValue().Passive?.FilmRoll==null&&
                t.NewValue().Passive?.Layered==null&&t.NewValue().Passive?.Oxide==null&&
                t.NewValue().Passive?.DoubleLayer==null);
        }
        internal static LabProject AddNative(LabProject source,ComponentInstanceId owner,
            Placement pose,PartTemplate template=null)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            template=template??SimpleNative();
            next.Graph.AddComponent(owner,template.Definition,"N1");
            next.Graph.SetPins(owner,template.Pins);
            next.Values.Set(owner,template.NewValue());
            next.Placements.Set(owner,pose);
            return next;
        }
        internal static LabProject CoincidentNative()
        {
            var project=Project(Primitive());
            return AddNative(project,Other,MountMotionFixture.Current(project));
        }
        internal static LabProject Unknown(LabProject source,string id="native.unknown")
        {
            var next=ProjectPhysicalEdits.Copy(source);
            var owner=new ComponentInstanceId(id);
            next.Graph.AddComponent(owner,new ComponentDefinitionId("unresolved.custom"),"X1");
            next.Placements.Set(owner,new Placement(.3,.2,.03,0));
            return next;
        }
        internal static LabProject AddRetained(LabProject source,string id,Placement pose)
        {
            return ProjectPhysicalEdits.Add(source,new ComponentInstanceId(id),Primitive(),pose,"R2");
        }
        internal static void SameDocument(LabProject source,string before,string detail)
        {
            Check(source.ToJson()==before,detail);
        }
    }
}
