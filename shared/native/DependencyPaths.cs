using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class DependencyPaths
{
    public static string Find(string kind, string root, string configured)
    {
        var start = new ProcessStartInfo {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                                    @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" +
                        Path.Combine(root, "runtime", "Resolve-Dependency.ps1") + "\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.EnvironmentVariables["TRACKER_DEPENDENCY_REQUEST"] =
            new JavaScriptSerializer().Serialize(
                new { kind = kind, root = root, configured = configured });
        using (var process = Process.Start(start))
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(20000))
            {
                process.Kill();
                throw new Exception(
                    "Dependency detection timed out. Retry after checking your installation.");
            }
            if (process.ExitCode != 0)
                throw new Exception("Could not check installed dependencies: " +
                                    error.Result.Trim());
            return output.Result.Trim();
        }
    }

    public static string Choose(IWin32Window owner, string kind, string root, string configured)
    {
        string detected = Find(kind, root, configured);
        if (File.Exists(detected))
            return detected;

        string title = kind == "python" ? "Select 64-bit Python 3.13 (python.exe)"
                       : kind == "ttyd" ? "Select the installed TTYD APWorld"
                                        : "Select the installed Archipelago launcher";
        string filter = kind == "python" ? "Python|python.exe;pythonw.exe"
                        : kind == "ttyd" ? "TTYD APWorld|*.apworld"
                                         : "Archipelago launcher|ArchipelagoLauncher.exe";
        using (var picker =
                   new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true })
        {
            while (picker.ShowDialog(owner) == DialogResult.OK)
            {
                detected = Find(kind, root, picker.FileName);
                if (File.Exists(detected))
                    return detected;
                MessageBox.Show(owner,
                                "That file does not meet the tracker's requirements. Please " +
                                "choose another installation.",
                                title);
            }
        }
        throw new OperationCanceledException("Dependency selection cancelled.");
    }
}
