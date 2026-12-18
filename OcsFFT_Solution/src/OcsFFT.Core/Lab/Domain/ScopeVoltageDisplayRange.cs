using System;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>
    /// Legal front-panel fit shared by raw and retained scope records. The fit
    /// never changes the receiver front end, probe loading or stored trajectory.
    /// Signals outside the legal panel range remain explicitly clipped rather
    /// than turning automatic fitting into an acquisition-ending exception.
    /// </summary>
    public sealed class ScopeVoltageDisplayRange
    {
        public const double MinimumDivisionVolts=.001;
        public const double MaximumDivisionVolts=100;
        public const double MaximumPositionMagnitudeVolts=1000;
        public double VoltsPerDivision { get; }
        public double PositionVolts { get; }
        public double LowerVolts { get { return -4*VoltsPerDivision-PositionVolts; } }
        public double UpperVolts { get { return 4*VoltsPerDivision-PositionVolts; } }
        public bool ContainsRequestedExtrema { get; }
        public bool IncludesZero { get { return LowerVolts<=0&&UpperVolts>=0; } }
        public bool ReachedDivisionLimit { get; }
        public bool ReachedPositionLimit { get; }

        private ScopeVoltageDisplayRange(double division,double position,double minimum,double maximum)
        {
            VoltsPerDivision=division;
            PositionVolts=position;
            ContainsRequestedExtrema=minimum>=LowerVolts&&maximum<=UpperVolts;
            ReachedDivisionLimit=division==MaximumDivisionVolts;
            ReachedPositionLimit=Math.Abs(position)==MaximumPositionMagnitudeVolts;
        }

        public static ScopeVoltageDisplayRange Fit(double minimumVolts,double maximumVolts,bool includeZero=true,double marginFraction=.125)
        {
            ValidateExtrema(minimumVolts,maximumVolts);
            if(!double.IsFinite(marginFraction)||marginFraction<0||marginFraction>1)
                throw new ArgumentException("Scope fitting margin must be a finite fraction between zero and one.");
            double low=includeZero?Math.Min(0,minimumVolts):minimumVolts;
            double high=includeZero?Math.Max(0,maximumVolts):maximumVolts;
            // Divide each term first to avoid overflowing high-low for two
            // individually finite opposite-sign voltages.
            double unpaddedDivision=high/8-low/8;
            double requestedDivision=unpaddedDivision*(1+2*marginFraction);
            double division=Math.Clamp(requestedDivision,MinimumDivisionVolts,MaximumDivisionVolts);
            double midpoint=low/2+high/2;
            double position=Math.Clamp(-midpoint,-MaximumPositionMagnitudeVolts,MaximumPositionMagnitudeVolts);
            if(includeZero)
            {
                // If the legal division cannot span both zero and the signal,
                // keep zero visible: the edge-clipping warning explains the
                // unrepresentable amplitude instead of silently losing ground.
                position=Math.Clamp(position,-4*division,4*division);
            }
            return new ScopeVoltageDisplayRange(division,position,minimumVolts,maximumVolts);
        }

        public ScopeChannelSettings Apply(ScopeChannelSettings settings)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            return settings.WithVerticalScale(VoltsPerDivision,PositionVolts);
        }

        public bool IsClipped(double minimumVolts,double maximumVolts)
        {
            ValidateExtrema(minimumVolts,maximumVolts);
            return minimumVolts<LowerVolts||maximumVolts>UpperVolts;
        }

        public double NormalizedDivision(double volts)
        {
            if(!double.IsFinite(volts)) throw new ArgumentException("Only finite voltages can be projected onto the scope display.");
            double result=volts/VoltsPerDivision+PositionVolts/VoltsPerDivision;
            // Saturation is a drawing guard only; moments and exports continue
            // to use the unchanged physical receiver values.
            return Math.Clamp(result,-1000,1000);
        }

        public static ScopeVoltageDisplayRange FromSettings(ScopeChannelSettings settings)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            double lower=-4*settings.VoltsPerDivision-settings.PositionVolts;
            double upper=4*settings.VoltsPerDivision-settings.PositionVolts;
            return new ScopeVoltageDisplayRange(settings.VoltsPerDivision,settings.PositionVolts,lower,upper);
        }

        private static void ValidateExtrema(double minimumVolts,double maximumVolts)
        {
            if(!double.IsFinite(minimumVolts)||!double.IsFinite(maximumVolts)||minimumVolts>maximumVolts)
                throw new ArgumentException("Scope display fitting requires ordered finite voltage extrema.");
        }
    }
}
