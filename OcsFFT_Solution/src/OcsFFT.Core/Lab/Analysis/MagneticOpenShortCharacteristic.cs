using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MagneticOpenShortPoint
    {
        public double FrequencyHz { get; }
        public Complex OpenInputOhms { get; }
        public Complex ShortedInputOhms { get; }
        public double OpenApparentHenries { get; }
        public double ShortedApparentHenries { get; }
        internal MagneticOpenShortPoint(PartValue value,double frequency)
        {
            FrequencyHz=frequency;
            var open=new Complex?[value.Magnetic.WindingCount-1]; var shorts=new Complex?[open.Length];
            for(int i=0;i<shorts.Length;i++) shorts[i]=Complex.Zero;
            OpenInputOhms=MagneticLoadedPort.Evaluate(value,frequency,Complex.One,open).InputOhms;
            ShortedInputOhms=MagneticLoadedPort.Evaluate(value,frequency,Complex.One,shorts).InputOhms;
            OpenApparentHenries=OpenInputOhms.Imaginary/(2*Math.PI*frequency);
            ShortedApparentHenries=ShortedInputOhms.Imaginary/(2*Math.PI*frequency);
            if(!double.IsFinite(OpenApparentHenries)||!double.IsFinite(ShortedApparentHenries)) throw new ArgumentException("Magnetic open/short apparent-inductance overflow.");
        }
    }
    /// <summary>Independent matrix-derived open/short fixture; the DCR of a
    /// shorted winding remains in circuit. No ideal secondary-R bypass.</summary>
    public sealed class MagneticOpenShortCharacteristic
    {
        public IReadOnlyList<MagneticOpenShortPoint> Points { get; }
        private MagneticOpenShortCharacteristic(PartValue value,double minimum,double maximum,int count)
        {
            if(value?.Magnetic==null||!double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum<=0||maximum<=minimum||maximum>1e9||count<2||count>129)
                throw new ArgumentException("Open/short sweep needs 2..129 logarithmic points, 0 < minimum < maximum ≤ 1e9 Hz.");
            var rows=new List<MagneticOpenShortPoint>();
            for(int i=0;i<count;i++)
            {
                double frequency=i==0?minimum:i==count-1?maximum:minimum*Math.Exp(Math.Log(maximum/minimum)*i/(count-1));
                rows.Add(new MagneticOpenShortPoint(value,frequency));
            }
            Points=new ReadOnlyCollection<MagneticOpenShortPoint>(rows);
        }
        public static MagneticOpenShortCharacteristic Sweep(PartValue value,double minimum,double maximum,int count=17)
        {
            return new MagneticOpenShortCharacteristic(value,minimum,maximum,count);
        }
        public string Describe()
        {
            var text=new StringBuilder("SEPARATE PRIMARY OPEN/SHORT FIXTURES\n");
            text.AppendLine("All secondaries open versus all secondaries externally shorted. Internal winding DCR remains. Apparent L = Im(Zinput)/(2*pi*f); it is a port representation, not a fitted material parameter or a measured coupling coefficient. No bench connection is changed.");
            text.AppendLine("frequency_Hz\topen_Re_ohm\topen_Im_ohm\tshort_Re_ohm\tshort_Im_ohm\topen_apparent_H\tshort_apparent_H");
            foreach(var row in Points)
                text.Append(N(row.FrequencyHz)).Append('\t').Append(N(row.OpenInputOhms.Real)).Append('\t').Append(N(row.OpenInputOhms.Imaginary)).Append('\t')
                    .Append(N(row.ShortedInputOhms.Real)).Append('\t').Append(N(row.ShortedInputOhms.Imaginary)).Append('\t').Append(N(row.OpenApparentHenries)).Append('\t').AppendLine(N(row.ShortedApparentHenries));
            return text.ToString();
        }
        public string ToCsv()
        {
            var csv=new StringBuilder("frequency_Hz,open_real_ohm,open_imag_ohm,shorted_real_ohm,shorted_imag_ohm,open_apparent_H,shorted_apparent_H\n");
            foreach(var row in Points)
                csv.Append(N(row.FrequencyHz)).Append(',').Append(N(row.OpenInputOhms.Real)).Append(',').Append(N(row.OpenInputOhms.Imaginary)).Append(',')
                    .Append(N(row.ShortedInputOhms.Real)).Append(',').Append(N(row.ShortedInputOhms.Imaginary)).Append(',').Append(N(row.OpenApparentHenries)).Append(',').AppendLine(N(row.ShortedApparentHenries));
            return csv.ToString();
        }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
