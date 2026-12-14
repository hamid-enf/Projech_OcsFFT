using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class SpiBusStimulus
    {
        private readonly List<AssemblyDriveEdge> _select=new List<AssemblyDriveEdge>();
        private readonly List<AssemblyDriveEdge> _clock=new List<AssemblyDriveEdge>();
        private readonly List<AssemblyDriveEdge> _data=new List<AssemblyDriveEdge>();
        private bool _lastData;
        public double HighVolts { get; }
        public double HalfPeriod { get; }
        public double EndSeconds { get; private set; }
        public int TransactionCount { get; private set; }
        public int TotalBytes { get; private set; }
        public IReadOnlyList<AssemblyDriveEdge> SelectEdges => _select.AsReadOnly();
        public IReadOnlyList<AssemblyDriveEdge> ClockEdges => _clock.AsReadOnly();
        public IReadOnlyList<AssemblyDriveEdge> DataEdges => _data.AsReadOnly();
        public SpiBusStimulus(double highVolts,double halfPeriod)
        {
            InstrumentedInputs.Range(highVolts,.1,100,"Explicit bus driver high level");
            InstrumentedInputs.Range(halfPeriod,1e-9,.01,"Explicit source SCLK half period");
            HighVolts=highVolts;
            HalfPeriod=halfPeriod;
        }
        public SpiBusStimulus Transaction(double start,IEnumerable<byte> bytes)
        {
            var payload=bytes?.ToArray()??throw new ArgumentNullException(nameof(bytes));
            if(payload.Length<1||payload.Length>128)
                throw new ArgumentException("One to 128 explicit source bytes required per bounded stimulus transaction.");
            if(!double.IsFinite(start)||start<1e-9||start<EndSeconds+HalfPeriod)
                throw new ArgumentException("Explicit positive start and nonoverlapping bus recovery interval required.");
            if(_clock.Count+16*payload.Length>2048)
                throw new ArgumentException("SPI stimulus exceeds the common retained source edge budget; split the experiment.");
            _select.Add(new AssemblyDriveEdge(start,0));
            double cursor=start;
            foreach(byte value in payload)
            {
                for(int bit=7;bit>=0;bit--)
                {
                    bool high=(value&(1<<bit))!=0;
                    double dataTime=cursor+HalfPeriod*.25;
                    if(high!=_lastData)
                    {
                        _data.Add(new AssemblyDriveEdge(dataTime,high?HighVolts:0));
                        _lastData=high;
                    }
                    _clock.Add(new AssemblyDriveEdge(cursor+HalfPeriod,HighVolts));
                    _clock.Add(new AssemblyDriveEdge(cursor+2*HalfPeriod,0));
                    cursor+=2*HalfPeriod;
                }
            }
            EndSeconds=cursor+HalfPeriod;
            _select.Add(new AssemblyDriveEdge(EndSeconds,HighVolts));
            TransactionCount++;
            TotalBytes+=payload.Length;
            return this;
        }
        private AssemblyDrive Drive(double initial,IEnumerable<AssemblyDriveEdge> edges)
        {
            var list=edges.ToArray();
            if(list.Length==0) return AssemblyDrive.Constant(initial);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational mode-zero SPI finite-source stimulus; no commercial protocol timing guarantee");
            return new AssemblyDrive(new AssemblyDriveTimeline(initial,list,evidence));
        }
        public void AddTo(AssemblyRecipeBuilder builder,string prefix="spi")
        {
            if(builder==null||TransactionCount==0) throw new ArgumentException("Existing builder and explicit SPI transactions required.");
            if(string.IsNullOrWhiteSpace(prefix)||prefix.Length>40) throw new ArgumentException("Bounded bus node prefix required.");
            builder.Node(prefix+"-csn",HighVolts);
            builder.Node(prefix+"-clock",0);
            builder.Node(prefix+"-mosi",0);
            builder.Source(prefix+"-csn-source",prefix+"-csn",HighVolts,-.12,.035,20,Drive(HighVolts,_select));
            builder.Source(prefix+"-clock-source",prefix+"-clock",0,-.12,0,20,Drive(0,_clock));
            builder.Source(prefix+"-mosi-source",prefix+"-mosi",0,-.12,-.035,20,Drive(0,_data));
        }
        public static SpiBusStimulus StatusRead(double start,double halfPeriod)
        {
            return new SpiBusStimulus(4.5,halfPeriod).Transaction(start,new byte[] {5,0});
        }
        public static SpiBusStimulus WriteThenRead(byte address,IEnumerable<byte> values,double start,double halfPeriod)
        {
            var payload=values?.ToArray()??throw new ArgumentNullException(nameof(values));
            if(payload.Length<1||payload.Length>32) throw new ArgumentException("One through 32 explicit example bytes required.");
            var stimulus=new SpiBusStimulus(4.5,halfPeriod);
            stimulus.Transaction(start,new byte[] {6});
            stimulus.Transaction(stimulus.EndSeconds+4*halfPeriod,new byte[] {2,address}.Concat(payload));
            stimulus.Transaction(stimulus.EndSeconds+4*halfPeriod,new byte[] {3,address}.Concat(Enumerable.Repeat((byte)0,payload.Length)));
            return stimulus;
        }
    }
}
