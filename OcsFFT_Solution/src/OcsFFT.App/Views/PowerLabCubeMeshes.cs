using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>Round-23: the baked ChilaBoard STEP meshes. Geometry
    /// lives in the embedded <c>powerlab_meshes.bin</c> (offline bake:
    /// Altium PcbLib → zlib → STEP → glTF → this format), quantized
    /// int16/int8 around a per-model center, in MILLIMETRES. The cube
    /// renders these directly — the owner's «گرافیک واقعیشون» — with
    /// the model's real colors; value bands are painted on top by the
    /// caller (axial bodies only).</summary>
    internal static class PowerLabCubeMeshes
    {
        /// <summary>Visual scale shared with the procedural fallback
        /// (mm × 0.42) so the camera/zoom law is unchanged.</summary>
        private const double Scale = 0.42;

        internal sealed class Group
        {
            public MeshGeometry3D Mesh;
            public Color Color;
        }

        internal sealed class Model
        {
            public readonly List<Group> Groups = new List<Group>();

            /// <summary>Round-24: the model's OWN colour-band surfaces
            /// as group indices sorted left→right along +X (v4 bin).
            /// Null/empty = the STEP has no separate band meshes.</summary>
            public List<int> Bands;
        }

        private static Dictionary<string, Model> _models;

        /// <summary>The baked model for a key ("0207", "0805", "TO92"),
        /// or null when no mesh was baked for it (procedural fallback).</summary>
        internal static Model Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var all = _models ?? (_models = Load());
            Model m;
            return all.TryGetValue(key, out m) ? m : null;
        }

        private static Dictionary<string, Model> Load()
        {
            var map = new Dictionary<string, Model>(StringComparer.Ordinal);
            Stream s = null;
            Assembly asm = typeof(PowerLabCubeMeshes).Assembly;
            string[] names = asm.GetManifestResourceNames();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].EndsWith("powerlab_meshes.bin",
                    StringComparison.OrdinalIgnoreCase))
                {
                    s = asm.GetManifestResourceStream(names[i]);
                    break;
                }
            }
            if (s == null) return map;   // no resource: procedural fallback
            using (var br = new BinaryReader(s))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'P' || magic[1] != 'L'
                    || magic[2] != 'M' || magic[3] != '1') return map;
                int count = br.ReadInt32();
                for (int mi = 0; mi < count; mi++)
                {
                    int klen = br.ReadInt32();
                    string key = System.Text.Encoding.UTF8.GetString(
                        br.ReadBytes(klen));
                    double cx = br.ReadSingle();
                    double cy = br.ReadSingle();
                    double cz = br.ReadSingle();
                    double qscale = br.ReadSingle();
                    br.ReadBytes(16);            // body span (caller reads
                                                // it from the manifest)
                    int nverts = br.ReadInt32();
                    var pos = new Point3D[nverts];
                    for (int v = 0; v < nverts; v++)
                    {
                        double qx = br.ReadInt16();
                        double qy = br.ReadInt16();
                        double qz = br.ReadInt16();
                        pos[v] = new Point3D(
                            (cx + qx / qscale) * Scale,
                            (cy + qy / qscale) * Scale,
                            (cz + qz / qscale) * Scale);
                    }
                    var nrm = new Vector3D[nverts];
                    for (int v = 0; v < nverts; v++)
                    {
                        double nx = br.ReadSByte() / 127.0;
                        double ny = br.ReadSByte() / 127.0;
                        double nz = br.ReadSByte() / 127.0;
                        var n = new Vector3D(nx, ny, nz);
                        nrm[v] = n.Length > 1e-9 ? n : new Vector3D(0, 1, 0);
                    }
                    int ntris = br.ReadInt32();
                    var idx = new int[ntris * 3];
                    for (int t = 0; t < ntris * 3; t++)
                        idx[t] = br.ReadUInt16();
                    int nmats = br.ReadInt32();
                    var cols = new Color[nmats];
                    for (int c = 0; c < nmats; c++)
                    {
                        byte r = br.ReadByte(), g = br.ReadByte();
                        byte b = br.ReadByte(), a = br.ReadByte();
                        cols[c] = Color.FromArgb(a, r, g, b);
                    }
                    int nranges = br.ReadInt32();
                    var model = new Model();
                    for (int ri = 0; ri < nranges; ri++)
                    {
                        int mat = br.ReadInt32();
                        int start = br.ReadUInt16();
                        int len = br.ReadUInt16();
                        var mesh = new MeshGeometry3D();
                        var pc = new Point3DCollection(nverts);
                        for (int v = 0; v < nverts; v++) pc.Add(pos[v]);
                        mesh.Positions = pc;
                        var nc = new Vector3DCollection(nverts);
                        for (int v = 0; v < nverts; v++) nc.Add(nrm[v]);
                        mesh.Normals = nc;
                        var tc = new Int32Collection(len * 3);
                        for (int t = 0; t < len * 3; t++)
                            tc.Add(idx[(start * 3) + t]);
                        mesh.TriangleIndices = tc;
                        mesh.Freeze();
                        var group = new Group
                        {
                            Mesh = mesh,
                            Color = mat >= 0 && mat < cols.Length
                                ? cols[mat] : Colors.Gray
                        };
                        model.Groups.Add(group);
                    }
                    // v4 trailer: band order (range indices L→R).
                    // An older bin simply ends here.
                    try
                    {
                        int nb = br.ReadInt32();
                        if (nb > 0 && nb <= nranges)
                        {
                            var bl = new List<int>(nb);
                            for (int bi = 0; bi < nb; bi++)
                                bl.Add(br.ReadInt32());
                            model.Bands = bl;
                        }
                    }
                    catch (System.IO.EndOfStreamException)
                    {
                        // pre-v4 bin: no band metadata
                    }
                    map[key] = model;
                }
            }
            return map;
        }
    }
}
