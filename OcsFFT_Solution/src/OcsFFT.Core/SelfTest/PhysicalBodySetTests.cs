using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class PhysicalBodySetTests
    {
        public static void Run()
        {
            BareDevice();
            SeparateCarrier();
            CarrierDimensions();
            RaisedOriginal();
            RotatedCarrier();
            OriginalUnchanged();
            EmptyInterveningAir();
            ContactsIdentifyRoles();
            ContactsRetainEveryPair();
            ContactsAreSymmetric();
            SetContainment();
            DefensiveCopy();
            ReadOnlyBoxes();
            ReadOnlyContacts();
            DuplicateRolesRefused();
            InvalidSets();
            InvalidContacts();
            WorkspaceGuard();
            ScopeBoundary();
        }
        private static PlanarBodyBox Box(double x,string role,double z=0)
        {
            return new PlanarBodyBox(x,0,z,.01,.002,.001,0,role);
        }
        private static PhysicalBodySet Single(double x=0,string role="test-body",double z=0)
        {
            return new PhysicalBodySet(new[] {Box(x,role,z)});
        }
        private static void BareDevice()
        {
            var part=Primitive();
            var pose=new Placement(.1,.2,.03,0);
            var bodies=PhysicalBodySet.Retained(part,pose);
            var original=ProjectPhysicalEnvelope.Create(part,pose);
            Check(bodies.Boxes.Count==1,"bare device has no invented breakout PCB");
            Near(bodies.Envelope.MinX,original.MinX,"bare body minimum x");
            Near(bodies.Envelope.MaxX,original.MaxX,"bare body maximum x");
            Near(bodies.Envelope.MinY,original.MinY,"bare body minimum y");
            Near(bodies.Envelope.MaxY,original.MaxY,"bare body maximum y");
            Near(bodies.Envelope.MinZ,original.MinZ,"bare body minimum z");
            Near(bodies.Envelope.MaxZ,original.MaxZ,"bare body maximum z");
        }
        private static void SeparateCarrier()
        {
            var bodies=PhysicalBodySet.Retained(Primitive().WithCarrier(),new Placement());
            Check(bodies.Boxes.Count==2,"original device and separate PCB represented independently");
            Check(bodies.Boxes[0].Role=="original-device-body-and-actuator","original device role explicit");
            Check(bodies.Boxes[1].Role=="separate-breakout-pcb","carrier is not a replacement original device");
            Check(bodies.Boxes[0].Z>bodies.Boxes[1].Z,"original device physically lifted above PCB");
        }
        private static void CarrierDimensions()
        {
            var part=Primitive().WithCarrier();
            var bodies=PhysicalBodySet.Retained(part,new Placement());
            var pcb=bodies.Boxes[1];
            Near(pcb.HalfLength,part.Carrier.Length*.5,"PCB actual carrier length");
            Near(pcb.HalfWidth,part.Carrier.Width*.5,"PCB actual carrier width");
            Near(pcb.HalfHeight,DipBreakoutCarrier.BoardThickness*.5,"PCB thickness is not entire lifted assembly height");
            Near(pcb.Z,0,"PCB centred at assembly pose height");
        }
        private static void RaisedOriginal()
        {
            var bare=Primitive();
            var carried=bare.WithCarrier();
            var original=ProjectPhysicalEnvelope.Create(bare,new Placement());
            var body=PhysicalBodySet.Retained(carried,new Placement()).Boxes[0];
            Near(body.HalfLength,(original.MaxX-original.MinX)*.5,"carrier does not enlarge original body length");
            Near(body.HalfWidth,(original.MaxY-original.MinY)*.5,"carrier does not enlarge original body width");
            Near(body.HalfHeight,(original.MaxZ-original.MinZ)*.5,"carrier does not enlarge original body height");
            Near(body.Z,(original.MinZ+original.MaxZ)*.5+carried.Carrier.BodyLift,"original body offset includes exact carrier lift");
        }
        private static void RotatedCarrier()
        {
            var part=Primitive().WithCarrier();
            var pose=new Placement(.1,-.1,.02,.731);
            var bodies=PhysicalBodySet.Retained(part,pose);
            foreach(var box in bodies.Boxes)
                Near(box.Angle,pose.RotationRadians,"all assembly body solids share rigid planar angle");
            Near(bodies.Boxes[1].X,pose.X,"rotated PCB follows assembly centre x");
            Near(bodies.Boxes[1].Y,pose.Y,"rotated PCB follows assembly centre y");
            Near(bodies.Boxes[1].Z,pose.Z,"rotation does not shift PCB z");
        }
        private static void OriginalUnchanged()
        {
            var part=Primitive().WithCarrier();
            string before=Bytes(part);
            var originalCarrier=part.Carrier;
            PhysicalBodySet.Retained(part,new Placement(.1,.1,.02,.31));
            Check(Bytes(part)==before,"body decomposition does not rewrite original construction");
            Check(ReferenceEquals(part.Carrier,originalCarrier),"body decomposition does not change actual carrier metadata");
            CheckPins(part.WithoutCarrier(),part);
        }
        private static void EmptyInterveningAir()
        {
            var lower=Box(0,"lower",0);
            var upper=Box(0,"upper",.01);
            var assembly=new PhysicalBodySet(new[] {lower,upper});
            var intruder=Single(0,"between",.005);
            Check(assembly.Envelope.Intersects(intruder.Envelope),"combined broad bounds include intervening air");
            Check(!assembly.Intersects(intruder),"air gap between separate solids is not filled with invented material");
            Check(!assembly.Contains(new IsolatedPackagePoint(0,0,.005)),"set containment does not use union AABB as solid");
        }
        private static void ContactsIdentifyRoles()
        {
            var a=Single(0,"original-body");
            var b=Single(.005,"other-PCB");
            var contacts=a.Contacts(b);
            Check(contacts.Count==1,"single pair generates single contact");
            Check(contacts[0].FirstRole=="original-body","contact preserves candidate solid role");
            Check(contacts[0].SecondRole=="other-PCB","contact preserves obstacle solid role");
        }
        private static void ContactsRetainEveryPair()
        {
            var a=new PhysicalBodySet(new[] {Box(0,"a1"),Box(.001,"a2")});
            var b=new PhysicalBodySet(new[] {Box(0,"b1"),Box(.001,"b2")});
            Check(a.Contacts(b).Count==4,"all colliding solid role pairs retained");
            Check(a.Contacts(b).Select(c=>c.FirstRole+":"+c.SecondRole).Distinct().Count()==4,"no repeated or missing solid pair");
            Check(a.Intersects(b),"set any-contact predicate");
        }
        private static void ContactsAreSymmetric()
        {
            var a=new PhysicalBodySet(new[] {Box(0,"a1"),Box(.02,"a2")});
            var b=new PhysicalBodySet(new[] {Box(.03,"b1"),Box(.1,"b2")});
            var forward=a.Contacts(b).Select(c=>c.FirstRole+":"+c.SecondRole).OrderBy(x=>x).ToArray();
            var reverse=b.Contacts(a).Select(c=>c.SecondRole+":"+c.FirstRole).OrderBy(x=>x).ToArray();
            Check(forward.SequenceEqual(reverse),"set contacts independent of pair evaluation order");
            Check(!Single().Intersects(Single(.1)),"well separated sets have no contact");
        }
        private static void SetContainment()
        {
            var set=new PhysicalBodySet(new[] {Box(0,"first"),Box(.1,"second")});
            Check(set.Contains(new IsolatedPackagePoint(0,0,0)),"point in first component solid");
            Check(set.Contains(new IsolatedPackagePoint(.1,0,0)),"point in second component solid");
            Check(!set.Contains(new IsolatedPackagePoint(.05,0,0)),"point between separated solids not contained");
        }
        private static void DefensiveCopy()
        {
            var input=new[] {Box(0,"first")};
            var set=new PhysicalBodySet(input);
            input[0]=Box(.1,"replacement");
            Near(set.Boxes[0].X,0,"caller array replacement does not mutate captured set");
            Check(set.Boxes[0].Role=="first","captured solid role immutable after array edit");
        }
        private static void ReadOnlyBoxes()
        {
            var list=(System.Collections.Generic.IList<PlanarBodyBox>)Single().Boxes;
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Clear(),"body boxes read only");
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Add(Box(0,"new")),"body boxes cannot be extended by caller");
        }
        private static void ReadOnlyContacts()
        {
            var list=(System.Collections.Generic.IList<BodyBoxContact>)Single().Contacts(Single());
            SelfTestHost.CheckThrows<NotSupportedException>(()=>list.Clear(),"contact list read only");
            Check(list.Count==1,"refused mutation preserves contact findings");
        }
        private static void DuplicateRolesRefused()
        {
            Reject(()=>new PhysicalBodySet(new[] {Box(0,"same"),Box(.1,"same")}),"duplicate role ambiguous solid identity");
            var set=new PhysicalBodySet(new[] {Box(0,"role"),Box(.1,"Role")});
            Check(set.Boxes.Count==2,"solid roles use explicit ordinal identity");
        }
        private static void InvalidSets()
        {
            Reject(()=>new PhysicalBodySet(Array.Empty<PlanarBodyBox>()),"empty body set");
            Reject(()=>new PhysicalBodySet(new[] {Box(0,"a"),null}),"null solid member");
            Reject(()=>new PhysicalBodySet(Enumerable.Range(0,17).Select(i=>Box(0,"body"+i))),"body decomposition count budget");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>new PhysicalBodySet(null),"null body input");
        }
        private static void InvalidContacts()
        {
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>Single().Contacts(null),"null obstacle set");
            Reject(()=>Single().Contacts(Single(),-.001),"negative set margin");
            Reject(()=>Single().Contacts(Single(),.021),"oversize set margin");
            Reject(()=>Single().Contacts(Single(),double.NaN),"nonfinite set margin");
        }
        private static void WorkspaceGuard()
        {
            Reject(()=>PhysicalBodySet.Retained(Primitive(),new Placement(.6,0,0,0)),"retained decomposition respects supported workspace");
            SelfTestHost.CheckThrows<ArgumentNullException>(()=>PhysicalBodySet.Retained(null,new Placement()),"missing retained construction");
        }
        private static void ScopeBoundary()
        {
            string scope=Single().Scope;
            Check(scope.Contains("conductor"),"body-only scope does not silently claim conductor clearance");
            Check(scope.Contains("equipment"),"body-only scope excludes equipment review");
            Check(scope.Contains("separate"),"device/PCB distinction explicit");
        }
    }
}
