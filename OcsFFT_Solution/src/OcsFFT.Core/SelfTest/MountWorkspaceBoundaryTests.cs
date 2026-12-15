using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;
using static Enf.OcsFFT.Core.CarrierBoundaryFixture;
using static Enf.OcsFFT.Core.MountMotionFixture;

namespace Enf.OcsFFT.Core
{
    internal static class MountWorkspaceBoundaryTests
    {
        public static void Run()
        {
            Interior();
            NullPart();
            PositiveX();
            NegativeX();
            PositiveY();
            NegativeY();
            Ceiling();
            Floor();
            CarrierLargerThanBody();
            BareLeadOutside();
            RotatedCarrier();
            MutableX();
            MutableY();
            MutableZ();
            MutableAngle();
            OriginNotMutation();
            TranslateOutsideImmutable();
            DropOutsideImmutable();
            FreePlacementOutsideImmutable();
            BoundaryConstant();
        }
        private static void Interior()
        {
            var source=Free();
            PhysicalMountGeometry.RequireWorkspace(source.PhysicalParts.Require(Owner),Current(source));
            var box=ProjectPhysicalEnvelope.Create(source.PhysicalParts.Require(Owner),Current(source));
            Check(box.MinX>=-.5&&box.MaxX<=.5,"accepted interior carrier includes complete x envelope");
        }
        private static void NullPart()
        {
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(null,new Placement()),"null workspace package");
        }
        private static void PositiveX()
        {
            var part=Primitive().WithCarrier();
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(.5,0,.03,0)),"body centre at positive x edge cannot hide protruding package");
        }
        private static void NegativeX()
        {
            var part=Primitive().WithCarrier();
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(-.5,0,.03,0)),"negative x carrier overhang refused");
        }
        private static void PositiveY()
        {
            var part=Primitive().WithCarrier();
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(0,.5,.03,0)),"positive y carrier overhang refused");
        }
        private static void NegativeY()
        {
            var part=Primitive().WithCarrier();
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(0,-.5,.03,0)),"negative y carrier overhang refused");
        }
        private static void Ceiling()
        {
            var part=Primitive().WithCarrier();
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(0,0,.5,0)),"lifted original device cannot leave workspace ceiling");
        }
        private static void Floor()
        {
            var part=Primitive().WithCarrier();
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(0,0,-.5,0)),"PCB or protruding header cannot leave workspace floor");
        }
        private static void CarrierLargerThanBody()
        {
            var part=Primitive().WithCarrier(.00254,.0508);
            var pose=new Placement(0,.48,.03,0);
            Check(part.Carrier.Width>.04,"wide-carrier witness has real separate large PCB");
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,pose),"carrier outline not just original device body participates in workspace bound");
        }
        private static void BareLeadOutside()
        {
            var part=Primitive();
            var c=part.Construction();
            double halfBody=c.Length*.5;
            double largest=Math.Max(Math.Abs(part.LocalEndpoint("P").X),Math.Abs(part.LocalEndpoint("N").X));
            Check(largest>halfBody,"bare witness has original leads extending outside body");
            double centre=.5-(halfBody+largest)*.5;
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(centre,0,.03,0)),"terminal inventory checked even when bare body fits workspace");
        }
        private static void RotatedCarrier()
        {
            var part=Primitive().WithCarrier(.00254,.0508);
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(part,new Placement(.48,0,.03,Math.PI*.5)),"rotated wide carrier exceeds x extent despite unrotated width along y");
        }
        private static void MutableX()
        {
            var pose=new Placement();
            pose.X=double.NaN;
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(Primitive(),pose),"mutable NaN x bound");
        }
        private static void MutableY()
        {
            var pose=new Placement();
            pose.Y=double.PositiveInfinity;
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(Primitive(),pose),"mutable infinite y bound");
        }
        private static void MutableZ()
        {
            var pose=new Placement();
            pose.Z=double.NegativeInfinity;
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(Primitive(),pose),"mutable infinite z bound");
        }
        private static void MutableAngle()
        {
            var pose=new Placement();
            pose.RotationRadians=double.NaN;
            Reject(()=>PhysicalMountGeometry.RequireWorkspace(Primitive(),pose),"mutable NaN angle bound");
        }
        private static void OriginNotMutation()
        {
            var part=Primitive().WithCarrier();
            string before=Bytes(part);
            PhysicalMountGeometry.RequireWorkspace(part,new Placement(0,0,.03,0));
            Check(Bytes(part)==before,"workspace validation cannot recenter original package");
        }
        private static void TranslateOutsideImmutable()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.Translate(source,Owner,.5,0),"out-of-workspace free translate transactional refusal");
        }
        private static void DropOutsideImmutable()
        {
            var source=SeatedPrimitive();
            RefuseUnchanged(source,()=>PhysicalCarrierPlacement.Drop(source,Owner,new Placement(0,.5,.04,0),Board(source).Id),"outside drop cannot detach previous occupied headers");
        }
        private static void FreePlacementOutsideImmutable()
        {
            var source=Free();
            RefuseUnchanged(source,()=>PhysicalRetainedMotion.PlaceFree(source,Owner,new Placement(0,0,.5,0)),"outside free placement cannot publish partial mutation");
        }
        private static void BoundaryConstant()
        {
            Near(PhysicalMountGeometry.WorkspaceHalfSize,.5,"interaction respects existing one-metre physical workspace domain");
        }
    }
}
