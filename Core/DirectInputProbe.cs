using System.Text;
using SharpDX;
using SharpDX.DirectInput;

namespace GameSirStickFix.Core;

/// <summary>
/// Reads the DirectInput path (the one NieR Automata uses) and reports the
/// live value range of each axis on each enumerated gamepad.
/// </summary>
public static class DirectInputProbe
{
    static readonly System.Reflection.MethodInfo? GetDeviceStateMethod = typeof(SharpDX.DirectInput.Device)
        .GetMethod("GetDeviceState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    public static void Run(int seconds)
    {
        Console.OutputEncoding = Encoding.UTF8;

        var di = new DirectInput();
        var instances = di.GetDevices(DeviceType.Gamepad, DeviceEnumerationFlags.AttachedOnly);
        if (instances.Count == 0)
            instances = di.GetDevices(DeviceType.Joystick, DeviceEnumerationFlags.AttachedOnly);

        Console.WriteLine($"DirectInput gamepads: {instances.Count}");

        var devs = new List<(Joystick Dev, string Name)>();
        foreach (var inst in instances)
        {
            var dev = new Joystick(di, inst.InstanceGuid);
            devs.Add((dev, inst.InstanceName));
            Console.WriteLine($"[{inst.InstanceName}] guid={inst.InstanceGuid}");
            foreach (var obj in dev.GetObjects(DeviceObjectTypeFlags.Axis))
            {
                var p = dev.GetObjectPropertiesById(obj.ObjectId);
                Console.WriteLine($"   {obj.Name,-12} logical=[{p.LogicalRange.Minimum}..{p.LogicalRange.Maximum}]");
            }
        }
        Console.WriteLine();

        if (devs.Count == 0) { Console.WriteLine("None."); return; }

        Console.WriteLine($"Sampling {seconds}s - push the RIGHT STICK fully right.");
        Console.WriteLine();

        var mins = new Dictionary<string, int>();
        var maxs = new Dictionary<string, int>();
        var sw = System.Diagnostics.Stopwatch.StartNew();

        while (sw.Elapsed.TotalSeconds < seconds)
        {
            foreach (var (dev, name) in devs)
            {
                var st = new JoystickState();
                try
                {
                    dev.Poll();
                    dev.Acquire();
                    int sz = System.Runtime.InteropServices.Marshal.SizeOf<JoystickState>();
                    IntPtr buf = System.Runtime.InteropServices.Marshal.AllocHGlobal(sz);
                    try
                    {
                        GetDeviceStateMethod?.Invoke(dev, new object[] { sz, buf });
                        st = System.Runtime.InteropServices.Marshal.PtrToStructure<JoystickState>(buf);
                    }
                    finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buf); }
                }
                catch { continue; }

                foreach (var obj in dev.GetObjects(DeviceObjectTypeFlags.Axis))
                {
                    int v = obj.Offset switch
                    {
                        0 => st.X, 4 => st.Y, 8 => st.Z,
                        12 => st.RotationZ, 16 => st.RotationX, 20 => st.RotationY,
                        24 => st.Sliders.Length > 0 ? st.Sliders[0] : 0,
                        _ => 0
                    };
                    string key = $"{name} :: {obj.Name}";
                    if (!mins.ContainsKey(key)) { mins[key] = v; maxs[key] = v; }
                    else
                    {
                        if (v < mins[key]) mins[key] = v;
                        if (v > maxs[key]) maxs[key] = v;
                    }
                }
            }
            Thread.Sleep(8);
        }

        Console.WriteLine("=== Live DirectInput ranges (what the game reads) ===");
        foreach (var k in mins.Keys)
            Console.WriteLine($"{k,-52} min={mins[k],7} max={maxs[k],7} span={maxs[k] - mins[k],7}");
    }

    /// <summary>
    /// Positions of the physical and the virtual gamepad inside the DirectInput
    /// enumeration. Chrome builds its gamepad list from the same enumeration,
    /// so the positions match the browser's indices.
    /// </summary>
    public static (int Physical, int Virtual) FindPadIndices()
    {
        try
        {
            var di = new DirectInput();
            var instances = di.GetDevices(DeviceType.Gamepad, DeviceEnumerationFlags.AttachedOnly);
            if (instances.Count == 0)
                instances = di.GetDevices(DeviceType.Joystick, DeviceEnumerationFlags.AttachedOnly);

            int physical = -1, virt = -1, index = 0;
            foreach (var inst in instances)
            {
                // ViG emulates the Xbox 360 controller with this well-known GUID.
                if (inst.InstanceGuid.ToString().StartsWith("6e4a8750", StringComparison.OrdinalIgnoreCase))
                    virt = index;
                else if (physical < 0)
                    physical = index;
                index++;
            }
            return (physical, virt);
        }
        catch { return (-1, -1); }
    }

    /// <summary>Index of the ViGEm virtual gamepad (kept for compatibility).</summary>
    public static int FindVirtualPadIndex() => FindPadIndices().Virtual;
}
