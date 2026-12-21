using System.Runtime.InteropServices;

namespace GameSirStickFix.Core;

/// <summary>
/// Minimal XInput reader/writer (xinput1_4 with fallback to xinput9_1_0).
/// Also used to push rumble back to the physical controller.
/// </summary>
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

    /// <summary>State as written back to the device - carries the two motors.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GamepadOut
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
        public ushort LeftMotorSpeed;   // heavy / low frequency
        public ushort RightMotorSpeed;  // light / high frequency
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public Gamepad Gamepad; }

    [StructLayout(LayoutKind.Sequential)]
    private struct StateOut { public uint Packet; public GamepadOut Gamepad; }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState140(uint index, ref State state);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState910(uint index, ref State state);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
    private static extern uint SetState140(uint index, ref StateOut state);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState")]
    private static extern uint SetState910(uint index, ref StateOut state);

    [DllImport("xinput1_3.dll", EntryPoint = "XInputSetState")]
    private static extern uint SetState130(uint index, ref StateOut state);

    private static readonly bool Use140 = NativeLibrary.TryLoad("xinput1_4.dll", out _);

    public static bool TryGetState(uint index, out Gamepad pad)
    {
        var st = new State();
        uint r = Use140 ? GetState140(index, ref st) : GetState910(index, ref st);
        pad = st.Gamepad;
        return r == 0;
    }

    // The driver compares dwPacketNumber with the previous one and ignores
    // the state when it does not advance, so it must strictly increase.
    private static uint _packetCounter = 1;

    private static uint NextPacket() => _packetCounter++;

    /// <summary>Pushes rumble (0-255 per motor) to a physical controller.</summary>
    public static bool TrySetState(uint index, ref Gamepad pad, byte leftMotor, byte rightMotor)
    {
        var st = new StateOut
        {
            Packet = NextPacket(),
            Gamepad = new GamepadOut
            {
                Buttons = pad.Buttons,
                LeftTrigger = pad.LeftTrigger,
                RightTrigger = pad.RightTrigger,
                ThumbLX = pad.ThumbLX,
                ThumbLY = pad.ThumbLY,
                ThumbRX = pad.ThumbRX,
                ThumbRY = pad.ThumbRY,
                LeftMotorSpeed = leftMotor,
                RightMotorSpeed = rightMotor,
            }
        };
        uint r = Use140 ? SetState140(index, ref st) : SetState910(index, ref st);
        if (r == 0) return true;

        // Some drivers only honour the rumble through a different XInput
        // generation, so try the alternatives before giving up.
        st.Packet = NextPacket();
        if (SetState910(index, ref st) == 0) return true;
        st.Packet = NextPacket();
        if (SetState130(index, ref st) == 0) return true;
        return false;
    }

    public static int FindConnectedSlot()
    {
        for (uint i = 0; i < 4; i++)
            if (TryGetState(i, out _)) return (int)i;
        return -1;
    }
}
