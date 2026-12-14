using System;
using System.Numerics;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal static class IcCircuitLinearAlgebra
    {
        public static Complex[] Solve(Complex[,] coefficients,Complex[] values)
        {
            if(coefficients==null||values==null||coefficients.GetLength(0)!=values.Length||coefficients.GetLength(1)!=values.Length||values.Length==0||values.Length>64) throw new ArgumentException("Bounded square complete complex linear system required.");
            int count=values.Length;
            var a=(Complex[,])coefficients.Clone();
            var b=(Complex[])values.Clone();
            var scale=new double[count];
            for(int row=0;row<count;row++)
            {
                if(!Finite(b[row])) throw new ArgumentException("Finite complex right hand side required.");
                for(int column=0;column<count;column++)
                {
                    if(!Finite(a[row,column])) throw new ArgumentException("Finite complex coefficient required.");
                    scale[row]=Math.Max(scale[row],Complex.Abs(a[row,column]));
                }
                if(scale[row]==0) throw new ArgumentException("Singular local equivalent-circuit row; no hidden grounding is inserted.");
            }
            for(int pivot=0;pivot<count;pivot++)
            {
                int best=pivot;
                double quality=0;
                for(int row=pivot;row<count;row++)
                {
                    double ratio=Complex.Abs(a[row,pivot])/scale[row];
                    if(ratio>quality) {quality=ratio;best=row;}
                }
                if(quality<1e-14) throw new ArgumentException("Ill-conditioned or singular local equivalent circuit; explicit finite reference paths are required.");
                if(best!=pivot)
                {
                    for(int column=0;column<count;column++) (a[pivot,column],a[best,column])=(a[best,column],a[pivot,column]);
                    (b[pivot],b[best])=(b[best],b[pivot]);
                    (scale[pivot],scale[best])=(scale[best],scale[pivot]);
                }
                for(int row=pivot+1;row<count;row++)
                {
                    Complex factor=a[row,pivot]/a[pivot,pivot];
                    a[row,pivot]=Complex.Zero;
                    for(int column=pivot+1;column<count;column++) a[row,column]-=factor*a[pivot,column];
                    b[row]-=factor*b[pivot];
                }
            }
            var solution=new Complex[count];
            for(int row=count-1;row>=0;row--)
            {
                Complex rhs=b[row];
                for(int column=row+1;column<count;column++) rhs-=a[row,column]*solution[column];
                solution[row]=rhs/a[row,row];
                if(!Finite(solution[row])) throw new ArgumentException("Nonfinite local equivalent-circuit solution refused.");
            }
            return solution;
        }
        public static Complex[] Multiply(Complex[,] matrix,Complex[] vector)
        {
            if(matrix==null||vector==null||matrix.GetLength(1)!=vector.Length) throw new ArgumentException("Compatible explicit matrix and vector required.");
            var result=new Complex[matrix.GetLength(0)];
            for(int row=0;row<result.Length;row++)
                for(int column=0;column<vector.Length;column++) result[row]+=matrix[row,column]*vector[column];
            return result;
        }
        public static double MaximumResidual(Complex[,] matrix,Complex[] solution,Complex[] rhs)
        {
            var actual=Multiply(matrix,solution);
            if(actual.Length!=rhs.Length) throw new ArgumentException("Compatible explicit residual dimensions required.");
            double maximum=0;
            for(int index=0;index<actual.Length;index++) maximum=Math.Max(maximum,Complex.Abs(actual[index]-rhs[index]));
            return maximum;
        }
        private static bool Finite(Complex value) => double.IsFinite(value.Real)&&double.IsFinite(value.Imaginary);
    }
}
