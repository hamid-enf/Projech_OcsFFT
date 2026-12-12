using System;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class NoiseCovarianceDiagnostics
    {
        public double? RelativeDifferenceIdentityResidual { get; private set; }
        public double MinimumNormalizedHermitianEigenvalue { get; private set; }
        public bool ZeroScale { get; private set; }
        public string Interpretation { get; private set; }
        internal static NoiseCovarianceDiagnostics Analyze(double auto1,double auto2,Complex cross,double difference)
        {
            if(!double.IsFinite(auto1)||!double.IsFinite(auto2)||!double.IsFinite(difference)||auto1<0||auto2<0||difference<0||
                !double.IsFinite(cross.Real)||!double.IsFinite(cross.Imaginary)||!double.IsFinite(cross.Magnitude))
                throw new ArgumentException("Nonfinite/negative covariance diagnostics input.");
            double scale=Math.Max(Math.Max(auto1,auto2),Math.Max(cross.Magnitude,difference));
            if(scale==0)
                return new NoiseCovarianceDiagnostics
                {
                    ZeroScale=true,
                    Interpretation="Zero covariance scale: normalized difference residual undefined; not proof of zero total physical noise."
                };
            double a=auto1/scale,b=auto2/scale,d=difference/scale;
            var c=cross/scale;
            double reconstructed=a+b-2*c.Real;
            double residual=Math.Abs(d-reconstructed);
            // Normalize the Hermitian matrix before eigensolving to avoid squaring extreme physical units.
            double mean=.5*a+.5*b;
            double delta=.5*a-.5*b;
            double radius=new Complex(delta,c.Magnitude).Magnitude;
            double minimum=mean-radius;
            if(!double.IsFinite(minimum)||minimum< -1e-8||residual>1e-8)
                throw new ArgumentException("Cross-noise covariance or differential identity is inconsistent beyond numerical tolerance.");
            return new NoiseCovarianceDiagnostics
            {
                RelativeDifferenceIdentityResidual=residual,
                MinimumNormalizedHermitianEigenvalue=minimum,
                Interpretation="Normalized Hermitian covariance eigenvalue and direct-difference closure check; a consistency diagnostic, not a model accuracy bound. Tolerance 1e-8 of covariance scale."
            };
        }
        public string ToText()
        {
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            return "Covariance difference identity residual: "+
                (RelativeDifferenceIdentityResidual.HasValue?RelativeDifferenceIdentityResidual.Value.ToString("G17",culture):"undefined")+
                "; minimum normalized Hermitian eigenvalue: "+MinimumNormalizedHermitianEigenvalue.ToString("G17",culture)+". "+Interpretation;
        }
    }
}
