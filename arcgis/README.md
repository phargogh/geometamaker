# geometamaker for ArcGIS Pro

An ArcGIS Pro Add-In that automatically writes a
[geometamaker](../README.md) YAML metadata sidecar file for every file-based
output of every geoprocessing tool run, once enabled for a project. Each
generated YAML's `lineage` field records which tool was run, by whom, when,
and with what inputs.

## How it works

- A ribbon toggle button ("geometamaker" tab > "Enable for Project") turns
  generation on/off for the *current project*. This setting is stored inside
  the `.aprx` itself (via the SDK's `Module.OnReadSettingsAsync` /
  `OnWriteSettingsAsync`), so it travels with the project and only takes
  effect for that project - **save the project after toggling** for the
  setting to persist.
- While enabled, the add-in listens for completed geoprocessing tool runs,
  extracts each output parameter, and for every output that is a standalone
  file (not stored inside a geodatabase - see [Limitations](#limitations)
  below), shells out to ArcGIS Pro's bundled Python to run
  [`Scripts/create_metadata.py`](GeometamakerAddin/Scripts/create_metadata.py),
  which calls `geometamaker.describe(path).set_lineage(...).write()`.
- The add-in never blocks or fails a geoprocessing run: all metadata
  generation happens asynchronously after the tool completes, and errors are
  written to `%LOCALAPPDATA%\Esri\ArcGISPro\geometamaker-addin.log` instead of
  surfacing in the UI.

## Prerequisites

1. **ArcGIS Pro 3.x** and the **ArcGIS Pro SDK for .NET** Visual Studio
   extension (installed from ArcGIS Pro's own installer, or via the VS
   Extension Manager).
2. **Visual Studio 2022+** with the ".NET desktop development" workload.
3. **geometamaker installed into ArcGIS Pro's Python environment.** The
   default `arcgispro-py3` environment is read-only in modern ArcGIS Pro, so
   clone it first:

   ```
   conda create --name arcgispro-py3-geometamaker --clone arcgispro-py3
   activate arcgispro-py3-geometamaker
   conda install -c conda-forge geometamaker
   ```

   Then, in ArcGIS Pro, switch the active Python environment to your clone
   (*Settings > Python > Manage Environments*). If you're developing against
   an unreleased version of this repo instead of the conda-forge package,
   `pip install -e ..` from that environment instead.

## Build and install

1. Open `GeometamakerAddin.sln` in Visual Studio.
2. If ArcGIS Pro is installed somewhere other than
   `C:\Program Files\ArcGIS\Pro\`, override it: right-click the project >
   Properties, or pass `/p:ProInstallDir="D:\ArcGIS\Pro\"` when building from
   the command line.
3. Build (Release). The ArcGIS Pro SDK's MSBuild targets produce a
   `GeometamakerAddin.esriaddinx` file and register it automatically with
   ArcGIS Pro.
4. Alternatively, double-click the built `.esriaddinx` file to install it via
   ArcGIS Pro's Add-In Manager, or share it with others to install the same
   way.
5. Launch ArcGIS Pro - you should see a "geometamaker" tab with an
   "Enable for Project" button.

## Using it

1. Open (or create) a project.
2. Click **Enable for Project**. Save the project (`Ctrl+S`) so the setting
   persists.
3. Run any geoprocessing tool with a file-based output (e.g. a Shapefile or
   GeoTIFF in a folder, not a feature class in a geodatabase). A
   `<output>.yml` file should appear alongside it, with a `lineage` field
   describing the tool, inputs, and when/by whom it was run.
4. Check `%LOCALAPPDATA%\Esri\ArcGISPro\geometamaker-addin.log` if a YAML
   doesn't appear when you expect one.

## Limitations

- **Geodatabase outputs are skipped.** `geometamaker.describe()`
  ([src/geometamaker/geometamaker.py](../src/geometamaker/geometamaker.py))
  requires its input to exist as a literal file on disk. A feature class or
  raster stored inside a File Geodatabase (the default output location for
  most GP tools) is not a standalone file, so it cannot be described today.
  `create_metadata.py` detects this via `arcpy.Describe(...).workspaceType`
  and skips these outputs, logging why. To get metadata generated, point
  tool outputs at a folder workspace, or export/copy geodatabase datasets to
  a file format afterward.
- **Event coverage for interactively-run tools is unverified.** ArcGIS Pro's
  SDK documents `ArcGIS.Desktop.Core.Events.GPExecuteToolEvent` as firing
  "when a Geoprocessing Tool is executed," but neither Esri's docs nor their
  community forum confirm whether this includes tools run interactively
  through the Geoprocessing pane, ModelBuilder, or the Python window, versus
  only tools executed programmatically (e.g. via `Geoprocessing.ExecuteToolAsync`).
  This add-in hooks that event *and* a fallback that re-scans the GP History
  pane's contents on every `ProjectItemsChangedEvent`, de-duplicated by
  history-item ID, specifically to cover this gap if it exists. **This has
  not been empirically verified in a real ArcGIS Pro session.** Please test
  by running a tool from the Geoprocessing pane (not via any add-in code)
  and confirming a `.yml` is produced; if it's only the fallback path firing
  (check the log for which one recorded each run), that's useful to know but
  not a problem - both paths produce identical results.
- Only the specific tool run's *own* outputs get a lineage statement about
  that run; this add-in does not attempt to build a full multi-step
  provenance chain across a series of tool runs.
- No custom ribbon icons are included; add `Images\*.png` and reference them
  from `Config.daml`'s `<button>` element if you'd like one, per the
  standard [Add-In Wizard convention](https://github.com/Esri/arcgis-pro-sdk/wiki/ProGuide-Build-your-first-add-in).

## Targeting an older ArcGIS Pro version

This project targets `net10.0-windows` (ArcGIS Pro 3.7+). For older Pro
versions, change `TargetFramework` in
[`GeometamakerAddin.csproj`](GeometamakerAddin/GeometamakerAddin.csproj) and
`desktopVersion` in
[`Config.daml`](GeometamakerAddin/Config.daml):

| ArcGIS Pro version | TargetFramework   |
|---------------------|-------------------|
| 3.0 - 3.2            | `net6.0-windows`  |
| 3.3 - 3.6            | `net8.0-windows`  |
| 3.7+                 | `net10.0-windows` |
