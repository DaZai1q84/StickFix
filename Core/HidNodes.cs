using System.Diagnostics;
using System.Text;

namespace GameSirStickFix.Core;

/// <summary>
/// Finds and toggles the physical controller's DirectInput-visible HID node
/// so a game can only see the corrected virtual gamepad.
/// </summary>
public static class HidNodes
{
    /// <summary>Instance ids of HID gamepad nodes (the DirectInput-visible path).</summary>
    public static List<string> ListGamepadHidNodes()
    {
        var result = new List<string>();
        try
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                Arguments = "-NoProfile -Command \"Get-CimInstance Win32_PnPEntity | " +
                             "Where-Object { $_.PNPDeviceID -like 'HID\\VID_*&IG_00*' } | " +
                             "ForEach-Object { $_.PNPDeviceID }\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
            };
            using var p = Process.Start(psi)!;
            string outText = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            foreach (var line in outText.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                var t = line.Trim();
                if (t.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase))
                    result.Add(t);
            }
        }
        catch { }
        return result;
    }

    public static bool SetDisabled(string instanceId, bool disabled)
    {
        string cmd = disabled ? "disable-device" : "enable-device";
        try
        {
            var psi = new ProcessStartInfo("pnputil.exe", $"/{cmd} \"{instanceId}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi)!;
            p.WaitForExit(15000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    public static bool IsAdmin()
    {
        try
        {
            var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            var p = new System.Security.Principal.WindowsPrincipal(id);
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    /// <summary>Relaunch this executable elevated, preserving arguments.</summary>
    public static void RelaunchElevated(string[] args)
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = string.Join(" ", args.Select(Quote)),
                WorkingDirectory = Environment.CurrentDirectory,
            };
            Process.Start(psi);
        }
        catch { }
    }

    static string Quote(string s) => s.Contains(' ') ? $"\"{s}\"" : s;
}
