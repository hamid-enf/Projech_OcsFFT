using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Exact representable resistor markings; never invents bands for
    /// an arbitrary unrepresentable user value. 10=gold, 11=silver, 12=none.</summary>
    public static class ResistorColourCode
    {
        public static int[] Encode(double ohms,double tolerancePercent)
        {
            if(!double.IsFinite(ohms)||!double.IsFinite(tolerancePercent)||ohms<0||tolerancePercent<0) throw new ArgumentException("Invalid resistor marking value.");
            if(ohms==0) return new[]{0};
            int tolerance=-1;
            double[] percentages={1,2,.5,.25,.1,.05,5,10,20}; int[] colours={1,2,5,6,7,8,10,11,12};
            for(int i=0;i<percentages.Length;i++) if(Math.Abs(tolerancePercent-percentages[i])<1e-7) tolerance=colours[i];
            if(tolerance<0) return Array.Empty<int>();
            foreach(int digits in tolerancePercent>=5?new[]{2,3}:new[]{3,2})
            {
                int exponent=(int)Math.Floor(Math.Log10(ohms))-digits+1;
                if(exponent< -2||exponent>9) continue;
                double significant=ohms/Math.Pow(10,exponent),rounded=Math.Round(significant);
                if(Math.Abs(significant-rounded)>1e-7||rounded<Math.Pow(10,digits-1)||rounded>=Math.Pow(10,digits)) continue;
                var result=new int[digits+2]; int number=(int)rounded;
                for(int i=digits-1;i>=0;i--) { result[i]=number%10; number/=10; }
                result[digits]=exponent==-1?10:exponent==-2?11:exponent; result[digits+1]=tolerance; return result;
            }
            return Array.Empty<int>();
        }
    }
}
