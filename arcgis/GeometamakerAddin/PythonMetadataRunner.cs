using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GeometamakerAddin
{
    internal class MetadataOutputRequest
    {
        [JsonPropertyName("path")]
        public string Path { get; set; }

        [JsonPropertyName("lineage")]
        public string Lineage { get; set; }
    }

    internal class MetadataRunPayload
    {
        [JsonPropertyName("tool_path")]
        public string ToolPath { get; set; }

        [JsonPropertyName("user")]
        public string User { get; set; }

        [JsonPropertyName("timestamp")]
        public string Timestamp { get; set; }

        [JsonPropertyName("outputs")]
        public List<MetadataOutputRequest> Outputs { get; set; } = new List<MetadataOutputRequest>();
    }

    /// <summary>
    /// Invokes ArcGIS Pro's bundled Python (arcgispro-py3) to run
    /// Scripts/create_metadata.py, which calls geometamaker directly. We
    /// shell out rather than reimplementing YAML writing in C# because
    /// geometamaker's CLI does not support setting the lineage field - only
    /// the Python API does.
    /// </summary>
    internal static class PythonMetadataRunner
    {
        public static async Task RunAsync(GPRunInfo run, List<MetadataOutputRequest> outputs)
        {
            if (outputs.Count == 0)
                return;

            string pythonExe;
            try
            {
                pythonExe = FindPythonExe();
            }
            catch (Exception ex)
            {
                AddinLogger.Error("Could not locate ArcGIS Pro's Python (arcgispro-py3)", ex);
                return;
            }

            string scriptPath = Path.Combine(
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "",
                "Scripts", "create_metadata.py");
            if (!File.Exists(scriptPath))
            {
                AddinLogger.Error($"create_metadata.py not found at expected path: {scriptPath}");
                return;
            }

            var payload = new MetadataRunPayload
            {
                ToolPath = run.ToolPath,
                User = run.UserName,
                Timestamp = run.Timestamp.ToString("O"),
                Outputs = outputs,
            };

            string tempJsonPath = Path.Combine(Path.GetTempPath(), $"geometamaker_gp_{Guid.NewGuid():N}.json");
            try
            {
                await File.WriteAllTextAsync(tempJsonPath, JsonSerializer.Serialize(payload));

                var psi = new ProcessStartInfo
                {
                    FileName = pythonExe,
                    Arguments = $"\"{scriptPath}\" \"{tempJsonPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using var process = new Process { StartInfo = psi };
                process.Start();
                string stdout = await process.StandardOutput.ReadToEndAsync();
                string stderr = await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();

                if (process.ExitCode != 0)
                {
                    AddinLogger.Error(
                        $"create_metadata.py exited with code {process.ExitCode} for tool '{run.ToolPath}'. " +
                        $"stderr: {stderr}");
                }
                else
                {
                    AddinLogger.Info($"create_metadata.py completed for tool '{run.ToolPath}'. Result: {stdout.Trim()}");
                }
            }
            catch (Exception ex)
            {
                AddinLogger.Error($"Failed to run create_metadata.py for tool '{run.ToolPath}'", ex);
            }
            finally
            {
                try { File.Delete(tempJsonPath); } catch { /* best effort */ }
            }
        }

        /// <summary>
        /// Locates arcgispro-py3's python.exe. Prefers the registry value
        /// ArcGIS Pro itself maintains for its conda root; falls back to the
        /// well-known path relative to the running ArcGISPro.exe.
        /// </summary>
        internal static string FindPythonExe()
        {
            string condaRoot = null;
            try
            {
                condaRoot = Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\ESRI\ArcGISPro", "PythonCondaRoot", null) as string;
            }
            catch
            {
                // fall through to the path-derived fallback below
            }

            if (!string.IsNullOrEmpty(condaRoot))
            {
                string candidate = Path.Combine(condaRoot, "envs", "arcgispro-py3", "python.exe");
                if (File.Exists(candidate))
                    return candidate;
            }

            string proExePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(proExePath))
            {
                // proExePath is typically "<install>\bin\ArcGISPro.exe"
                string binDir = Path.GetDirectoryName(proExePath);
                if (binDir != null)
                {
                    string candidate = Path.Combine(binDir, "Python", "envs", "arcgispro-py3", "python.exe");
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            throw new FileNotFoundException(
                "Could not find arcgispro-py3's python.exe via the registry or the running " +
                "ArcGISPro.exe location.");
        }
    }
}
