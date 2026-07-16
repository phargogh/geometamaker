using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GeometamakerAddin
{
    /// <summary>
    /// Builds the human-readable lineage statement written into each
    /// generated geometamaker YAML file, and parses ArcGIS's multivalue
    /// parameter string encoding.
    /// </summary>
    internal static class LineageBuilder
    {
        /// <summary>
        /// Splits an ArcGIS "multivalue" parameter string into its individual
        /// values. Multivalue parameters are semicolon-separated; any value
        /// containing a space or semicolon is wrapped in single quotes, e.g.
        /// <c>"'C:\my data\fc1.shp';C:\fc2.shp"</c>.
        /// </summary>
        public static IEnumerable<string> SplitMultivalue(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                yield break;

            var current = new StringBuilder();
            bool inQuotes = false;
            foreach (char c in raw)
            {
                if (c == '\'')
                {
                    inQuotes = !inQuotes;
                    continue;
                }
                if (c == ';' && !inQuotes)
                {
                    if (current.Length > 0)
                    {
                        yield return current.ToString().Trim();
                        current.Clear();
                    }
                    continue;
                }
                current.Append(c);
            }
            if (current.Length > 0)
                yield return current.ToString().Trim();
        }

        /// <summary>
        /// Builds a lineage statement for one output of a completed
        /// geoprocessing run, naming the tool, the user, the timestamp, all
        /// input parameter values, and the names of any sibling outputs.
        /// </summary>
        public static string BuildLineage(GPRunInfo run, GPParameterInfo output)
        {
            var sb = new StringBuilder();
            sb.Append("Created by ArcGIS Pro geoprocessing tool '")
              .Append(run.ToolPath)
              .Append("', run by ")
              .Append(run.UserName)
              .Append(" on ")
              .Append(run.Timestamp.ToString("yyyy-MM-dd HH:mm"))
              .Append(" local time.");

            var inputs = run.Inputs
                .Where(p => !string.IsNullOrWhiteSpace(p.Value))
                .Select(p => $"{p.Name}='{p.Value}'")
                .ToList();
            sb.Append(" Inputs: ");
            sb.Append(inputs.Count > 0 ? string.Join("; ", inputs) : "none");
            sb.Append('.');

            var otherOutputs = run.Outputs
                .Where(p => p != output && !string.IsNullOrWhiteSpace(p.Value))
                .Select(p => p.Name)
                .ToList();
            sb.Append(" Other outputs from this run: ");
            sb.Append(otherOutputs.Count > 0 ? string.Join(", ", otherOutputs) : "none");
            sb.Append('.');

            return sb.ToString();
        }
    }
}
