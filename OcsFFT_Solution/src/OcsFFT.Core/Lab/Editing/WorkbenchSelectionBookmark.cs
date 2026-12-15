using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Identity-only selection, never a retained reference to an old graph object.</summary>
    public sealed class WorkbenchSelectionBookmark
    {
        public ComponentInstanceId Component { get; }
        public PinId Pin { get; }
        public BoardId Board { get; }
        public WorkbenchSelectionBookmark(ComponentInstanceId component,PinId pin,BoardId board)
        {
            if(!pin.IsEmpty&&(component.IsEmpty||pin.Owner!=component))
                throw new ArgumentException("Selected pin must belong to the selected component identity.");
            Component=component;
            Pin=pin;
            Board=board;
        }
        public WorkbenchSelectionBookmark Resolve(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var component=project.Graph.Component(Component);
            var selected=component==null?default(ComponentInstanceId):Component;
            var pin=component!=null&&!Pin.IsEmpty&&
                component.Pins.Any(p=>string.Equals(p.Name,Pin.PinName,StringComparison.Ordinal))
                    ?Pin:default(PinId);
            var board=project.Breadboards.Contains(Board)?Board:default(BoardId);
            return new WorkbenchSelectionBookmark(selected,pin,board);
        }
        public bool SameSelection(WorkbenchSelectionBookmark other)
        {
            return other!=null&&Component==other.Component&&Pin==other.Pin&&Board==other.Board;
        }
        public string Describe()
        {
            return "Workbench identity selection\nComponent: "+(Component.IsEmpty?"none":Component.Value)+
                "\nTerminal: "+(Pin.IsEmpty?"none":Pin.Value)+"\nBoard: "+(Board.IsEmpty?"none":Board.Value)+
                "\nDeleted owners/pins/boards are cleared, never replaced by a nearest or similarly named object.";
        }
    }
}
