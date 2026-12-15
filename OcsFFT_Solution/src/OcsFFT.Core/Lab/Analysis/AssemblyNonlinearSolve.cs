using System;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    internal sealed class AssemblyNonlinearResult
    {
        public double[] Vector { get; }
        public AssemblyEvaluation Evaluation { get; }
        public int Iterations { get; }
        public AssemblyNonlinearResult(double[] vector,AssemblyEvaluation evaluation,int iterations)
        {
            Vector=(double[])vector.Clone();
            Evaluation=evaluation;
            Iterations=iterations;
        }
    }
    internal static class AssemblyNonlinearSolve
    {
        public static AssemblyNonlinearResult Solve(AssemblyUnknownLayout layout,AssemblyInterval interval,CancellationToken cancellation)
        {
            double[] vector=(double[])interval.Previous.Clone();
            for(int iteration=0;iteration<48;iteration++)
            {
                cancellation.ThrowIfCancellationRequested();
                var evaluation=AssemblyDeviceStamps.Evaluate(layout,vector,interval,false,false);
                double norm=evaluation.Norm();
                if(norm<=1)
                {
                    // A zero residual on a floating island is not a unique operating solution.
                    // Check the supported tangent rank even when no Newton correction was needed.
                    Linear(Jacobian(layout,vector,interval,evaluation,cancellation),new double[layout.Count]);
                    var strict=AssemblyDeviceStamps.Evaluate(layout,vector,interval,true);
                    return new AssemblyNonlinearResult(vector,strict,iteration);
                }
                double[,] jacobian=Jacobian(layout,vector,interval,evaluation,cancellation);
                var right=new double[layout.Count];
                for(int row=0;row<right.Length;row++) right[row]=-evaluation.Residual[row]/layout.Variables[row].ResidualScale;
                double[] normalized=Linear(jacobian,right);
                var direction=new double[layout.Count];
                for(int index=0;index<direction.Length;index++)
                {
                    var variable=layout.Variables[index];
                    double proposed=vector[index]+normalized[index]*variable.ProbeScale;
                    // Project the search direction, not the accepted physical law.
                    // A reservoir at exactly zero can have an outward trial
                    // Newton component; a global feasible fraction then becomes
                    // zero and prevents all other unknowns from moving.
                    direction[index]=Math.Clamp(proposed,variable.Minimum,variable.Maximum)-vector[index];
                }
                double alpha=1;
                bool accepted=false;
                for(int attempt=0;attempt<24&&alpha>1e-12;attempt++,alpha*=.5)
                {
                    var candidate=new double[vector.Length];
                    for(int index=0;index<candidate.Length;index++) candidate[index]=Math.Clamp(vector[index]+alpha*direction[index],layout.Variables[index].Minimum,layout.Variables[index].Maximum);
                    try
                    {
                        var trial=AssemblyDeviceStamps.Evaluate(layout,candidate,interval,false,false);
                        if(trial.Norm()<norm*(1-1e-4*alpha)||trial.Norm()<=1)
                        {
                            vector=candidate;
                            accepted=true;
                            break;
                        }
                    }
                    catch(ArgumentException) { }
                    catch(InvalidOperationException) { }
                }
                if(!accepted) throw new InvalidOperationException("Projected damped coupled nodal/state Newton step has no supported residual-decreasing candidate at iteration "+iteration+", scaled residual "+norm.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)+". No gmin, hidden clamp law or fake converged state inserted.");
            }
            throw new InvalidOperationException("Coupled nodal/state Newton iteration budget exhausted.");
        }
        private static double[,] Jacobian(AssemblyUnknownLayout layout,double[] vector,AssemblyInterval interval,AssemblyEvaluation baseline,CancellationToken cancellation)
        {
            int count=layout.Count;
            var matrix=new double[count,count];
            for(int column=0;column<count;column++)
            {
                cancellation.ThrowIfCancellationRequested();
                var variable=layout.Variables[column];
                double magnitude=1e-6*Math.Max(Math.Abs(vector[column]),variable.ProbeScale);
                bool computed=false;
                for(int sign=1;sign>=-1;sign-=2)
                {
                    double h=sign*magnitude,perturbed=vector[column]+h;
                    if(perturbed<variable.Minimum||perturbed>variable.Maximum||perturbed==vector[column]) continue;
                    var probe=(double[])vector.Clone();
                    probe[column]=perturbed;
                    try
                    {
                        var result=AssemblyDeviceStamps.Evaluate(layout,probe,interval,false,false);
                        for(int row=0;row<count;row++)
                            matrix[row,column]=(result.Residual[row]-baseline.Residual[row])/h*variable.ProbeScale/layout.Variables[row].ResidualScale;
                        computed=true;
                        break;
                    }
                    catch(ArgumentException) { }
                    catch(InvalidOperationException) { }
                }
                if(!computed) throw new InvalidOperationException("Cannot form a supported one-sided constitutive Jacobian column for "+variable.Key+"; review explicit initial node/state support.");
            }
            return matrix;
        }
        private static double[] Linear(double[,] matrix,double[] rhs)
        {
            int count=rhs.Length;
            // Contiguous independent rows avoid multidimensional indexing in
            // elimination and permit SIMD without changing reduction order.
            var a=new double[count][];
            for(int row=0;row<count;row++)
            {
                a[row]=new double[count];
                for(int column=0;column<count;column++) a[row][column]=matrix[row,column];
            }
            var b=(double[])rhs.Clone();
            for(int row=0;row<count;row++)
            {
                double largest=0;
                for(int column=0;column<count;column++) largest=Math.Max(largest,Math.Abs(a[row][column]));
                if(!double.IsFinite(largest)||largest==0) throw new InvalidOperationException("Unconstrained or unsupported assembly equation: floating terminal/state, duplicate ideal constraint, or zero Jacobian row.");
                DenseRowOperations.Divide(a[row],0,count,largest);
                b[row]/=largest;
            }
            for(int pivot=0;pivot<count;pivot++)
            {
                int chosen=pivot;
                for(int row=pivot+1;row<count;row++) if(Math.Abs(a[row][pivot])>Math.Abs(a[chosen][pivot])) chosen=row;
                if(Math.Abs(a[chosen][pivot])<1e-13) throw new InvalidOperationException("Singular/ill-conditioned assembly: no ground shunt or automatic voltage-reference repair is inserted.");
                if(chosen!=pivot)
                {
                    (a[chosen],a[pivot])=(a[pivot],a[chosen]);
                    (b[chosen],b[pivot])=(b[pivot],b[chosen]);
                }
                for(int row=pivot+1;row<count;row++)
                {
                    double ratio=a[row][pivot]/a[pivot][pivot];
                    a[row][pivot]=0;
                    DenseRowOperations.SubtractScaled(a[row],a[pivot],pivot+1,count-pivot-1,ratio);
                    b[row]-=ratio*b[pivot];
                }
            }
            var result=new double[count];
            for(int row=count-1;row>=0;row--)
            {
                double value=b[row];
                for(int column=row+1;column<count;column++) value-=a[row][column]*result[column];
                result[row]=value/a[row][row];
                if(!double.IsFinite(result[row])) throw new InvalidOperationException("Nonfinite coupled assembly linear correction.");
            }
            return result;
        }
    }
}
