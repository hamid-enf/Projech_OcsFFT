using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NoiseSourceSpectrum
    {
        public ComponentInstanceId Primitive { get; internal set; }
        public string Mechanism { get; internal set; }
        public IReadOnlyList<double> OutputDensities { get; internal set; }
        public double IntegratedVariance { get; internal set; }
        public double ObservedMaximumDensity { get; internal set; }
        public double ObservedMaximumFrequency { get; internal set; }
        public int DominantGridPoints { get; internal set; }
        public double? FractionOfTotalVariance { get; internal set; }
    }
    public sealed class NoiseSpectrumLedger
    {
        private readonly List<double> _frequencies=new List<double>();
        private readonly List<ComponentInstanceId> _owners=new List<ComponentInstanceId>();
        private readonly List<string> _mechanisms=new List<string>();
        private readonly List<List<double>> _densities=new List<List<double>>();
        private bool _sealed;
        public int SourceCount=>_owners.Count;
        public int PointCount=>_frequencies.Count;
        public void Append(double frequency,IReadOnlyList<CircuitNoiseRow> rows)
        {
            if(_sealed)
                throw new InvalidOperationException("Noise spectral ledger already sealed.");
            if(rows==null||rows.Count==0||rows.Count>4096||_frequencies.Count>=4097||!double.IsFinite(frequency)||frequency<=0||
                _frequencies.Count>0&&frequency<=_frequencies[_frequencies.Count-1])
                throw new ArgumentException("Noise ledger needs ordered finite frequencies and 1..4096 sources.");
            if((long)(_frequencies.Count+1)*rows.Count>2000000)
                throw new ArgumentException("Noise ledger exceeds two million per-source spectral cells.");
            if(_frequencies.Count>0&&rows.Count!=_owners.Count)
                throw new ArgumentException("Noise spectral source count changed across grid.");
            var keys=new HashSet<string>(StringComparer.Ordinal);
            for(int j=0;j<rows.Count;j++)
            {
                var row=rows[j];
                if(row==null||row.Primitive.IsEmpty||string.IsNullOrWhiteSpace(row.Model)||!double.IsFinite(row.OutputPowerDensity)||row.OutputPowerDensity<0)
                    throw new ArgumentException("Invalid attributed noise spectral row.");
                string key=row.Primitive.Value.Length+":"+row.Primitive.Value+":"+row.Model;
                if(!keys.Add(key))
                    throw new ArgumentException("Duplicate noise source identity/mechanism.");
                if(_frequencies.Count>0&&(_owners[j]!=row.Primitive||_mechanisms[j]!=row.Model))
                    throw new ArgumentException("Noise source identity/order changed across grid; attribution refused.");
            }
            if(_frequencies.Count==0)
                foreach(var row in rows)
                {
                    _owners.Add(row.Primitive);
                    _mechanisms.Add(row.Model);
                    _densities.Add(new List<double>());
                }
            for(int j=0;j<rows.Count;j++)
                _densities[j].Add(rows[j].OutputPowerDensity);
            _frequencies.Add(frequency);
        }
        public IReadOnlyList<NoiseSourceSpectrum> Seal(double totalVariance)
        {
            if(_sealed||_frequencies.Count<2||!double.IsFinite(totalVariance)||totalVariance<0)
                throw new ArgumentException("Noise ledger must be unsealed with >=2 points and finite total variance.");
            var result=new List<NoiseSourceSpectrum>();
            var dominance=new int[_owners.Count];
            for(int i=0;i<_frequencies.Count;i++)
            {
                int largest=-1; double maximum=0;
                for(int j=0;j<_owners.Count;j++)
                    if(_densities[j][i]>maximum)
                    {
                        maximum=_densities[j][i];
                        largest=j;
                    }
                // All-zero spectra have no dominant source; exact ties retain stable first source.
                if(largest>=0) dominance[largest]++;
            }
            double sum=0;
            for(int j=0;j<_owners.Count;j++)
            {
                var data=_densities[j]; double integral=0,maximum=0,peak=_frequencies[0];
                for(int i=0;i<data.Count;i++)
                {
                    if(data[i]>maximum) {maximum=data[i]; peak=_frequencies[i];}
                    if(i>0)
                    {
                        double halfWidth=(_frequencies[i]-_frequencies[i-1])/2;
                        integral+=halfWidth*data[i-1]+halfWidth*data[i];
                    }
                }
                if(!double.IsFinite(integral)||integral<0)
                    throw new ArgumentException("Attributed noise integral exceeds finite support.");
                sum+=integral;
                result.Add(new NoiseSourceSpectrum
                {
                    Primitive=_owners[j],Mechanism=_mechanisms[j],OutputDensities=new List<double>(data).AsReadOnly(),
                    IntegratedVariance=integral,ObservedMaximumDensity=maximum,ObservedMaximumFrequency=peak,
                    DominantGridPoints=dominance[j],FractionOfTotalVariance=totalVariance>0?integral/totalVariance:(double?)null
                });
            }
            double scale=Math.Max(sum,totalVariance);
            if(!double.IsFinite(sum)||(scale>0&&Math.Abs(sum/scale-totalVariance/scale)>1e-10))
                throw new ArgumentException("Noise source attribution fails integrated variance closure.");
            _sealed=true;
            return result.AsReadOnly();
        }
    }
}
