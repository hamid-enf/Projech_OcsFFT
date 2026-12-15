using System;
using Enf.OcsFFT.Core.Lab.Domain;
using static Enf.OcsFFT.Core.SwitchBoundaryFixture;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchCommandValueBoundaryTests
    {
        public static void Run()
        {
            IdBounds();
            TimeBounds();
            NonfiniteTime();
            KindBounds();
            PositionBounds();
            PoleBounds();
            SelectMetadata();
            PressMetadata();
            ReleaseMetadata();
            ResetMetadata();
            FieldMetadata();
            FieldBounds();
            ExactValues();
            CaseIdentity();
            NoNormalization();
            SourceUnchanged();
        }
        private static SwitchActuationCommand Make(SwitchCommandKind kind,int position=0,int? pole=null,double field=0)
        {
            return new SwitchActuationCommand("fixture.command",.02,kind,position,pole,field);
        }
        private static void IdBounds()
        {
            Reject(()=>new SwitchActuationCommand(null,.02,SwitchCommandKind.Press),"command identity cannot be absent");
            Reject(()=>new SwitchActuationCommand("bad id",.02,SwitchCommandKind.Press),"command identity cannot contain whitespace");
            Reject(()=>new SwitchActuationCommand(new string('c',121),.02,SwitchCommandKind.Press),"command identity above budget refused");
            Check(new SwitchActuationCommand(new string('c',120),.02,SwitchCommandKind.Press).Id.Length==120,"maximum command identity accepted");
        }
        private static void TimeBounds()
        {
            Reject(()=>new SwitchActuationCommand("c",0,SwitchCommandKind.Press),"time zero command cannot replace rest initial condition");
            Reject(()=>new SwitchActuationCommand("c",-.01,SwitchCommandKind.Press),"negative command time refused");
            Reject(()=>new SwitchActuationCommand("c",1000001,SwitchCommandKind.Press),"command beyond time support refused");
            Check(new SwitchActuationCommand("c",double.Epsilon,SwitchCommandKind.Press).Seconds==double.Epsilon,"existing minimum positive command time retained exactly");
            Check(new SwitchActuationCommand("c",1000000,SwitchCommandKind.Press).Seconds==1000000,"maximum command clock accepted");
        }
        private static void NonfiniteTime()
        {
            Reject(()=>new SwitchActuationCommand("c",double.NaN,SwitchCommandKind.Press),"NaN command time refused");
            Reject(()=>new SwitchActuationCommand("c",double.PositiveInfinity,SwitchCommandKind.Press),"infinite command time refused");
            Reject(()=>new SwitchActuationCommand("c",double.NegativeInfinity,SwitchCommandKind.Press),"negative infinite command time refused");
        }
        private static void KindBounds()
        {
            Reject(()=>Make((SwitchCommandKind)999),"unknown command kind refused");
            foreach(var kind in Enum.GetValues<SwitchCommandKind>()) Check(Make(kind).Kind==kind,"existing command kind retained explicitly");
        }
        private static void PositionBounds()
        {
            Reject(()=>Make(SwitchCommandKind.Select,-1),"negative selector target refused");
            Reject(()=>Make(SwitchCommandKind.Select,16),"selector target beyond fifteen refused");
            Check(Make(SwitchCommandKind.Select,15).Position==15,"maximum command target accepted before model binding");
        }
        private static void PoleBounds()
        {
            Reject(()=>Make(SwitchCommandKind.Select,pole:-1),"negative command pole refused");
            Reject(()=>Make(SwitchCommandKind.Select,pole:8),"command pole beyond seven refused");
            Check(Make(SwitchCommandKind.Select,pole:7).Pole==7,"maximum standalone command pole accepted");
        }
        private static void SelectMetadata()
        {
            var c=Make(SwitchCommandKind.Select,1,0);
            Check(c.Position==1&&c.Pole==0,"select retains explicit target/pole");
            Reject(()=>Make(SwitchCommandKind.Select,1,0,.01),"select cannot smuggle magnetic field");
        }
        private static void PressMetadata()
        {
            Reject(()=>Make(SwitchCommandKind.Press,1),"press cannot carry selector target");
            Reject(()=>Make(SwitchCommandKind.Press,pole:0),"press cannot carry independent pole");
            Reject(()=>Make(SwitchCommandKind.Press,field:.01),"press cannot carry magnetic field");
        }
        private static void ReleaseMetadata()
        {
            Reject(()=>Make(SwitchCommandKind.Release,1),"release cannot carry selector target");
            Reject(()=>Make(SwitchCommandKind.Release,pole:0),"release cannot carry selector pole");
            Check(Make(SwitchCommandKind.Release).Position==0,"release retains explicit neutral target metadata");
        }
        private static void ResetMetadata()
        {
            Reject(()=>Make(SwitchCommandKind.Reset,1),"reset cannot carry selector target");
            Reject(()=>Make(SwitchCommandKind.Reset,field:.01),"reset cannot carry magnetic field");
            Check(Make(SwitchCommandKind.Reset).Pole==null,"reset has no implicit selected pole");
        }
        private static void FieldMetadata()
        {
            Reject(()=>Make(SwitchCommandKind.MagneticField,1,field:.01),"field cannot carry selector target");
            Reject(()=>Make(SwitchCommandKind.MagneticField,pole:0,field:.01),"uniform field command cannot select hidden pole");
            Check(Make(SwitchCommandKind.MagneticField,field:-.01).FieldTesla== -.01,"field command retains signed imposed field");
        }
        private static void FieldBounds()
        {
            Reject(()=>Make(SwitchCommandKind.MagneticField,field:10.01),"field above ten tesla support refused");
            Reject(()=>Make(SwitchCommandKind.MagneticField,field:-10.01),"field below negative support refused");
            Reject(()=>Make(SwitchCommandKind.MagneticField,field:double.NaN),"NaN imposed field refused");
            Reject(()=>Make(SwitchCommandKind.MagneticField,field:double.PositiveInfinity),"infinite imposed field refused");
            Check(Make(SwitchCommandKind.MagneticField,field:10).FieldTesla==10,"positive field endpoint accepted");
            Check(Make(SwitchCommandKind.MagneticField,field:-10).FieldTesla== -10,"negative field endpoint accepted");
        }
        private static void ExactValues()
        {
            var c=new SwitchActuationCommand("fixture.command",.0123,SwitchCommandKind.Select,3,2);
            Check(c.Id=="fixture.command","exact command identity retained");
            Check(c.Seconds==.0123,"exact command clock retained");
            Check(c.Position==3&&c.Pole==2,"exact command addressing retained");
            Check(c.FieldTesla==0,"nonfield command does not invent field");
        }
        private static void CaseIdentity()
        {
            var a=new SwitchActuationCommand("Command",.02,SwitchCommandKind.Select,0);
            var b=new SwitchActuationCommand("command",.04,SwitchCommandKind.Select,1);
            var p=Plan(commands:new[] {a,b});
            Check(p.Commands.Count==2,"case-distinct actual command identities remain ordinal");
            Check(p.Receipts[0].Id=="Command"&&p.Receipts[1].Id=="command","receipt identity not case normalized");
        }
        private static void NoNormalization()
        {
            var c=new SwitchActuationCommand("cmd_1.part-2",.02,SwitchCommandKind.Select,1);
            Check(c.Id=="cmd_1.part-2","permitted command identity characters retained");
            Reject(()=>new SwitchActuationCommand(" cmd",.02,SwitchCommandKind.Press),"command identity not silently trimmed");
        }
        private static void SourceUnchanged()
        {
            var c=Make(SwitchCommandKind.Select,1);
            var p=Plan(commands:new[] {c});
            Check(ReferenceEquals(c,p.Commands[0]),"immutable command can be retained without copying");
            Check(c.Position==1&&c.Seconds==.02,"schedule construction cannot mutate source command");
            Check(p.Receipts[0].Id==c.Id,"receipt addresses exact source command");
        }
    }
}
