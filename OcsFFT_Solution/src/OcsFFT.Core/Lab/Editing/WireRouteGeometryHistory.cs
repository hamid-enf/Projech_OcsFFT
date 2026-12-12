using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class WireRouteGeometryHistory
    {
        private readonly List<WireRouteGeometryChange> _undo=new List<WireRouteGeometryChange>();
        private readonly List<WireRouteGeometryChange> _redo=new List<WireRouteGeometryChange>();
        private readonly int _capacity;
        public int UndoCount=>_undo.Count;
        public int RedoCount=>_redo.Count;
        public WireRouteGeometryChange NextUndo=>_undo.Count>0?_undo[_undo.Count-1]:null;
        public WireRouteGeometryChange NextRedo=>_redo.Count>0?_redo[_redo.Count-1]:null;
        public WireRouteGeometryHistory(int capacity=32)
        {
            if(capacity<1||capacity>128)
                throw new ArgumentException("Route geometry history requires capacity 1..128.");
            _capacity=capacity;
        }
        public void Commit(WireRouteGeometryChange change,WireRouteMap routes,BenchCablePoint start,BenchCablePoint end)
        {
            if(change==null)
                throw new ArgumentNullException(nameof(change));
            change.Apply(routes,start,end);
            // History changes only after the route transaction succeeded.
            _redo.Clear();
            _undo.Add(change);
            if(_undo.Count>_capacity)
                _undo.RemoveAt(0);
        }
        public WireRouteGeometryChange Undo(WireRouteMap routes,BenchCablePoint start,BenchCablePoint end)
        {
            var change=NextUndo;
            if(change==null)
                throw new InvalidOperationException("No session route geometry edit to undo.");
            change.Undo(routes,start,end);
            _undo.RemoveAt(_undo.Count-1);
            _redo.Add(change);
            return change;
        }
        public WireRouteGeometryChange Redo(WireRouteMap routes,BenchCablePoint start,BenchCablePoint end)
        {
            var change=NextRedo;
            if(change==null)
                throw new InvalidOperationException("No session route geometry edit to redo.");
            change.Apply(routes,start,end);
            _redo.RemoveAt(_redo.Count-1);
            _undo.Add(change);
            return change;
        }
        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
        public string Describe()
        {
            return "Session route geometry undo: "+UndoCount+"; redo: "+RedoCount+"; capacity: "+_capacity+
                ". Each operation validates its exact expected route and terminal positions. Deleted/replaced/intervening edits are never overwritten.";
        }
    }
}
