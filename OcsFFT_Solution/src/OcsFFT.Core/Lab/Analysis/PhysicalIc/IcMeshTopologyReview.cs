using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcMeshRegion
    {
        public string Name { get; }
        public int Vertices { get; }
        public int Edges { get; }
        public int Faces { get; }
        public int EulerCharacteristic => Vertices-Edges+Faces;
        public int BoundaryEdges { get; }
        public int NonmanifoldEdges { get; }
        public int WindingConflicts { get; }
        public int DegenerateTriangles { get; }
        internal IcMeshRegion(IcPackageMesh mesh,string region)
        {
            Name=region;
            var faces=mesh.Triangles.Where(t=>t.Region==region).ToArray();
            var vertices=new HashSet<int>();
            var edges=new Dictionary<(int,int),(int Count,int Orientation)>();
            int degenerate=0;
            foreach(var face in faces)
            {
                foreach(int vertex in new[] {face.A,face.B,face.C})
                {
                    if(vertex<0||vertex>=mesh.Vertices.Count) throw new ArgumentException("Mesh face references missing vertex.");
                    vertices.Add(vertex);
                }
                var a=mesh.Vertices[face.A];
                var b=mesh.Vertices[face.B];
                var c=mesh.Vertices[face.C];
                double ux=b.X-a.X,uy=b.Y-a.Y,uz=b.Z-a.Z,vx=c.X-a.X,vy=c.Y-a.Y,vz=c.Z-a.Z;
                double cx=uy*vz-uz*vy,cy=uz*vx-ux*vz,cz=ux*vy-uy*vx;
                if(cx*cx+cy*cy+cz*cz<=1e-40) degenerate++;
                foreach(var edge in new[] {(face.A,face.B),(face.B,face.C),(face.C,face.A)})
                {
                    var key=edge.Item1<edge.Item2?edge:(edge.Item2,edge.Item1);
                    int orientation=edge.Item1<edge.Item2?1:-1;
                    edges.TryGetValue(key,out var old);
                    edges[key]=(old.Count+1,old.Orientation+orientation);
                }
            }
            Vertices=vertices.Count;
            Edges=edges.Count;
            Faces=faces.Length;
            BoundaryEdges=edges.Count(p=>p.Value.Count==1);
            NonmanifoldEdges=edges.Count(p=>p.Value.Count>2);
            WindingConflicts=edges.Count(p=>p.Value.Count==2&&p.Value.Orientation!=0);
            DegenerateTriangles=degenerate;
        }
    }
    public sealed class IcMeshTopologyReview
    {
        public IReadOnlyList<IcMeshRegion> Regions { get; }
        public bool ClosedOrientedShells => Regions.All(p=>p.BoundaryEdges==0&&p.NonmanifoldEdges==0&&p.WindingConflicts==0&&p.DegenerateTriangles==0);
        public IcMeshTopologyReview(IcPackageMesh mesh)
        {
            if(mesh==null) throw new ArgumentNullException(nameof(mesh));
            Regions=Array.AsReadOnly(mesh.Triangles.Select(t=>t.Region).Distinct(StringComparer.Ordinal).Select(r=>new IcMeshRegion(mesh,r)).ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder("Retained package mesh combinatorial shell review\n");
            text.AppendLine("Every region closed, locally oriented and nondegenerate: "+ClosedOrientedShells);
            foreach(var r in Regions) text.AppendLine(r.Name+" | V/E/F "+r.Vertices+" / "+r.Edges+" / "+r.Faces+" | Euler "+r.EulerCharacteristic+" | boundary "+r.BoundaryEdges+" | nonmanifold "+r.NonmanifoldEdges+" | winding conflicts "+r.WindingConflicts+" | degenerate "+r.DegenerateTriangles);
            text.AppendLine("Undirected edge incidence and directed orientation are checked by vertex identity within each separately named shell. A sphere-like closed region normally has Euler characteristic 2, but that alone does not prove embedded geometry. This is not self-intersection, overlapping-shell boolean union, mesh quality/FEA qualification or manufacturer CAD validation. Lead/body shell overlap remains intentional and must not be hidden by a passing topological check.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("region,vertices,edges,faces,euler,boundary_edges,nonmanifold_edges,winding_conflicts,degenerate_triangles\n");
            foreach(var r in Regions) text.AppendLine(string.Join(",",r.Name,r.Vertices,r.Edges,r.Faces,r.EulerCharacteristic,r.BoundaryEdges,r.NonmanifoldEdges,r.WindingConflicts,r.DegenerateTriangles));
            return text.ToString();
        }
    }
}
