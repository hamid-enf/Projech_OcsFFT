using System;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class JunctionExtensionTests
    {
        public static void Run()
        {
            var p=new Provenance(SourceKind.UserDefined,"Source fixture, not calibration");
            var saturation=ParameterSpec.Exact("Is","A",1e-12,p);
            var emission=ParameterSpec.Exact("n","",1.5,p);
            foreach(bool symmetric in new[]{false,true})
            foreach(double rs in new[]{0.0,2.0,100.0})
            {
                var extension=JunctionExtension.Educational(5.1,.001,.12,0,-20,20,"Source fixture",symmetric);
                var model=new DiodeModel(saturation,emission,ParameterSpec.Exact("Rs","ohm",rs,p),300,extension:extension);
                foreach(double voltage in new[]{-7.0,-5.1,-1.0,0.0,.1,1.0,5.1,7.0})
                {
                    double current=model.Current(voltage,out double derivative);
                    const double h=1e-6;
                    double finite=(model.Current(voltage+h,out _)-model.Current(voltage-h,out _))/(2*h);
                    SelfTestHost.Check(double.IsFinite(current)&&derivative>=0,"extended current finite and monotone");
                    SelfTestHost.Check(Math.Abs(finite-derivative)<=Math.Max(1e-9,Math.Abs(derivative)*1e-4),"extended analytic terminal Jacobian includes series resistance");
                    if(symmetric)
                        SelfTestHost.Check(Math.Abs(current+model.Current(-voltage,out _))<=Math.Max(1e-12,Math.Abs(current)*1e-9),"symmetric clamp odd conduction");
                }
                SelfTestHost.CheckThrows<InvalidOperationException>(()=>model.CheckValidity(21),"explicit terminal range refuses extrapolation");
                var value=new PartValue(saturation,emission,ParameterSpec.Exact("Rs","ohm",rs,p),junction:extension);
                var sweep=JunctionOperatingSweep.Create(value,-7,7);
                foreach(var sample in sweep.Samples)
                    SelfTestHost.Check(Math.Abs(sample.TerminalPower-sample.SeriesLoss-sample.JunctionElectricalPower)<=Math.Max(1e-9,Math.Abs(sample.TerminalPower)*1e-9),"electrical terminal power partitions into series and junction power");
                SelfTestHost.Check(sweep.ToCsv().Contains("junction_electrical_power_W"),"power export keeps junction electrical power distinct from heat");
            }
            var photo=JunctionExtension.Educational(0,0,0,0,-10,5,"Dark fixture").WithOpticalDrive(.001,.5,p);
            var optical=new DiodeModel(saturation,emission,ParameterSpec.Exact("Rs","ohm",0,p),300,extension:photo);
            SelfTestHost.Check(Math.Abs(optical.Current(0,out _)+.0005)<1e-14,"imposed optical watts times responsivity drives signed short circuit current");
            SelfTestHost.CheckThrows<ArgumentException>(()=>photo.WithOpticalDrive(-1,.5,p),"negative incident optical power refused");
            foreach(var profile in DiscreteLibraryProfiles.All)
            {
                if(!profile.Footprint.IsSmdCarrier) continue;
                SelfTestHost.Check(profile.Limitations.Contains("ASSEMBLY"),"SMD carrier never represented as bare SMD footprint");
                SelfTestHost.Check(profile.Footprint.PinPitchM>profile.Footprint.LeadDiameterM,"carrier terminals separated");
            }
        }
    }
}
