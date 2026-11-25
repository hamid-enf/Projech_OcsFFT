// Synthetic CSV/VCD export tests with an independent event and retained-grid oracle.
using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
 static int pass,fail;
 static void Check(string n,bool ok,string d=""){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n+" "+d);if(ok)pass++;else fail++;}
 static int[] Seams(LogicCapture c){return LogicFilter.BuildSeamIndexArray(c.SampleCount,c.SegmentLength,c.SegmentOffset,c.SegmentStarts);}
 static bool Metadata(string text,int[] starts,bool vcd){
  if(starts.Length==0)return !text.Contains("ENF discontinuity");
  if(!text.Contains("missing duration unknown")||!text.Contains("retained sample"))return false;
  foreach(int s in starts)if(!text.Contains((vcd?"ENF segment_start=":"ENF discontinuity before retained sample=")+s.ToString(CultureInfo.InvariantCulture)))return false;
  return true;
 }
 static List<int> CsvIndices(string csv){var a=new List<int>();foreach(string l in csv.Replace("\r","").Split('\n')){if(l.Length==0||l[0]=='#'||l.StartsWith("sample,"))continue;string[] p=l.Split(',');int s;if(int.TryParse(p[0],NumberStyles.Integer,CultureInfo.InvariantCulture,out s))a.Add(s);}return a;}
 static bool CsvRecover(string csv,uint[] words,uint mask){
  var samples=new List<int>();var vals=new List<uint>();foreach(string l in csv.Replace("\r","").Split('\n')){if(l.Length==0||l[0]=='#'||l.StartsWith("sample,"))continue;string[] p=l.Split(',');int s;uint val;if(p.Length<3||!int.TryParse(p[0],out s)||!uint.TryParse(p[2],out val))return false;samples.Add(s);vals.Add(val);}
  if(samples.Count==0||samples[0]!=0)return false;int j=0;
  for(int i=0;i<words.Length;i++){while(j+1<samples.Count&&samples[j+1]<=i)j++;if(vals[j]!=(words[i]&mask))return false;}
  return true;
 }
 struct Evt {public long Tick;public int Lane;public char Value;}
 static bool CheckVcd(string text,LogicCapture cap,bool[] shown,int[] seams){
  var ev=new List<Evt>();double unit=0;long tick=-1;
  foreach(string line in text.Split('\n')){
   if(line.StartsWith("$timescale ")){var f=line.Split(' ');double scale=double.Parse(f[1],CultureInfo.InvariantCulture);switch(f[2]){case "s":unit=scale;break;case "ms":unit=scale*1e-3;break;case "us":unit=scale*1e-6;break;case "ns":unit=scale*1e-9;break;case "ps":unit=scale*1e-12;break;default:return false;}}
   else if(line.StartsWith("#")){long t;if(!long.TryParse(line.Substring(1),NumberStyles.Integer,CultureInfo.InvariantCulture,out t)||t<tick)return false;tick=t;}
   else if(tick>=0&&line.Length==2&&(line[0]=='0'||line[0]=='1'||line[0]=='x'))ev.Add(new Evt{Tick=tick,Lane=(int)line[1]-33,Value=line[0]});
  }
  if(!(unit>0))return false;char[] state=new char[cap.LaneCount];int at=0;
  for(int i=0;i<cap.SampleCount;i++){
   long when=(long)Math.Round((i/cap.SampleRateHz)/unit);
   while(at<ev.Count&&ev[at].Tick<=when){if(ev[at].Lane<0||ev[at].Lane>=state.Length||!shown[ev[at].Lane])return false;state[ev[at].Lane]=ev[at].Value;at++;}
   for(int l=0;l<state.Length;l++)if(shown[l]&&state[l]!=(cap.Level(l,i)==1?'1':'0'))return false;
  }
  foreach(int s in seams){long left=(long)Math.Round(((s-1)/cap.SampleRateHz)/unit),right=(long)Math.Round((s/cap.SampleRateHz)/unit);for(int l=0;l<shown.Length;l++)if(shown[l]){bool unknown=false;foreach(var e in ev)if(e.Lane==l&&e.Value=='x'&&e.Tick>left&&e.Tick<right)unknown=true;if(!unknown)return false;}}
  foreach(var e in ev)if(e.Value=='x'){bool valid=false;foreach(int s in seams){long left=(long)Math.Round(((s-1)/cap.SampleRateHz)/unit),right=(long)Math.Round((s/cap.SampleRateHz)/unit);if(e.Tick>left&&e.Tick<right)valid=true;}if(!valid)return false;}
  return true;
 }
 static bool Refuses(Func<string> op){try{op();return false;}catch(ArgumentException){return true;}catch(NotSupportedException){return true;}catch(OverflowException){return true;}}
 public static int Main(string[] args){
  string dir=args[0];Directory.CreateDirectory(dir);string csvPath=Path.Combine(dir,"probe.csv"),vcdPath=Path.Combine(dir,"probe.vcd");
  var plain=new LogicCapture(new uint[]{0,1,0,5,5},1000000,3);string vplain=VcdExport.Export(plain);
  string expected="$version ENF Instrument Studio "+BuildInfo.Id+" $end\n$timescale 1 us $end\n$scope module enf $end\n$var wire 1 ! D0 $end\n$var wire 1 \" D1 $end\n$var wire 1 # D2 $end\n$upscope $end\n$enddefinitions $end\n#0\n0!\n0\"\n0#\n#1\n1!\n#2\n0!\n#3\n1!\n1#\n";
  Check("continuous VCD remains byte-compatible",vplain==expected);
  string plainCsvPath=Path.Combine(dir,"plain.csv");LogicCsvExport.SaveRunLength(plainCsvPath,plain);
  string plainCsv=File.ReadAllText(plainCsvPath);
  string expectedCsv="# ENF logic record — run-length: one row per selected-lane CHANGE (lossless for selected lanes)\n# sample rate 1000000 Hz · 5 samples · 3 of 3 lanes (a lane switched off in the analyzer is not a column here)\nsample,time_s,word,D0,D1,D2\n# lanes: D0 · PH8 D1 · PH9 D2 · PH11\n0,0,0,0,0,0\n1,0.000001,1,1,0,0\n2,0.000002,0,0,0,0\n3,0.000003,5,1,0,1\n";
  Check("continuous CSV retains legacy header and data",plainCsv.Replace("\r\n","\n")==expectedCsv);
  uint[] words={0,0,1,1,1,1,0,1,1};var c=new LogicCapture(words,1000000,2){SegmentStarts=new[]{6,3,3,0,99}};int[] seams={3,6};bool[] shown={true,false};
  int rows=LogicCsvExport.SaveRunLength(csvPath,c,shown);string csv=File.ReadAllText(csvPath);var indices=CsvIndices(csv);
  Check("CSV records sorted unique seam indices and unknown duration",Metadata(csv,seams,false));
  Check("CSV emits segment start even when selected value is unchanged",indices.Contains(3)&&indices.Contains(6)&&rows==indices.Count&&CsvRecover(csv,words,1));
  int grid=LogicCsvExport.SaveSamples(csvPath,c,4,shown);string sampled=File.ReadAllText(csvPath);var gi=CsvIndices(sampled);
  Check("uniform CSV keeps grid and independent seam metadata",grid==3&&gi.Count==3&&gi[0]==0&&gi[1]==4&&gi[2]==8&&Metadata(sampled,seams,false));
  var fast=new LogicCapture(new uint[20],1e10,1);LogicCsvExport.SaveSamples(csvPath,fast,1);string[] high=File.ReadAllLines(csvPath);double previous=-1;bool distinct=true;int seen=0;
  foreach(string line in high){if(line.Length==0||line[0]=='#'||line.StartsWith("sample,"))continue;string[] cols=line.Split(',');double time=double.Parse(cols[1],CultureInfo.InvariantCulture);distinct &= time>previous&&Math.Abs(time-seen/1e10)<1e-22;previous=time;seen++;}
  Check("high-rate CSV timestamps remain distinct and precise",distinct&&seen==20);
  string vcd=VcdExport.Export(c,shown);VcdExport.Save(vcdPath,c,shown);VcdExport.Save(Path.Combine(dir,"external.vcd"),c,shown);
  Check("VCD records seams and unknown duration in comments",Metadata(vcd,seams,true)&&vcd==File.ReadAllText(vcdPath));
  Check("VCD displays unknown between segments, restores actual sample states",CheckVcd(vcd,c,shown,seams));
  var uniform=new LogicCapture(words,3000000,2){SegmentLength=4,SegmentOffset=1};int[] u={3,7};string uv=VcdExport.Export(uniform,shown);LogicCsvExport.SaveRunLength(csvPath,uniform,shown);
  Check("uniform and explicit seam models survive both exports",Metadata(uv,u,true)&&Metadata(File.ReadAllText(csvPath),u,false)&&CheckVcd(uv,uniform,shown,u));
  var overridden=new LogicCapture(words,1000000,2){SegmentLength=4,SegmentOffset=1,SegmentStarts=new int[0]};string ov=VcdExport.Export(overridden,shown);
  Check("explicit empty seam list overrides inferred uniform seams",Metadata(ov,new int[0],true)&&!ov.Contains("x!"));
  bool[] hidden={false,false};string none=VcdExport.Export(c,hidden);LogicCsvExport.SaveRunLength(csvPath,c,hidden);
  Check("all-hidden lanes keep seam metadata without inventing visible nets",Metadata(none,seams,true)&&!none.Contains("$var wire")&&Metadata(File.ReadAllText(csvPath),seams,false)&&CsvRecover(File.ReadAllText(csvPath),words,0));
  uint[] driftWords=new uint[2000001];driftWords[driftWords.Length-1]=1;
  string drift=VcdExport.Export(new LogicCapture(driftWords,999999.5,1));double unit=0;long lastTick=0;
  foreach(string line in drift.Split('\n')){if(line.StartsWith("$timescale ")){string[] p=line.Split(' ');double scale=double.Parse(p[1],CultureInfo.InvariantCulture);unit=scale*(p[2]=="s"?1:p[2]=="ms"?1e-3:p[2]=="us"?1e-6:p[2]=="ns"?1e-9:p[2]=="ps"?1e-12:0);}else if(line.StartsWith("#"))long.TryParse(line.Substring(1),out lastTick);}
  Check("near-integer timescale avoids cumulative drift beyond half a tick",unit>0&&Math.Abs(lastTick*unit-(driftWords.Length-1)/999999.5)<=unit/2+1e-14);
  var approx=new LogicCapture(new uint[]{0,1,0},999999.9,1);
  Check("short near-integer approximation is explicitly disclosed",VcdExport.Export(approx).Contains("sample period approximated")&&VcdExport.Export(approx).Contains("floating-point rounding"));
  bool random=true;var rng=new Random(506);
  for(int t=0;t<400;t++){
   int n=rng.Next(3,90);var a=new uint[n];for(int i=0;i<n;i++)a[i]=(uint)rng.Next(0,8);var ss=new List<int>();for(int i=1;i<n;i++)if(rng.Next(7)==0)ss.Add(i);
   bool[] mask={true,rng.Next(2)==1,rng.Next(2)==1};uint m=1u|(mask[1]?2u:0u)|(mask[2]?4u:0u);var cap=new LogicCapture(a,t%2==0?1000000:3000000,3){SegmentStarts=ss.ToArray()};
   LogicCsvExport.SaveRunLength(csvPath,cap,mask);string ct=File.ReadAllText(csvPath);string vt=VcdExport.Export(cap,mask);
   random &= Metadata(ct,ss.ToArray(),false)&&Metadata(vt,ss.ToArray(),true)&&CsvRecover(ct,a,m)&&CheckVcd(vt,cap,mask,ss.ToArray());
  }
  Check("400 seeded captures reconstruct selected samples and seams",random);
  var longTime=new LogicCapture(new uint[]{0,1,0},1e-300,1);var tooFast=new LogicCapture(new uint[]{0,1},2e12,1);var fastGap=new LogicCapture(new uint[]{0,1},1e12,1){SegmentStarts=new[]{1}};
  Check("unrepresentable or sub-picosecond timelines are explicitly refused",Refuses(()=>VcdExport.Export(longTime))&&Refuses(()=>VcdExport.Export(tooFast))&&Refuses(()=>VcdExport.Export(fastGap)));
  File.WriteAllText(vcdPath,"KEEP");bool refused=Refuses(()=>{VcdExport.Save(vcdPath,longTime);return "";});
  bool kept=refused&&File.ReadAllText(vcdPath)=="KEEP";File.WriteAllText(vcdPath,"KEEP");bool refusedGap=Refuses(()=>{VcdExport.Save(vcdPath,fastGap);return "";});
  Check("timing refusal does not truncate an existing VCD file",kept&&refusedGap&&File.ReadAllText(vcdPath)=="KEEP");
  Console.WriteLine("LOGIC GAP EXPORT: "+pass+" passed / "+fail+" failed (synthetic capture, not board)");return fail==0?0:1;
 }
}
