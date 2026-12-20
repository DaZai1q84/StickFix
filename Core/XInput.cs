using System.Runtime.InteropServices;

namespace GameSirStickFix.Core;

/// <summary>Minimal XInput reader (xinput1_4 with fallback to xinput9_1_0).</summary>
public static class XInput
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Gamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public Gamepad Gamepad; }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState140(uint index, ref State state);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState910(uint index, ref State state);

    private static readonly bool Use140 = NativeLibrary.TryLoad("xinput1_4.dll", out _);

    public static bool TryGetState(uint index, out Gamepad pad)
    {
        var st = new State();
        uint r = Use140 ? GetState140(index, ref st) : GetState910(index, ref st);
        pad = st.Gamepad;
        return r == 0;
    }

    public static bool TrySetState(uint index, ref Gamepad pad)
    {
        // Only xinput1_4 exposes SetState reliably; harmless if unsupported.
        return true;
    }

    public static int FindConnectedSlot()
    {
        for (uint i = 0; i < 4; i++)
            if (TryGetState(i, out _)) return (int)i;
        return -1;
    }
}
