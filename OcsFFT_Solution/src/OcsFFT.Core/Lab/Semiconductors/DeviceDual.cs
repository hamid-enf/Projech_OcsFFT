using System;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceDual
    {
        private readonly double[] _gradient;
        public double Value { get; }
        public int Dimension => _gradient.Length;
        public double Derivative(int index) => _gradient[index];
        private DeviceDual(double value,double[] gradient)
        {
            if(!double.IsFinite(value)||gradient.Any(x=>!double.IsFinite(x))) throw new ArithmeticException("Nonfinite device constitutive arithmetic.");
            Value=value;
            _gradient=gradient;
        }
        public static DeviceDual Constant(double value,int dimension)
        {
            if(dimension<1||dimension>32) throw new ArgumentException("Bounded differential dimension required.");
            return new DeviceDual(value,new double[dimension]);
        }
        public static DeviceDual Variable(double value,int index,int dimension)
        {
            var derivative=new double[dimension];
            derivative[index]=1;
            return new DeviceDual(value,derivative);
        }
        private static void Same(DeviceDual a,DeviceDual b)
        {
            if(a==null||b==null||a.Dimension!=b.Dimension) throw new ArgumentException("Matching local differential spaces required.");
        }
        public static DeviceDual operator +(DeviceDual a,DeviceDual b)
        {
            Same(a,b);
            var derivative=new double[a.Dimension];
            for(int i=0;i<derivative.Length;i++) derivative[i]=a._gradient[i]+b._gradient[i];
            return new DeviceDual(a.Value+b.Value,derivative);
        }
        public static DeviceDual operator -(DeviceDual a,DeviceDual b)
        {
            return a+-b;
        }
        public static DeviceDual operator -(DeviceDual a)
        {
            return a*-1;
        }
        public static DeviceDual operator *(DeviceDual a,DeviceDual b)
        {
            Same(a,b);
            var derivative=new double[a.Dimension];
            for(int i=0;i<derivative.Length;i++) derivative[i]=a._gradient[i]*b.Value+a.Value*b._gradient[i];
            return new DeviceDual(a.Value*b.Value,derivative);
        }
        public static DeviceDual operator *(DeviceDual a,double b)
        {
            return new DeviceDual(a.Value*b,a._gradient.Select(d=>d*b).ToArray());
        }
        public static DeviceDual operator *(double a,DeviceDual b) => b*a;
        public static DeviceDual operator /(DeviceDual a,double b)
        {
            if(!double.IsFinite(b)||b==0) throw new ArithmeticException("Invalid differential divisor.");
            return a*(1/b);
        }
        public static DeviceDual operator +(DeviceDual a,double b) => a+Constant(b,a.Dimension);
        public static DeviceDual operator +(double a,DeviceDual b) => b+a;
        public static DeviceDual operator -(DeviceDual a,double b) => a+-b;
        public static DeviceDual operator -(double a,DeviceDual b) => -b+a;
        public static DeviceDual Positive(DeviceDual value)
        {
            return value.Value>0?value:Constant(0,value.Dimension);
        }
        public static DeviceDual Sqrt(DeviceDual value)
        {
            if(value.Value<=0) throw new ArgumentException("Positive square-root argument required.");
            double root=Math.Sqrt(value.Value);
            return new DeviceDual(root,value._gradient.Select(d=>d/(2*root)).ToArray());
        }
        public static DeviceDual Tanh(DeviceDual value)
        {
            double result=Math.Tanh(value.Value);
            double slope=1-result*result;
            return new DeviceDual(result,value._gradient.Select(d=>d*slope).ToArray());
        }
        public static DeviceDual JunctionExpm1(DeviceDual normalizedVoltage,double continuation)
        {
            DeviceRules.Range(continuation,"exponential continuation",10,60);
            double x=normalizedVoltage.Value;
            double value,slope;
            if(x>continuation)
            {
                slope=Math.Exp(continuation);
                value=slope*(1+x-continuation)-1;
            }
            else
            {
                slope=Math.Exp(x);
                value=Math.Abs(x)<1e-5?x*(1+x*(.5+x/6)):slope-1;
                if(Math.Abs(x)<1e-5) slope=1+x+x*x*.5;
            }
            return new DeviceDual(value,normalizedVoltage._gradient.Select(d=>d*slope).ToArray());
        }
        public double[] GradientCopy() => (double[])_gradient.Clone();
    }
}
