// R120.VERSION — YAML versioning + git diff clean for HTML report
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Automation
{
    public static class TestSequenceYamlVersioning
    {
        public static string VersionedHeader(string yaml, string version = "v1")
        {
            return $"# version: {version}  generated: {DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}\n" + yaml;
        }

        public static string GitDiff(string oldYaml, string newYaml)
        {
            var a = oldYaml.Split('\n');
            var b = newYaml.Split('\n');
            var sb = new StringBuilder();
            sb.AppendLine("diff --git a/sequence.yaml b/sequence.yaml");
            int max = Math.Max(a.Length, b.Length);
            for (int i = 0; i < max; i++)
            {
                string la = i < a.Length ? a[i] : null;
                string lb = i < b.Length ? b[i] : null;
                if (la == lb) sb.AppendLine(" " + la);
                else
                {
                    if (la != null) sb.AppendLine("-" + la);
                    if (lb != null) sb.AppendLine("+" + lb);
                }
            }
            return sb.ToString();
        }

        public static string HtmlReportWithDiff(SequenceReport rep, string oldYaml, string newYaml)
        {
            string html = HtmlReport.FromRun(rep);
            string diff = GitDiff(oldYaml, newYaml);
            return html.Replace("</body>", $"<pre class='diff'>{System.Net.WebUtility.HtmlEncode(diff)}</pre></body>");
        }

        public static void SaveVersioned(string path, string yaml, string version)
        {
            File.WriteAllText(path, VersionedHeader(yaml, version), Encoding.UTF8);
        }
    }
}
