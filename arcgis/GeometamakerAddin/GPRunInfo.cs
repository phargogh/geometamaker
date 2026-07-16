using System;
using System.Collections.Generic;

namespace GeometamakerAddin
{
    /// <summary>
    /// One parameter (input or output) of a completed geoprocessing tool run,
    /// as read off <c>IGPResult.Parameters</c>.
    /// </summary>
    internal class GPParameterInfo
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Value { get; set; }
        public bool IsInput { get; set; }
    }

    /// <summary>
    /// Everything about a completed geoprocessing tool run that is needed to
    /// build a lineage statement and locate its outputs.
    /// </summary>
    internal class GPRunInfo
    {
        public string HistoryId { get; set; }
        public string ToolPath { get; set; }
        public string UserName { get; set; }
        public DateTime Timestamp { get; set; }
        public List<GPParameterInfo> Parameters { get; set; } = new List<GPParameterInfo>();

        public IEnumerable<GPParameterInfo> Inputs
        {
            get
            {
                foreach (var p in Parameters)
                {
                    if (p.IsInput)
                        yield return p;
                }
            }
        }

        public IEnumerable<GPParameterInfo> Outputs
        {
            get
            {
                foreach (var p in Parameters)
                {
                    if (!p.IsInput)
                        yield return p;
                }
            }
        }
    }
}
