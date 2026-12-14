using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MotorConstructionFinding
    {
        public string Component { get; }
        public string Topic { get; }
        public string State { get; }
        public string Detail { get; }
        internal MotorConstructionFinding(string component,string topic,string state,string detail)
        {
            Component=component;
            Topic=topic;
            State=state;
            Detail=detail;
        }
    }
    public sealed class MotorConstructionReview
    {
        public IReadOnlyList<MotorConstructionFinding> Findings { get; }
        public int MotorCount { get; }
        public int IndependentSwitchCount { get; }
        public int IndependentRectifierCount { get; }
        public int DriverCount { get; }
        public int FiniteSourceCount { get; }
        public MotorConstructionReview(PhysicalAssemblyDocument graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            var motors=graph.Components.Where(p=>p.Analog?.Motor!=null).ToArray();
            if(motors.Length==0) throw new ArgumentException("Actual retained motor construction required.");
            MotorCount=motors.Length;
            IndependentSwitchCount=graph.Components.Count(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.FloatingPowerSwitch);
            IndependentRectifierCount=graph.Components.Count(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.PiecewisePowerRectifier);
            DriverCount=graph.Components.Count(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.HBridgeDriver);
            FiniteSourceCount=graph.Components.Count(p=>p.Primitive==AssemblyPrimitive.VoltageDriver);
            var rows=new List<MotorConstructionFinding>();
            void Add(string component,string topic,string state,string detail) => rows.Add(new MotorConstructionFinding(component,topic,state,detail));
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            foreach(var part in motors)
            {
                var c=part.Analog.Motor;
                var m=c.Model;
                var body=c.Body;
                c.RequireEnvelope(part.Analog.Package);
                Add(part.Id,"Identity","Educational",BrushMotorModel.Law+"; no commercial motor/driver PN, manufacturer profile, calibrated CAD or original datasheet is claimed.");
                Add(part.Id,"Actual coupled states","Present","Independent armature current, rigid common motor/load speed, unwrapped angle and lumped motor temperature; no output speed source or hidden servo.");
                Add(part.Id,"Reciprocal conversion","Present","One SI K = "+N(m.V("constant"))+" N*m/A = V*s/rad; same constant appears in torque and back-EMF. Field geometry is not used as a substitute calibration.");
                Add(part.Id,"Separate inertia","Present","Motor rotor J = "+N(m.V("rotorInertia"))+" kg*m^2; independent attached load J = "+N(m.Load.V("inertia"))+" kg*m^2; total "+N(m.Inertia)+" kg*m^2.");
                Add(part.Id,"Fixed/moving body","Present","Fixed housing diameter/length "+N(body.V("diameter"))+" / "+N(body.V("length"))+" m. Rotor radius/length "+N(body.V("rotorRadius"))+" / "+N(body.V("rotorLength"))+" m. Only rotor/commutator/shaft/load-disk rotate; actual M+/M- leads stay fixed.");
                Add(part.Id,"Graphics/electrical independence","Explicit","Visible coil groups "+N(body.V("coilGroups"))+" and commutator bars "+N(body.V("commutatorBars"))+" are explanatory. They do not silently alter R, L, flux, inertia, thermal capacity or introduce a position-dependent ripple law.");
                Add(part.Id,"Initial stored field","Explicit",N(.5*m.V("inductance")*m.V("initialCurrent")*m.V("initialCurrent"))+" J from explicit initial armature current "+N(m.V("initialCurrent"))+" A; not a solved DC operating point.");
                Add(part.Id,"Initial stored motion","Explicit",N(.5*m.Inertia*m.V("initialSpeed")*m.V("initialSpeed"))+" J from explicit initial common shaft speed "+N(m.V("initialSpeed"))+" rad/s.");
                Add(part.Id,"Initial spring","Explicit",N(m.Load.Potential(m.V("initialAngle")))+" J from actual rest angle, initial angle and independent spring/stops; not inferred from visible load position alone.");
                Add(part.Id,"Motor/load heat","Separate","Copper, brush and motor bearing drag heat enter the motor thermal state; independent external load friction leaves the shaft as external load heat. Backward-Euler storage defects stay separate from physical heat.");
                Add(part.Id,"Current/speed support","Not protection",N(m.V("maximumCurrent"))+" A signed magnitude; "+N(m.V("maximumSpeed"))+" rad/s signed magnitude. Reaching support is not current limiting, overspeed braking, fuse operation or damage prediction.");
                Add(part.Id,"Step support","Declared",N(m.V("maximumStep"))+" s motor maximum accepted interval; common graph step "+N(graph.Step)+" s; no numerical accuracy claim.");
                Program(part.Id,"Independent signed shaft source",part.Drive,-m.Load.V("maximumTorque"),m.Load.V("maximumTorque"));
                Program(part.Id,"Independent prescribed ambient",part.Environment,m.V("minimumKelvin"),m.V("maximumKelvin"));
                foreach(string pin in BrushMotorModel.Pins)
                {
                    string node=part.Node(pin);
                    var incidences=graph.Components.SelectMany(p=>p.PinIds.Where(id=>p.Node(id)==node).Select(id=>p.Id+":"+id)).ToArray();
                    Add(part.Id,"Actual "+pin+" incidence",incidences.Length>1?"Connected":"Only own terminal","Node "+node+"; "+string.Join("; ",incidences)+". Incidence alone does not prove a conductive return at every switch state.");
                }
                if(part.Node("M+")==part.Node("M-"))
                    Add(part.Id,"Armature short","Explicit topology","Both actual armature pins share the same node. A spinning/inductively energized motor may still develop actual current/heat; this is not an automatic ideal zero-current condition.");
                else
                    Add(part.Id,"Differential armature nodes","Distinct",part.Node("M+")+" versus "+part.Node("M-")+"; actual source/switch network determines voltage.");
                Add(part.Id,"Mechanical body evidence","Unqualified",part.Analog.Package.Evidence.Reference);
            }
            foreach(var source in graph.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver))
            {
                Add(source.Id,"Finite electrical source","Present","Actual "+source.Node("P")+" to "+source.Node("N")+" source, Rinternal = "+N(source.SeriesOhms)+" ohm; terminal current is independently solved. Signed EMF source may mathematically absorb regeneration, not a hardware sink capability certificate.");
                Program(source.Id,"Electrical EMF timeline",source.Drive,-source.Value.Typ,source.Value.Typ);
            }
            foreach(var driver in graph.Components.Where(p=>p.Analog?.GeneralIc?.Function==GeneralIcFunction.HBridgeDriver))
            {
                Add(driver.Id,"Driver versus power stage","Separate","Actual driver gate output terminals are not motor-current power paths. Four actual separate bilateral switches/rectifiers must carry bridge current; this review does not infer them from the driver name.");
                string cs=driver.Node("CS"),gnd=driver.Node("VSS");
                Add(driver.Id,"Actual current sense topology",cs==gnd?"Grounded/no current signal":"Explicit node",cs==gnd?
                    "CS is on VSS: no actual winding-current measurement or current-limit protection is claimed.":
                    "CS node "+cs+" differs from VSS "+gnd+"; this alone does not certify a calibrated current sensor or closed current-limit loop.");
            }
            Add("graph","External power paths","Inventory",IndependentSwitchCount+" actual floating power switches; "+IndependentRectifierCount+" actual piecewise power rectifiers; "+DriverCount+" actual gate drivers; "+FiniteSourceCount+" finite voltage drivers. Counts do not certify correct topology or unsupported hardware timing.");
            Add("graph","Manufacturer evidence","Unknown","Educational construction only. No new original manufacturer revision/date/page/table/conditions, min/typ/max, lifecycle, CAD identity or executable vendor-model adapter was established by this review.");
            Findings=rows.AsReadOnly();
            void Program(string component,string topic,AssemblyDrive drive,double low,double high)
            {
                var levels=new List<double> {drive.Before,drive.During};
                if(drive.Timeline!=null) levels.AddRange(drive.Timeline.Edges.Select(e=>e.ValueAfter));
                bool supported=levels.All(v=>double.IsFinite(v)&&v>=low&&v<=high);
                bool covered=drive.Timeline==null||drive.Timeline.Edges.All(e=>e.Seconds<=graph.Duration);
                Add(component,topic,supported&&covered?"Within declared support":"Outside declared support",
                    "Explicit levels ["+string.Join("; ",levels.Select(N))+"] against ["+N(low)+", "+N(high)+"]; timeline boundaries within retained duration = "+covered+". Levels are source assumptions, not measured actual state or pin-current receipts.");
            }
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual motor / external drive / independent physical construction review\n");
            foreach(var finding in Findings)
                text.AppendLine(finding.Component+" | "+finding.Topic+" | "+finding.State+" | "+finding.Detail);
            text.AppendLine("This source-level construction inventory is not a solver run, hardware inspection, manufacturer qualification, thermal safety verdict or integration/regression result. Operating conclusions require accepted interval receipts; dormant graph declarations do not count as trajectory evidence.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,topic,state,detail\n");
            foreach(var finding in Findings)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(finding.Component),InstrumentationComplexSystem.Quote(finding.Topic),InstrumentationComplexSystem.Quote(finding.State),InstrumentationComplexSystem.Quote(finding.Detail)));
            return text.ToString();
        }
    }
}
