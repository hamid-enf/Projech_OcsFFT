using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core
{
    internal static class PeripheralPowerBoundaryTests
    {
        private sealed class Fixture
        {
            internal readonly GeneralIcModel Model;
            internal readonly Dictionary<string,double> Memory=new Dictionary<string,double>();
            internal readonly Dictionary<string,double> Volts;
            internal readonly Dictionary<string,bool> Inputs;
            internal double Seconds;
            internal int Word;
            internal Fixture(GeneralIcFunction function)
            {
                Model=GeneralIcModel.Educational(function);
                Volts=Model.Pins.ToDictionary(pin=>pin,pin=>0.0,StringComparer.Ordinal);
                Inputs=Model.DigitalInputs.ToDictionary(pin=>pin,pin=>false,StringComparer.Ordinal);
                Volts["VDD"]=5;
                Inputs["EN"]=true;
                if(Inputs.ContainsKey("RESETN")) Inputs["RESETN"]=true;
                PeripheralIcHybrid.Initialize(Model,"unit",Memory);
            }
            internal double Read(string key)
            {
                return Memory.TryGetValue(GeneralIcHybrid.Key("unit",key),out double value)?value:0;
            }
            internal int Commit(double seconds)
            {
                if(!double.IsFinite(seconds)||seconds<Seconds)
                    throw new ArgumentException("Ordered finite fixture time required.");
                Seconds=seconds;
                var before=new Dictionary<string,bool>(Inputs,StringComparer.Ordinal);
                Word=PeripheralIcHybrid.Commit(Model,"unit",seconds,pin=>Volts[pin],before,Inputs,Memory);
                return Word;
            }
            internal void Advance(double seconds)
            {
                Commit(Seconds+seconds);
            }
            internal void Disable()
            {
                PeripheralIcHybrid.Disable(Model,"unit",Memory);
            }
        }
        public static void Run()
        {
            PwmThresholds();
            PwmOffsetAndRamp();
            PwmHeldBand();
            PwmTripEquality();
            PwmResetDominance();
            PwmEnableDoesNotClearFault();
            PwmPowerLoss();
            PwmInstanceIsolation();
            BridgeDeadline();
            BridgeReversal();
            BridgeRetarget();
            BridgeBrakeStates();
            BridgeTripEquality();
            BridgeDisableDuringWait();
            BridgePowerLoss();
            BridgeInstanceIsolation();
        }
        private static void Check(bool condition,string message)
        {
            SelfTestHost.Check(condition,"power boundary: "+message);
        }
        private static void PwmThresholds()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            double half=f.Model.V("pwmHysteresis")*.5;
            double offset=f.Model.V("pwmOffset");
            f.Volts["DEMAND"]=offset+half;
            f.Commit(1e-6);
            Check(f.Word==0,"positive hysteresis boundary does not assert initially low gate");
            Check(f.Read("latch")==0,"positive equality retains low comparator memory");
            f.Volts["DEMAND"]=offset+half+1e-6;
            f.Advance(1e-6);
            Check(f.Word==1,"strictly above positive boundary requests gate");
            Check(f.Read("latch")==1,"positive crossing updates retained comparator state");
            f.Volts["DEMAND"]=offset-half;
            f.Advance(1e-6);
            Check(f.Word==1,"negative equality retains previously high comparator memory");
            f.Volts["DEMAND"]=offset-half-1e-6;
            f.Advance(1e-6);
            Check(f.Word==0,"strictly below negative boundary clears gate");
            Check(f.Read("peripheral.pwm-decisions")==4,"one decision receipt per accepted direct commit");
        }
        private static void PwmOffsetAndRamp()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            double offset=f.Model.V("pwmOffset");
            f.Volts["RAMP"]=1;
            f.Volts["DEMAND"]=2+offset;
            f.Commit(1e-6);
            Check(f.Word==1,"positive demand minus actual ramp requests gate");
            f.Volts["RAMP"]=3;
            f.Advance(1e-6);
            Check(f.Word==0,"ramp crossing suppresses gate without changing demand");
            Check(f.Volts["DEMAND"]==2+offset,"state commit never overwrites prescribed demand");
            f.Volts["RAMP"]=1.5;
            f.Advance(1e-6);
            Check(f.Word==1,"falling external ramp independently reasserts gate");
            Check(f.Read("peripheral.fault")==0,"ordinary comparator crossings cannot invent current fault");
            Check(f.Read("peripheral.adc-busy")==0,"PWM commit does not start a conversion");
            Check(f.Read("peripheral.bridge-wait")==0,"PWM commit does not start bridge dead time");
        }
        private static void PwmHeldBand()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            double offset=f.Model.V("pwmOffset");
            f.Volts["DEMAND"]=offset;
            f.Commit(1e-6);
            Check(f.Word==0,"center of band keeps low power-up comparator state");
            f.Volts["DEMAND"]=offset+1;
            f.Advance(1e-6);
            Check(f.Word==1,"positive crossing seeds high comparator state");
            f.Volts["DEMAND"]=offset;
            f.Advance(1e-6);
            Check(f.Word==1,"center of band keeps high state instead of recomputing an ideal sign");
            Check(f.Read("latch")==1,"held gate word agrees with retained latch");
            f.Volts["DEMAND"]=offset-1;
            f.Advance(1e-6);
            Check(f.Word==0,"negative crossing seeds low state");
            f.Volts["DEMAND"]=offset;
            f.Advance(1e-6);
            Check(f.Word==0,"return to center retains low state");
        }
        private static void PwmTripEquality()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            double limit=f.Model.V("currentSenseLimit");
            f.Volts["DEMAND"]=2;
            f.Volts["CS"]=limit-1e-6;
            f.Commit(1e-6);
            Check(f.Word==1,"sense strictly below retained trip permits gate");
            Check(f.Read("peripheral.fault")==0,"subthreshold sense does not latch fault");
            f.Volts["CS"]=limit;
            f.Advance(1e-6);
            Check(f.Word==2,"sense equality latches fault and suppresses gate");
            Check(f.Read("latch")==0,"trip clears comparator gate latch");
            Check(f.Read("peripheral.fault")==1,"fault remains independently readable");
            f.Volts["CS"]=0;
            f.Advance(1e-6);
            Check(f.Word==2,"removing overcurrent alone cannot reset latched PWM fault");
            Check(f.Read("peripheral.pwm-decisions")==3,"faulted commit still records a comparator decision");
        }
        private static void PwmResetDominance()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            f.Volts["DEMAND"]=2;
            f.Volts["CS"]=f.Model.V("currentSenseLimit");
            f.Commit(1e-6);
            Check(f.Word==2,"fixture first enters real fault state");
            f.Inputs["RESETN"]=false;
            f.Advance(1e-6);
            Check(f.Word==0,"reset dominates simultaneous sense trip and demand");
            Check(f.Read("peripheral.fault")==0,"reset clears latched fault despite high current sense");
            Check(f.Read("latch")==0,"active reset cannot request gate");
            f.Inputs["RESETN"]=true;
            f.Advance(1e-6);
            Check(f.Word==2,"release under persistent sense trip immediately relatches fault");
            f.Volts["CS"]=0;
            f.Inputs["RESETN"]=false;
            f.Advance(1e-6);
            f.Inputs["RESETN"]=true;
            f.Advance(1e-6);
            Check(f.Word==1,"cleared sense and reset release allow independent comparator recovery");
        }
        private static void PwmEnableDoesNotClearFault()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            f.Volts["DEMAND"]=2;
            f.Commit(1e-6);
            Check(f.Word==1,"enabled PWM initially requests gate");
            f.Inputs["EN"]=false;
            f.Advance(1e-6);
            Check(f.Word==0,"enable-low suppresses an otherwise positive gate request");
            f.Volts["CS"]=f.Model.V("currentSenseLimit");
            f.Advance(1e-6);
            Check(f.Word==2,"PWM sense trip remains represented while gate is disabled");
            f.Volts["CS"]=0;
            f.Advance(1e-6);
            Check(f.Read("peripheral.fault")==1,"PWM enable-low is not the bridge fault-clear contract");
            f.Inputs["EN"]=true;
            f.Advance(1e-6);
            Check(f.Word==2,"enable-high cannot bypass latched PWM protection");
            Check(f.Read("latch")==0,"faulted enable transition never requests gate");
        }
        private static void PwmPowerLoss()
        {
            var f=new Fixture(GeneralIcFunction.ExternalRampPwm);
            f.Volts["CS"]=f.Model.V("currentSenseLimit");
            f.Commit(1e-6);
            Check(f.Read("peripheral.fault")==1,"power-loss fixture contains fault before disable");
            f.Disable();
            Check(f.Read("peripheral.fault")==0,"power disable clears volatile PWM fault");
            Check(f.Read("latch")==0,"power disable clears volatile gate latch");
            Check(f.Read("peripheral.was-enabled")==0,"power disable records disabled state");
            Check(f.Read("peripheral.power-resets")==1,"first power loss counted once");
            f.Disable();
            Check(f.Read("peripheral.power-resets")==1,"repeated disabled call is not another power-loss edge");
            f.Volts["CS"]=0;
            f.Volts["DEMAND"]=2;
            f.Advance(1e-6);
            Check(f.Word==1,"restored power state independently reevaluates actual input pins");
            Check(f.Read("peripheral.was-enabled")==1,"commit records resumed powered state");
            f.Disable();
            Check(f.Read("peripheral.power-resets")==2,"second genuine power loss counted separately");
        }
        private static void PwmInstanceIsolation()
        {
            var left=new Fixture(GeneralIcFunction.ExternalRampPwm);
            var right=new Fixture(GeneralIcFunction.ExternalRampPwm);
            left.Volts["DEMAND"]=2;
            right.Volts["RAMP"]=2;
            left.Commit(1e-6);
            right.Commit(1e-6);
            Check(left.Word==1&&right.Word==0,"separate retained memories produce independent gate decisions");
            left.Volts["CS"]=left.Model.V("currentSenseLimit");
            left.Advance(1e-6);
            Check(left.Read("peripheral.fault")==1,"left instance latches its actual sense fault");
            Check(right.Read("peripheral.fault")==0,"left fault does not contaminate right instance");
            Check(right.Read("peripheral.pwm-decisions")==1,"left commit does not change right receipt count");
            left.Disable();
            Check(right.Read("peripheral.was-enabled")==1,"left power loss does not disable right unit");
            Check(right.Read("peripheral.power-resets")==0,"power-loss counts are per-instance");
        }
        private static void BridgeDeadline()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            double dead=f.Model.V("bridgeDeadSeconds");
            f.Inputs["IN1"]=true;
            f.Commit(1e-6);
            double due=f.Read("peripheral.bridge-due");
            Check(f.Word==4,"initial bridge direction request commits coast");
            Check(f.Read("peripheral.bridge-wait")==1,"initial command represents a pending dead interval");
            Check(due==f.Seconds+dead,"deadline derives from accepted command time and retained coefficient");
            f.Commit(due-dead*.25);
            Check(f.Word==4,"bridge remains coast strictly before deadline");
            Check(f.Read("peripheral.bridge-due")==due,"same command does not postpone dead-time deadline");
            f.Commit(due);
            Check(f.Word==1,"bridge releases requested positive direction exactly at deadline");
            Check(f.Read("peripheral.bridge-wait")==0,"deadline release clears pending state");
            Check(f.Read("peripheral.bridge-transitions")==1,"deadline release is not another command transition");
        }
        private static void BridgeReversal()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            f.Inputs["IN1"]=true;
            f.Commit(1e-6);
            f.Commit(f.Read("peripheral.bridge-due"));
            Check(f.Word==1,"reversal starts from accepted positive direction");
            f.Inputs["IN1"]=false;
            f.Inputs["IN2"]=true;
            f.Advance(1e-6);
            Check(f.Word==4,"reversal first requests coast rather than negative drive");
            Check(f.Read("requested")==4,"pending generic output request is reset to coast");
            Check(f.Read("driven")==4,"previous driven direction is removed at reversal");
            Check(f.Read("pending")==0,"stale generic output transition cannot survive reversal");
            Check(f.Read("peripheral.bridge-target")==2,"negative command is retained separately from coast word");
            f.Commit(f.Read("peripheral.bridge-due"));
            Check(f.Word==2,"negative drive appears only after new dead interval");
            Check(f.Read("peripheral.bridge-transitions")==2,"forward and reverse commands have separate transition receipts");
        }
        private static void BridgeRetarget()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            double dead=f.Model.V("bridgeDeadSeconds");
            f.Inputs["IN1"]=true;
            f.Commit(1e-6);
            double oldDue=f.Read("peripheral.bridge-due");
            f.Inputs["IN1"]=false;
            f.Inputs["IN2"]=true;
            f.Advance(dead*.5);
            double newDue=f.Read("peripheral.bridge-due");
            Check(newDue>oldDue,"retarget during dead time starts a fresh interval");
            Check(f.Word==4,"retarget remains coast");
            Check(f.Read("peripheral.bridge-target")==2,"latest command supersedes earlier direction");
            f.Commit(oldDue);
            Check(f.Word==4,"obsolete deadline cannot release superseded command");
            Check(f.Read("peripheral.bridge-wait")==1,"new dead interval remains active at old deadline");
            f.Commit(newDue);
            Check(f.Word==2,"latest command releases at its own deadline");
            Check(f.Read("peripheral.bridge-transitions")==2,"retarget is counted once, not once per waiting sample");
        }
        private static void BridgeBrakeStates()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            f.Commit(1e-6);
            Check(f.Word==4,"enabled both-low command begins through dead interval");
            Check(f.Read("peripheral.bridge-target")==0,"both-low is explicit brake word, not disabled coast");
            f.Commit(f.Read("peripheral.bridge-due"));
            Check(f.Word==0,"both-low brake command releases as represented word zero");
            f.Inputs["IN1"]=true;
            f.Inputs["IN2"]=true;
            f.Advance(1e-6);
            Check(f.Word==4,"both-high brake transition also respects coast interval");
            Check(f.Read("peripheral.bridge-target")==3,"both-high command preserves both leg requests");
            f.Commit(f.Read("peripheral.bridge-due"));
            Check(f.Word==3,"both-high brake releases after deadline");
            Check(f.Read("peripheral.fault")==0,"represented brake state is not itself a fault");
            Check(f.Read("peripheral.bridge-wait")==0,"settled brake state has no unfinished dead interval");
        }
        private static void BridgeTripEquality()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            f.Inputs["IN1"]=true;
            f.Commit(1e-6);
            f.Commit(f.Read("peripheral.bridge-due"));
            f.Volts["CS"]=f.Model.V("bridgeSenseLimit")-1e-6;
            f.Advance(1e-6);
            Check(f.Word==1,"bridge below trip continues accepted direction");
            f.Volts["CS"]=f.Model.V("bridgeSenseLimit");
            f.Advance(1e-6);
            Check(f.Word==12,"bridge equality requests coast with explicit fault bit");
            Check(f.Read("peripheral.bridge-wait")==0,"fault coast cancels pending release");
            Check(f.Read("peripheral.bridge-target")==4,"fault target is coast, not a direction");
            f.Volts["CS"]=0;
            f.Advance(1e-6);
            Check(f.Word==12,"bridge protection remains latched after sense recovers");
            f.Inputs["EN"]=false;
            f.Advance(1e-6);
            Check(f.Word==4,"bridge enable-low independently clears fault while retaining coast");
            Check(f.Read("peripheral.fault")==0,"bridge fault-clear contract differs explicitly from PWM");
        }
        private static void BridgeDisableDuringWait()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            f.Inputs["IN1"]=true;
            f.Commit(1e-6);
            double abandoned=f.Read("peripheral.bridge-due");
            f.Inputs["EN"]=false;
            f.Advance(f.Model.V("bridgeDeadSeconds")*.25);
            Check(f.Word==4,"enable-low during wait requests coast");
            Check(f.Read("peripheral.bridge-wait")==0,"enable-low cancels dead-time release");
            f.Commit(abandoned);
            Check(f.Word==4,"abandoned deadline cannot energize disabled bridge");
            Check(f.Read("peripheral.bridge-word")==4,"disabled retained drive remains coast");
            f.Inputs["EN"]=true;
            f.Advance(1e-6);
            Check(f.Word==4,"reenabling starts new dead time rather than using abandoned deadline");
            Check(f.Read("peripheral.bridge-due")>abandoned,"reenabled request has a future independent deadline");
            f.Commit(f.Read("peripheral.bridge-due"));
            Check(f.Word==1,"reenabled positive direction releases only after fresh interval");
        }
        private static void BridgePowerLoss()
        {
            var f=new Fixture(GeneralIcFunction.HBridgeDriver);
            f.Inputs["IN1"]=true;
            f.Commit(1e-6);
            Check(f.Read("peripheral.bridge-wait")==1,"power-loss fixture has unfinished direction request");
            f.Disable();
            Check(f.Read("peripheral.bridge-wait")==0,"power loss cancels waiting bridge event");
            Check(f.Read("peripheral.bridge-word")==4,"power loss restores retained coast word");
            Check(f.Read("peripheral.bridge-target")==4,"power loss clears queued direction target");
            Check(f.Read("latch")==0,"power loss clears volatile generic latch");
            Check(f.Read("peripheral.power-resets")==1,"bridge power loss counted once");
            f.Disable();
            Check(f.Read("peripheral.power-resets")==1,"repeated bridge disable is edge-idempotent");
            f.Advance(1e-6);
            Check(f.Word==4,"power restoration cannot skip represented dead interval");
            Check(f.Read("peripheral.bridge-wait")==1,"restoration schedules fresh direction wait");
            f.Commit(f.Read("peripheral.bridge-due"));
            Check(f.Word==1,"restored bridge eventually releases independently requested direction");
        }
        private static void BridgeInstanceIsolation()
        {
            var left=new Fixture(GeneralIcFunction.HBridgeDriver);
            var right=new Fixture(GeneralIcFunction.HBridgeDriver);
            left.Inputs["IN1"]=true;
            right.Inputs["IN2"]=true;
            left.Commit(1e-6);
            right.Commit(2e-6);
            Check(left.Read("peripheral.bridge-target")==1,"left target remains positive");
            Check(right.Read("peripheral.bridge-target")==2,"right target remains negative");
            Check(right.Read("peripheral.bridge-due")>left.Read("peripheral.bridge-due"),"independent command times create independent deadlines");
            left.Volts["CS"]=left.Model.V("bridgeSenseLimit");
            left.Advance(1e-6);
            Check(left.Word==12,"left sense trip requests local coast and fault");
            Check(right.Read("peripheral.fault")==0,"left fault never leaks to right instance");
            Check(right.Read("peripheral.bridge-wait")==1,"right deadline remains pending after left fault");
            right.Commit(right.Read("peripheral.bridge-due"));
            Check(right.Word==2,"right bridge releases despite independent left fault");
            Check(left.Read("peripheral.fault")==1,"right release never resets left protection latch");
        }
    }
}
