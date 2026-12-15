using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class BodyBoxContact
    {
        public string FirstRole { get; }
        public string SecondRole { get; }
        internal BodyBoxContact(string first,string second)
        {
            FirstRole=first;
            SecondRole=second;
        }
    }
    /// <summary>Small immutable body decomposition. Leads and electrical contacts are not solids here.</summary>
    public sealed class PhysicalBodySet
    {
        public IReadOnlyList<PlanarBodyBox> Boxes { get; }
        public ProjectPhysicalEnvelope Envelope { get; }
        public PhysicalBodySet(IEnumerable<PlanarBodyBox> boxes)
        {
            if(boxes==null) throw new ArgumentNullException(nameof(boxes));
            var array=boxes.Take(17).ToArray();
            if(array.Length==0||array.Length>16||array.Any(b=>b==null))
                throw new ArgumentException("A physical body set requires 1..16 nonnull solids.");
            if(array.Select(b=>b.Role).Distinct(StringComparer.Ordinal).Count()!=array.Length)
                throw new ArgumentException("Body roles must identify distinct independently reviewed solids.");
            Boxes=Array.AsReadOnly(array);
            Envelope=PlanarBodyBox.Union(array);
        }
        public static PhysicalBodySet Retained(ProjectPhysicalPart part,Placement pose)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            PhysicalMountGeometry.RequireWorkspace(part,pose);
            var body=ProjectPhysicalEnvelope.Create(part.WithoutCarrier(),new Placement());
            var devicePose=pose;
            if(part.Carrier!=null) devicePose.Z+=part.Carrier.BodyLift;
            var boxes=new List<PlanarBodyBox> {
                PlanarBodyBox.FromLocal(body,devicePose,"original-device-body-and-actuator")
            };
            if(part.Carrier!=null)
            {
                var carrier=part.Carrier;
                var board=new ProjectPhysicalEnvelope(-carrier.Length*.5,carrier.Length*.5,
                    -carrier.Width*.5,carrier.Width*.5,-DipBreakoutCarrier.BoardThickness*.5,
                    DipBreakoutCarrier.BoardThickness*.5);
                boxes.Add(PlanarBodyBox.FromLocal(board,pose,"separate-breakout-pcb"));
            }
            return new PhysicalBodySet(boxes);
        }
        public IReadOnlyList<BodyBoxContact> Contacts(PhysicalBodySet other,double margin=0)
        {
            if(other==null) throw new ArgumentNullException(nameof(other));
            if(!double.IsFinite(margin)||margin<0||margin>.02)
                throw new ArgumentException("Body-set margin must be a finite 0..20 mm.");
            var contacts=new List<BodyBoxContact>();
            foreach(var first in Boxes)
                foreach(var second in other.Boxes)
                    if(first.Intersects(second,margin))
                        contacts.Add(new BodyBoxContact(first.Role,second.Role));
            return contacts.AsReadOnly();
        }
        public bool Intersects(PhysicalBodySet other,double margin=0)
        {
            return Contacts(other,margin).Count!=0;
        }
        public bool Contains(IsolatedPackagePoint point)
        {
            return Boxes.Any(box=>box.Contains(point));
        }
        public string Scope => "Conservative oriented body prisms, with the raised original device separate from its PCB. Empty intervening air is not a solid; original lead conductors, fanout, header pins, equipment and CAD detail remain separate checks.";
    }
}
