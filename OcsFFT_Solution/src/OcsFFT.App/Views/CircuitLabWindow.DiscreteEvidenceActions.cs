using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private void RefreshDiscreteEvidenceActions()
        {
            PartValue value=null;
            if(_values!=null&&_selectedBenchInstrument==null&&string.IsNullOrEmpty(_selectedJumperId)&&!_lastPicked.IsEmpty)
                _values.TryGet(_lastPicked,out value);
            var component=value==null?null:_graph?.Component(_lastPicked);
            var template=component==null?null:PartLibrary.Resolve(component,_values);
            bool selected=component!=null;
            var junction=selected?value.Junction:null;
            var passive=selected?value.Passive:null;
            SetEvidenceAction(JunctionConfigureAction,selected&&template?.IsDiode==true);
            SetEvidenceAction(RgbEvidenceAction,junction?.Rgb!=null);
            SetEvidenceAction(PinEvidenceAction,junction?.Pin!=null);
            SetEvidenceAction(DiffusionEvidenceAction,junction?.Diffusion!=null);
            SetEvidenceAction(MagneticEvidenceAction,selected&&value.Magnetic!=null);
            SetEvidenceAction(NativeEvidenceAction,selected&&value.SourceDefinition?.Network!=null);
            SetEvidenceAction(OpticalEvidenceAction,junction?.Illumination!=null);
            SetEvidenceAction(DoubleLayerEvidenceAction,passive?.DoubleLayer!=null);
            SetEvidenceAction(OxideEvidenceAction,passive?.Oxide!=null);
            SetEvidenceAction(LayeredEvidenceAction,passive?.Layered!=null);
            SetEvidenceAction(FilmEvidenceAction,passive?.FilmRoll!=null);
            SetEvidenceAction(ConstructionEvidenceAction,passive?.Construction!=null);
            SetEvidenceAction(WindingEvidenceAction,passive?.Winding!=null);
            SetEvidenceAction(TuningEvidenceAction,passive?.Tuning!=null);
            SetEvidenceAction(PassiveConfigureAction,selected&&(passive!=null||value.Magnetic!=null||value.Potentiometer!=null));
        }
        private static void SetEvidenceAction(FrameworkElement action,bool relevant)
        {
            // Initial XAML construction can publish a selection refresh before
            // all named controls exist. This never opens or resizes the dock.
            if(action==null) return;
            action.Visibility=relevant?Visibility.Visible:Visibility.Collapsed;
        }
    }
}
