using System;
using System.Collections.Generic;
using System.Windows;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private string BreadboardInsertionFailure(ComponentInstanceId owner)
        {
            try
            {
                var assessment=DiscretePlacementAssessment.ExplainFailure(_graph,_placements,_breadboards,_breadboardSeats,_values,owner,_activeBoardId);
                return assessment.Describe();
            }
            catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException)
            {
                LabLogException(ex);
                return "Insertion could not be assessed: "+ex.Message+"\nNo component was placed.";
            }
        }
        private bool TryPublishPlacedComponent(ComponentInstanceId owner,PartTemplate template)
        {
            try
            {
                RebuildElements();
                _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                return true;
            }
            catch(Exception ex) when(ex is InvalidOperationException||ex is ArgumentException||ex is NotSupportedException||ex is OverflowException)
            {
                LabLogException(ex);
                // Insertion and scene publication are one user action. A failed
                // mesh cannot leave an invisible electrical element behind.
                var component=_graph.Component(owner);
                var createdTerminalNets=new List<NetId>();
                if(component!=null)
                {
                    foreach(var pin in component.Pins)
                    {
                        var id=PinId.Of(owner,pin.Name);
                        var net=_graph.NetOf(id);
                        if(!net.IsEmpty&&net.Value.StartsWith("terminal."+id.Value+".",StringComparison.Ordinal))
                            createdTerminalNets.Add(net);
                    }
                }
                _breadboardSeats.RemoveComponent(owner);
                _breadboards.Unmount(owner);
                _editor.Remove(owner);
                _values.Remove(owner);
                _placements.Remove(owner);
                foreach(var net in createdTerminalNets) _graph.RemoveEmptyNet(net);
                bool restored=false;
                string recoveryError="";
                try
                {
                    RebuildElements();
                    _scene.Rebuild(_graph,_placements,_breadboardSeats,_breadboards,_wireRoutes);
                    restored=true;
                }
                catch(Exception recovery) when(recovery is InvalidOperationException||recovery is ArgumentException||recovery is NotSupportedException||recovery is OverflowException)
                {
                    LabLogException(recovery); recoveryError=recovery.Message;
                }
                RefreshGraphLine();
                RefreshNetChoices();
                string identity=template?.Label??owner.ToString();
                string message="Placement cancelled for "+identity+".\nThe new component, contacts and private terminal nets were removed.\n\nGraphics error: "+ex.Message;
                if(restored) message+="\n\nThe previous workbench scene was restored.";
                else message+="\n\nScene recovery also failed: "+recoveryError+"\nThe electrical component was still rolled back; save the diagnostic log before further edits.";
                ResultBox.Text=message;
                StatusLine.Text="Placement rolled back; see graphics error details.";
                MessageBox.Show(this,message,"Component graphics / placement",MessageBoxButton.OK,MessageBoxImage.Error);
                return false;
            }
        }
    }
}
