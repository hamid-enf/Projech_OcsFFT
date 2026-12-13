using System.Windows;
using System.Windows.Controls;

namespace Enf.OcsFFT.App.Views
{
    public partial class CircuitLabWindow
    {
        private ScrollViewer _wireEditorHost;
        private void ShowInstrumentLeadSelection(string identity)
        {
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            _selectedJumperId=null;
            InlineWireEditor.Visibility=Visibility.Collapsed;
            CompactWireSelection.Visibility=Visibility.Collapsed;
            SelectionLine.Text="Selected lead "+identity+" · choose a free breadboard hole; Esc or empty space cancels without unplugging.";
        }
        private void DismissWorkbenchPanels()
        {
            CancelScopeAttachment(); CancelGeneratorAttachment(); CancelSupplyAttachment();
            if(WorkspaceDockPin.IsChecked!=true) OnHideWorkspaceDock(this,new RoutedEventArgs());
            if(WorkspaceDockPin.IsChecked!=true) HideStudioPanel();
            InlineWireEditor.Visibility=Visibility.Collapsed;
            CompactWireSelection.Visibility=Visibility.Collapsed;
            _selectedJumperId=null; _selectedBenchInstrument=null;
            _lastPicked=default(Enf.OcsFFT.Core.Lab.Domain.ComponentInstanceId);
            _lastPin=default(Enf.OcsFFT.Core.Lab.Domain.PinId);
            RefreshElectricalSelectionReadout();
            SelectionLine.Text=WorkspaceDockPin.IsChecked==true?"No selection · pinned panel retained.":"No selection · panels minimized. Select an instrument body to reopen its controls.";
            LabViewport.Focus();
        }
        private void OnEditSelectedWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation();
            if(string.IsNullOrEmpty(_selectedJumperId)) return;
            if(_wireEditorHost==null)
            {
                DetachWorkspaceElement(JumperInspectorCard);
                _wireEditorHost=new ScrollViewer {Content=JumperInspectorCard,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            }
            if(InlineWireEditor.Content==null) InlineWireEditor.Content=_wireEditorHost;
            InlineWireEditor.Visibility=InlineWireEditor.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            CompactWireSelection.Visibility=Visibility.Visible;
        }
        private void OnCompactDeleteWire(object sender,RoutedEventArgs e)
        {
            LabLogOperation(); DeleteSelectedJumper(); CompactWireSelection.Visibility=Visibility.Collapsed;
        }
        private void OnDismissWireSelection(object sender,RoutedEventArgs e)
        { InlineWireEditor.Visibility=Visibility.Collapsed; CompactWireSelection.Visibility=Visibility.Collapsed; }
    }
}
