using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransientStepWorkTests
    {
        private static readonly NetId A=new NetId("work.a"),G=new NetId("work.g");
        private static TransientBranchState C(double time,double v,double i,bool known=true)
        { return new TransientBranchState(new ComponentInstanceId("work.c"),A,G,time,v,i,.5*v*v,true,currentDetermined:known,kind:ElementKind.Capacitor); }
        private static TransientBranchState Source(double time,double v,double i)
        { return new TransientBranchState(new ComponentInstanceId("work.v"),A,G,time,v,i,0,false,kind:ElementKind.VoltageSource); }
        internal static void Run()
        {
            var initial=new[]{C(0,0,0,false),Source(0,0,0)};
            var next=new[]{C(1,1,1),Source(1,1,-1)};
            var be=new TransientStepWork(initial,next,IntegrationMethod.BackwardEuler);
            SelfTestHost.Check(be.AllQuadratureWorkAvailable&&be.KnownTerminalQuadratureSumJoules==0
                &&be.StoredEnergyChangeJoules==.5&&be.KnownStorageQuadratureDefectJoules==.5
                &&be.KnownEnergyAccountingResidualJoules==-.5,
                "step work: exact terminal closure does not conceal BE storage quadrature defect or imply energy accuracy");
            var trapUnknown=new TransientStepWork(initial,next,IntegrationMethod.Trapezoidal);
            SelfTestHost.Check(!trapUnknown.AllQuadratureWorkAvailable&&trapUnknown.UnavailableWorkBranchCount==1
                &&!trapUnknown.RelativeEnergyAccountingResidual.HasValue&&!trapUnknown.RelativeTerminalQuadratureResidual.HasValue,
                "step work: unknown initial capacitor current withholds trapezoidal work and relative closure");
            var ledger1=new TransientWorkLedger(null,be);
            var later=new[]{C(2,2,1),Source(2,2,-1)};
            var step2=new TransientStepWork(next,later,IntegrationMethod.BackwardEuler,true);
            var ledger2=new TransientWorkLedger(ledger1,step2);
            SelfTestHost.Check(ledger1.AcceptedIntervalCount==1&&ledger1.EndSeconds==1&&ledger1.StoredEnergyChangeJoules==.5
                &&ledger2.AcceptedIntervalCount==2&&ledger2.LawBoundaryIntervalCount==1&&ledger2.StoredEnergyChangeJoules==2
                &&ledger2.KnownTerminalQuadratureSumJoules==0&&ledger2.KnownEnergyAccountingResidualJoules==-1,
                "accepted work ledger: immutable contiguous accepted updates preserve signs and model state-energy change");
            var changed=new[]{C(2,2,1),new TransientBranchState(new ComponentInstanceId("work.v"),G,A,2,-2,1,0,false,kind:ElementKind.CurrentSource)};
            var regulator=new TransientStepWork(next,changed,IntegrationMethod.BackwardEuler,true);
            SelfTestHost.Check(regulator.UnavailableWorkBranchCount==1&&!regulator.RelativeEnergyAccountingResidual.HasValue,
                "step work: regulator CV-to-CC branch reversal is qualified as unavailable quadrature, not a solver-breaking identity error");
            var disappeared=new TransientStepWork(next,new[]{C(2,2,1)},IntegrationMethod.BackwardEuler,true);
            SelfTestHost.Check(disappeared.Branches.Count==2&&disappeared.UnavailableWorkBranchCount==1,
                "step work: removed/OFF source remains an unavailable work row, not silent zero work");
            var appeared=new TransientStepWork(new[]{C(1,1,1)},later,IntegrationMethod.BackwardEuler,true);
            SelfTestHost.Check(appeared.Branches.Count==2&&appeared.UnavailableWorkBranchCount==1,
                "step work: newly active source does not acquire a fictitious prior endpoint");
            bool methodRefused=false;
            try { new TransientWorkLedger(ledger1,new TransientStepWork(next,later,IntegrationMethod.Trapezoidal)); }
            catch(ArgumentException) { methodRefused=true; }
            SelfTestHost.Check(methodRefused&&ledger2.KnownEnergyAccountingMagnitudeJoules.HasValue
                &&ledger2.KnownEnergyAccountingMagnitudeJoules.Value>=Math.Abs(ledger2.KnownEnergyAccountingResidualJoules.Value),
                "accepted work ledger: quadrature method cannot silently change and relative residual normalization is exposed");
            bool refused=false;
            try { new TransientWorkLedger(ledger2,be); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"accepted work ledger: out-of-order or repeated intervals cannot accumulate twice");
        }
    }
}
