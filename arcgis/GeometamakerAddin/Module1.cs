using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ArcGIS.Desktop.Core;
using ArcGIS.Desktop.Core.Events;
using ArcGIS.Desktop.Core.Geoprocessing;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Contracts;

namespace GeometamakerAddin
{
    /// <summary>
    /// Add-in module. Owns the per-project "enabled" flag and orchestrates
    /// turning completed geoprocessing runs into geometamaker YAML files.
    ///
    /// Two independent hooks feed the same pipeline:
    ///   1. GPExecuteToolEvent - Esri's documented mechanism for observing
    ///      GP tool execution. It is unclear from Esri's own docs whether
    ///      this fires for tools run interactively (Geoprocessing pane /
    ///      ModelBuilder / Python window) or only for tools an add-in itself
    ///      executes via Geoprocessing.ExecuteToolAsync - see ../README.md.
    ///   2. ProjectItemsChangedEvent - used as a "something changed, go
    ///      re-scan GP history" trigger, as a fallback in case (1) misses
    ///      interactively-run tools. Both paths de-duplicate on the GP
    ///      history item ID so a run is never processed twice.
    /// </summary>
    internal class Module1 : Module
    {
        private static Module1 _this;
        public static Module1 Current => _this ??= (Module1)FrameworkApplication.FindModule("GeometamakerAddin_Module");

        private const string EnabledSettingKey = "GeometamakerAddin.IsEnabledForProject";

        private readonly HashSet<string> _processedHistoryIds = new HashSet<string>();

        public bool IsEnabledForProject { get; set; }

        protected override bool Initialize()
        {
            GPExecuteToolEvent.Subscribe(OnGPExecuteToolEvent);
            ProjectItemsChangedEvent.Subscribe(OnProjectItemsChanged);
            return base.Initialize();
        }

        protected override void Uninitialize()
        {
            GPExecuteToolEvent.Unsubscribe(OnGPExecuteToolEvent);
            ProjectItemsChangedEvent.Unsubscribe(OnProjectItemsChanged);
            base.Uninitialize();
        }

        protected override Task OnReadSettingsAsync(ModuleSettingsReader settings)
        {
            try
            {
                var value = settings?.Get(EnabledSettingKey);
                IsEnabledForProject = value is bool b && b;
            }
            catch
            {
                IsEnabledForProject = false;
            }
            return Task.CompletedTask;
        }

        protected override Task OnWriteSettingsAsync(ModuleSettingsWriter settings)
        {
            settings.Add(EnabledSettingKey, IsEnabledForProject);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Primary hook: fires (per Esri's docs) when a geoprocessing tool
        /// finishes executing.
        /// </summary>
        private void OnGPExecuteToolEvent(GPExecuteToolEventArgs args)
        {
            if (!IsEnabledForProject || args.IsStarting)
                return;

            if (string.IsNullOrEmpty(args.ID) || !_processedHistoryIds.Add(args.ID))
                return;

            var run = BuildRunInfo(args.ID, args.Path, args.GPResult, DateTime.Now);
            _ = HandleCompletedRunAsync(run);
        }

        /// <summary>
        /// Fallback hook: whenever any project item changes, re-scan the GP
        /// history container for entries we haven't processed yet. This
        /// catches tool runs that GPExecuteToolEvent might not report (e.g.
        /// tools run interactively rather than by an add-in).
        /// </summary>
        private void OnProjectItemsChanged(ProjectItemsChangedEventArgs args)
        {
            if (!IsEnabledForProject || Project.Current == null)
                return;

            // NOTE: the exact enumeration member on the item container
            // (GetItems() here) is unconfirmed against the installed SDK
            // version - it may instead implement IEnumerable<Item> directly.
            // Verify/adjust against ArcGIS.Desktop.Core.ItemContainer in
            // Visual Studio's IntelliSense/Object Browser if this fails to
            // compile.
            IEnumerable<IGPHistoryItem> historyItems;
            try
            {
                historyItems = Project.Current
                    .GetProjectItemContainer(Geoprocessing.HistoryContainerKey)?
                    .GetItems()
                    .OfType<IGPHistoryItem>();
            }
            catch (Exception ex)
            {
                AddinLogger.Error("Failed to read GP history container", ex);
                return;
            }

            if (historyItems == null)
                return;

            foreach (var hitem in historyItems)
            {
                string id = (hitem as Item)?.ID;
                if (string.IsNullOrEmpty(id) || !_processedHistoryIds.Add(id))
                    continue;

                var run = BuildRunInfo(id, hitem.ToolPath, hitem.GPResult, hitem.TimeStamp);
                _ = HandleCompletedRunAsync(run);
            }
        }

        private GPRunInfo BuildRunInfo(string historyId, string toolPath, IGPResult result, DateTime timestamp)
        {
            var run = new GPRunInfo
            {
                HistoryId = historyId,
                ToolPath = toolPath,
                UserName = Environment.UserName,
                Timestamp = timestamp,
            };

            if (result?.Parameters == null)
                return run;

            // NOTE: IGPResult.Parameters is documented as a list of
            // (name, datatype, value, isInput) tuples. If the installed SDK
            // version names these tuple elements differently, update the
            // property access below to match - this is a compile-time
            // mismatch you'll see immediately in Visual Studio.
            foreach (var p in result.Parameters)
            {
                run.Parameters.Add(new GPParameterInfo
                {
                    Name = p.Name,
                    DataType = p.DataType,
                    Value = p.Value?.ToString(),
                    IsInput = p.IsInput,
                });
            }
            return run;
        }

        private async Task HandleCompletedRunAsync(GPRunInfo run)
        {
            try
            {
                var requests = new List<MetadataOutputRequest>();
                foreach (var output in run.Outputs)
                {
                    foreach (var path in LineageBuilder.SplitMultivalue(output.Value))
                    {
                        requests.Add(new MetadataOutputRequest
                        {
                            Path = path,
                            Lineage = LineageBuilder.BuildLineage(run, output),
                        });
                    }
                }

                if (requests.Count == 0)
                {
                    AddinLogger.Info($"Tool '{run.ToolPath}' completed with no output paths to describe.");
                    return;
                }

                await PythonMetadataRunner.RunAsync(run, requests);
            }
            catch (Exception ex)
            {
                AddinLogger.Error($"Failed to handle completed run of tool '{run.ToolPath}'", ex);
            }
        }
    }
}
