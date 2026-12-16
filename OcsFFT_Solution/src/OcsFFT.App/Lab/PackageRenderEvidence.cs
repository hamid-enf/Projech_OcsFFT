using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Opt-in, local-only Windows evidence capture for the acceptance runner.
    /// Captures the actual isolated production meshes, not generated artwork.
    /// A captured image is explicitly not a successful visual review. Files are
    /// artifacts outside source control and contain no network-loaded scripts.
    /// </summary>
    internal static class PackageRenderEvidence
    {
        private sealed class Row
        {
            public string Label { get; set; }
            public int Step { get; set; }
            public int? Degrees { get; set; }
            public string Image { get; set; }
            public string Status { get; set; }
            public string Error { get; set; }
            public int Meshes { get; set; }
            public int Vertices { get; set; }
            public int Triangles { get; set; }
            public int SelectableMeshes { get; set; }
            public string[] Terminals { get; set; }
            public string[] SelectionTokens { get; set; }
            public string AutomatedPoseStatus { get; set; }
            public int? CheckedAssertions { get; set; }
            public int? FailedAssertions { get; set; }
            public string[] AssertionFailures { get; set; }
        }
        private static readonly List<Row> Rows=new List<Row>();
        private static string _directory;
        private const int Width=320;
        private const int Height=240;
        private const int MaximumRows=12000;

        internal static void Begin(string directory)
        {
            if(string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Explicit local evidence directory required.");
            string full=Path.GetFullPath(directory);
            Directory.CreateDirectory(full);
            if(Directory.EnumerateFileSystemEntries(full).Any())
                throw new ArgumentException("Evidence directory is not empty. Preserve or move the previous run; do not mix runs.");
            Rows.Clear();
            _directory=full;
        }

        internal static void Capture(string label,int step,PackageSceneAudit audit)
        {
            if(_directory==null) return;
            if(audit==null) throw new ArgumentNullException(nameof(audit));
            RequireCapacity();
            string image="pose-"+Rows.Count.ToString("D5",CultureInfo.InvariantCulture)+".png";
            var row=new Row {
                Label=label,Step=step,Degrees=step*45,Image=image,
                Status="CAPTURED_NOT_VISUALLY_REVIEWED",
                Meshes=audit.Meshes.Count,
                Vertices=audit.Meshes.Sum(m=>m.WorldPositions.Count),
                Triangles=audit.Meshes.Sum(m=>m.TriangleIndices.Count/3),
                SelectableMeshes=audit.Meshes.Count(m=>m.Pickable),
                Terminals=audit.TerminalCentres.Keys.OrderBy(t=>t,StringComparer.Ordinal).ToArray(),
                SelectionTokens=audit.Meshes.Select(m=>m.SelectionToken).Where(t=>!string.IsNullOrEmpty(t))
                    .Distinct(StringComparer.Ordinal).OrderBy(t=>t,StringComparer.Ordinal).ToArray()
            };
            try
            {
                var checks=PackagePoseChecks.Current(label,step);
                if(checks==null||checks.Checked==0)
                    throw new InvalidOperationException("An image without its own authored pose assertions cannot be recorded as checked evidence.");
                Render(audit,Path.Combine(_directory,image));
                AttachChecks(row);
                if(row.FailedAssertions>0) row.Status="CAPTURED_WITH_CONTRACT_FAILURES_NOT_REVIEWED";
                Rows.Add(row);
            }
            catch(Exception error)
            {
                row.Status="CAPTURE_FAILED";
                row.Error=error.GetType().Name+": "+error.Message;
                row.Image=null;
                AttachChecks(row);
                Rows.Add(row);
                throw;
            }
        }

        internal static void Failure(string label,int step,Exception error)
        {
            if(_directory==null) return;
            if(Rows.Count>0)
            {
                var last=Rows[Rows.Count-1];
                if(last.Label==label&&last.Step==step&&last.Status=="CAPTURE_FAILED") return;
            }
            RequireCapacity();
            var row=new Row {Label=label,Step=step,Degrees=step>=0?(int?)(step*45):null,Status="CONTRACT_OR_RENDER_FAILED",
                Error=error.GetType().Name+": "+error.Message,Terminals=Array.Empty<string>()};
            if(step>=0) AttachChecks(row);
            Rows.Add(row);
        }

        private static void AttachChecks(Row row)
        {
            var checks=PackagePoseChecks.Current(row.Label,row.Step);
            row.CheckedAssertions=checks?.Checked;
            row.FailedAssertions=checks?.Failed;
            row.AssertionFailures=checks?.Failures.ToArray()??Array.Empty<string>();
            row.AutomatedPoseStatus=checks==null||checks.Checked==0?"NOT_EVALUATED":
                checks.Failed>0?"ASSERTIONS_FAILED":"AUTHORED_ASSERTIONS_PASSED_NOT_VISUAL_ACCEPTANCE";
        }

        internal static void Complete()
        {
            if(_directory==null) return;
            try
            {
                var report=new {
                    schemaVersion=1,
                    createdUtc=DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture),
                    verdict="EVIDENCE_ONLY_ACCEPTANCE_NOT_ESTABLISHED",
                    manualVisualAcceptance="NOT PERFORMED",
                    mouseKeyboardWorkflowAcceptance="NOT PERFORMED",
                    renderer="Production WPF package meshes, isolated from bench scenery",
                    imageWidth=Width,imageHeight=Height,
                    captured=Rows.Count(r=>r.Status=="CAPTURED_NOT_VISUALLY_REVIEWED"),
                    failures=Rows.Count(r=>r.Status!="CAPTURED_NOT_VISUALLY_REVIEWED"),
                    rows=Rows.ToArray()
                };
                File.WriteAllText(Path.Combine(_directory,"inventory.json"),
                    JsonSerializer.Serialize(report,new JsonSerializerOptions {WriteIndented=true}),Encoding.UTF8);
                File.WriteAllText(Path.Combine(_directory,"index.html"),Gallery(),Encoding.UTF8);
            }
            finally { _directory=null; Rows.Clear(); }
        }

        private static void RequireCapacity()
        {
            if(Rows.Count>=MaximumRows)
                throw new InvalidOperationException("Package evidence exceeds its explicit bounded row count; no entries were silently dropped.");
        }

        private static void Render(PackageSceneAudit audit,string path)
        {
            var bounds=audit.Bounds;
            if(bounds.IsEmpty||bounds.SizeX<=0||bounds.SizeY<=0||bounds.SizeZ<=0)
                throw new ArgumentException("Cannot capture an empty or flat package exterior.");
            double diagonal=Math.Sqrt(bounds.SizeX*bounds.SizeX+bounds.SizeY*bounds.SizeY+bounds.SizeZ*bounds.SizeZ);
            if(!double.IsFinite(diagonal)||diagonal<=0||diagonal>2)
                throw new ArgumentException("Finite bounded package geometry is required for evidence camera fitting.");
            var centre=new Point3D(bounds.X+bounds.SizeX*.5,bounds.Y+bounds.SizeY*.5,bounds.Z+bounds.SizeZ*.5);
            var direction=new Vector3D(.85,-1.1,.85);
            direction.Normalize();
            double distance=diagonal*2.3;
            var cameraPosition=centre+direction*distance;
            var camera=new PerspectiveCamera(cameraPosition,centre-cameraPosition,new Vector3D(0,0,1),38) {
                NearPlaneDistance=Math.Max(.00001,diagonal/1000),FarPlaneDistance=distance*20
            };
            var scene=new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(104,109,121)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(235,235,235),new Vector3D(-.5,.7,-1)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(120,139,165),new Vector3D(.4,-.3,-.5)));
            scene.Children.Add(audit.Scene);
            var viewport=new Viewport3D {Camera=camera,ClipToBounds=true};
            viewport.Children.Add(new ModelVisual3D {Content=scene});
            var surface=new Border {Width=Width,Height=Height,Background=new SolidColorBrush(Color.FromRgb(23,30,40)),Child=viewport};
            try
            {
                surface.Measure(new Size(Width,Height));
                surface.Arrange(new Rect(0,0,Width,Height));
                surface.UpdateLayout();
                var target=new RenderTargetBitmap(Width,Height,96,96,PixelFormats.Pbgra32);
                target.Render(surface);
                RequireVisibleContent(target);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(target));
                // Never overwrite an existing pose from another run.
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)) encoder.Save(output);
            }
            finally
            {
                surface.Child=null;
                viewport.Children.Clear();
            }
        }

        private static void RequireVisibleContent(RenderTargetBitmap bitmap)
        {
            int stride=checked(bitmap.PixelWidth*4);
            var pixels=new byte[checked(stride*bitmap.PixelHeight)];
            bitmap.CopyPixels(pixels,stride,0);
            int changed=0;
            // Border background is opaque RGB 23,30,40. A failed headless
            // Viewport3D capture can otherwise produce a valid all-background
            // PNG, which is not evidence that a component was rendered.
            for(int index=0;index<pixels.Length;index+=4)
            {
                int difference=Math.Abs(pixels[index]-40)+Math.Abs(pixels[index+1]-30)
                    +Math.Abs(pixels[index+2]-23);
                if(pixels[index+3]>0&&difference>12) changed++;
            }
            if(changed<16)
                throw new InvalidOperationException("WPF capture contains no discernible package pixels; blank headless output is not visual evidence.");
        }

        private static string Gallery()
        {
            string Encode(string value)=>WebUtility.HtmlEncode(value??"");
            var html=new StringBuilder("<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>Package heading evidence — not accepted</title>");
            html.Append("<style>body{font:15px system-ui;background:#101720;color:#dce6ef;margin:24px}h1{font-size:25px}aside{border:1px solid #cd9c39;padding:16px;background:#282318;line-height:1.6}input{padding:12px;margin:20px 0;width:min(90%,600px);background:#1d2937;color:white;border:1px solid #60758c}main{display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:16px}article{padding:12px;border:1px solid #344759;border-radius:8px;background:#19232f}img{width:100%;aspect-ratio:4/3;object-fit:contain}h2{font-size:15px;overflow-wrap:anywhere}small{color:#a9bed0}.failure{border-color:#b85151}pre{white-space:pre-wrap;overflow-wrap:anywhere}a{color:#99ccff}</style>");
            html.Append("<h1>Actual package geometry · eight headings</h1><aside><strong>Evidence only — acceptance NOT established.</strong><br>These are production WPF meshes at the requested heading, not AI artwork. A captured image has not been visually approved. Check exterior appearance, pins, polarity, labels, carrier separation and all eight headings. Automated mesh checks do not certify mouse selection, electrical behaviour or stability. The full automated result remains in package-contract-results.json.</aside><p><a href=\"inventory.json\">Raw evidence inventory</a></p><label>Filter component or heading<br><input id=\"filter\" placeholder=\"e.g. diode, carrier, 45°\" autocomplete=\"off\"></label><p id=\"count\"></p><main>");
            foreach(var row in Rows)
            {
                string title=row.Label+" · "+(row.Degrees.HasValue?row.Degrees.Value.ToString(CultureInfo.InvariantCulture)+"°":"not rendered");
                html.Append("<article class=\"").Append(row.Error==null&&!(row.FailedAssertions>0)?"pose":"pose failure").Append("\" data-search=\"")
                    .Append(Encode(title.ToLowerInvariant())).Append("\"><h2>").Append(Encode(title)).Append("</h2>");
                if(row.Image!=null)
                    html.Append("<a href=\"").Append(Encode(row.Image)).Append("\"><img loading=\"lazy\" src=\"")
                        .Append(Encode(row.Image)).Append("\" alt=\"").Append(Encode(title)).Append(" exterior geometry\"></a>");
                html.Append("<small>").Append(Encode(row.Status)).Append("</small><p>")
                    .Append(row.Meshes).Append(" meshes · ").Append(row.Triangles).Append(" triangles · ")
                    .Append(row.SelectableMeshes).Append(" selectable meshes</p><small>Terminals: ")
                    .Append(Encode(string.Join(", ",row.Terminals??Array.Empty<string>()))).Append("</small>");
                html.Append("<p>").Append(Encode(row.AutomatedPoseStatus)).Append(" · ")
                    .Append(row.CheckedAssertions?.ToString(CultureInfo.InvariantCulture)??"unknown")
                    .Append(" assertions · ").Append(row.FailedAssertions?.ToString(CultureInfo.InvariantCulture)??"unknown")
                    .Append(" failed</p>");
                foreach(string failure in row.AssertionFailures??Array.Empty<string>())
                    html.Append("<pre>").Append(Encode(failure)).Append("</pre>");
                if(row.Error!=null) html.Append("<pre>").Append(Encode(row.Error)).Append("</pre>");
                html.Append("</article>");
            }
            html.Append("</main><script>const cards=[...document.querySelectorAll('article')];const filter=document.getElementById('filter');function update(){const q=filter.value.toLocaleLowerCase().trim();let n=0;for(const card of cards){card.hidden=!card.dataset.search.includes(q);if(!card.hidden)n++;}document.getElementById('count').textContent=n+' / '+cards.length+' evidence rows; none manually approved';}filter.addEventListener('input',update);update();</script></html>");
            return html.ToString();
        }
    }
}
