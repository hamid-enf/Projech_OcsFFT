using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class BoardInstrumentContact
    {
        public string Instrument { get; }
        public int Channel { get; }
        public string Terminal { get; }
        public BreadboardContactLocation Location { get; }
        internal BoardInstrumentContact(string instrument,int channel,string terminal,BreadboardContactLocation location)
        {
            Instrument=instrument;
            Channel=channel;
            Terminal=terminal;
            Location=location;
        }
    }
    /// <summary>
    /// Read-only ownership/contact evidence for one explicit board. Route
    /// membership is mechanical, not a claim about ideal-net equivalence.
    /// Crossing jumpers and external instrument tips remain attached to the
    /// same actual holes; their cable length/tension is not certified here.
    /// </summary>
    public sealed class BoardAssemblyInventory
    {
        public BoardId Board { get; }
        public IReadOnlyList<ComponentInstanceId> Owners { get; }
        public IReadOnlyList<WireRouteId> InternalRoutes { get; }
        public IReadOnlyList<WireRouteId> CrossingRoutes { get; }
        public IReadOnlyList<string> InternalJumpers { get; }
        public IReadOnlyList<string> CrossingJumpers { get; }
        public IReadOnlyList<BoardInstrumentContact> InstrumentContacts { get; }
        public int ActualSeatCount { get; }
        public bool HasExternalConnections=>CrossingRoutes.Count!=0||CrossingJumpers.Count!=0||InstrumentContacts.Count!=0;
        private BoardAssemblyInventory(LabProject source,BoardId board)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(board.IsEmpty||!source.Breadboards.Contains(board)) throw new ArgumentException("Existing selected board required for assembly inventory.");
            Board=board;
            var owners=new HashSet<ComponentInstanceId>();
            int actualSeats=0;
            foreach(var mount in source.Breadboards.Mounts)
                if(mount.Value==board) owners.Add(mount.Key);
            foreach(var seat in source.BreadboardSeats.Seats)
                if(seat.Location.BoardId==board)
                {
                    actualSeats++;
                    owners.Add(seat.Pin.Owner);
                }
            ActualSeatCount=actualSeats;
            Owners=Array.AsReadOnly(owners.OrderBy(id=>id.Value,StringComparer.Ordinal).ToArray());
            var internalRoutes=new List<WireRouteId>();
            var crossingRoutes=new List<WireRouteId>();
            foreach(var route in source.WireRoutes.Routes)
            {
                bool a=owners.Contains(route.StartPin.Owner);
                bool b=owners.Contains(route.EndPin.Owner);
                if(a&&b) internalRoutes.Add(route.Id);
                else if(a||b) crossingRoutes.Add(route.Id);
            }
            InternalRoutes=Array.AsReadOnly(internalRoutes.OrderBy(id=>id.Value,StringComparer.Ordinal).ToArray());
            CrossingRoutes=Array.AsReadOnly(crossingRoutes.OrderBy(id=>id.Value,StringComparer.Ordinal).ToArray());
            var internalJumpers=new List<string>();
            var crossingJumpers=new List<string>();
            foreach(var jumper in source.Breadboards.Jumpers)
            {
                bool a=jumper.Start.BoardId==board;
                bool b=jumper.End.BoardId==board;
                if(a&&b) internalJumpers.Add(jumper.Id);
                else if(a||b) crossingJumpers.Add(jumper.Id);
            }
            InternalJumpers=Array.AsReadOnly(internalJumpers.OrderBy(id=>id,StringComparer.Ordinal).ToArray());
            CrossingJumpers=Array.AsReadOnly(crossingJumpers.OrderBy(id=>id,StringComparer.Ordinal).ToArray());
            var tips=new List<BoardInstrumentContact>();
            for(int channel=1;channel<=4;channel++)
            {
                Add(tips,board,"$supply",channel,"positive",source.DcSupply.Channel(channel).Positive);
                Add(tips,board,"$supply",channel,"negative",source.DcSupply.Channel(channel).Negative);
                Add(tips,board,"$generator",channel,"positive",source.Generator.Channel(channel).Positive);
                Add(tips,board,"$generator",channel,"negative",source.Generator.Channel(channel).Negative);
                Add(tips,board,"$scope",channel,"tip",source.Scope.Channel(channel).Tip);
                Add(tips,board,"$scope",channel,"return",source.Scope.Channel(channel).Ground);
            }
            InstrumentContacts=tips.AsReadOnly();
        }
        private static void Add(List<BoardInstrumentContact> list,BoardId board,string instrument,int channel,
            string terminal,BreadboardContactLocation? location)
        {
            if(location.HasValue&&location.Value.BoardId==board)
                list.Add(new BoardInstrumentContact(instrument,channel,terminal,location.Value));
        }
        public static BoardAssemblyInventory Inspect(LabProject source,BoardId board)=>new BoardAssemblyInventory(source,board);
        public string Describe()
        {
            return "Board "+Board+": "+Owners.Count+" moving owners, "+ActualSeatCount+" actual component seats; "
                +InternalRoutes.Count+" internal / "+CrossingRoutes.Count+" crossing explicit routes; "
                +InternalJumpers.Count+" internal / "+CrossingJumpers.Count+" crossing jumpers; "
                +InstrumentContacts.Count+" external instrument contacts. Contact identities stay fixed. Cable tension and path feasibility are not certified.";
        }
    }
}
