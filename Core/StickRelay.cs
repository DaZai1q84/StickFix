namespace GameSirStickFix.Core;

/// <summary>Snapshot of one controller frame, physical (raw) vs virtual (scaled).</summary>
public readonly record struct StickFrame(
    short RawLX, short RawLY, short RawRX, short RawRY,
    short OutLX, short OutLY, short OutRX, short OutRY,
    ushort Buttons, byte LeftTrigger, byte RightTrigger);

/// <summary>
/// Bridges a physical controller to a virtual Xbox 360 pad, applying a
/// configurable multiplier to the right stick so a full push reaches the
/// same values a healthy controller would.
/// </summary>
public sealed class StickRelay : IDisposable
{
    private readonly ViGEm _vigem = new();
    private Thread? _loop;
    private volatile bool _running;

    public bool Running => _running;
    public int SourceSlot { get; private set; } = -1;
    public int VirtualSlot { get; private set; } = -1;

    public double Scale { get; set; } = 2.0;
    public double LeftScale { get; set; } = 1.0;

    /// <summary>Raised on the relay thread for every frame.</summary>
    public event Action<StickFrame>? OnFrame;

    /// <summary>Raised when the source controller disappears.</summary>
    public event Action? OnSourceLost;

    public bool Start(int sourceSlot)
    {
        if (_running) return true;
        SourceSlot = sourceSlot;

        if (!_vigem.Connect())
        {
            LastError = "Could not create the virtual gamepad. Is the ViGEmBus driver installed?";
            return false;
        }

        VirtualSlot = -1;
        for (uint i = 0; i < 4; i++)
        {
            if ((int)i == sourceSlot) continue;
            if (XInput.TryGetState(i, out _)) { VirtualSlot = (int)i; break; }
        }

        _running = true;
        _vigem.Feedback += OnFeedback;
        _loop = new Thread(Loop) { IsBackground = true, Name = "stick-relay" };
        _loop.Start();
        return true;
    }

    /// <summary>Rumble levels as requested by the game: (heavy/low, light/high) 0-255.</summary>
    public event Action<byte, byte>? OnRumble;

    /// <summary>Last rumble values received from the game.</summary>
    public byte RumbleHeavy { get; private set; }
    public byte RumbleLight { get; private set; }

    /// <summary>True once the game has sent us any rumble.</summary>
    public bool RumbleReceived { get; private set; }

    /// <summary>Set when the physical controller refused the rumble command.</summary>
    public string? RumbleError { get; private set; }

    /// <summary>
    /// The game drives the virtual pad; we push the same rumble onto the real
    /// controller so the player still feels it.
    /// </summary>
    /// <summary>
    /// Set while the UI drives the motors by hand. Anything the virtual pad
    /// reports during that window is our own vibration coming back, so it is
    /// dropped instead of being fed back into the UI.
    /// </summary>
    public bool SuppressRumble { get; set; }

    private void OnFeedback(byte heavy, byte light)
    {
        RumbleHeavy = heavy;
        RumbleLight = light;
        RumbleReceived = true;
        if (SuppressRumble) return;
        OnRumble?.Invoke(heavy, light);
        PushRumble(heavy, light);
    }

    private void PushRumble(byte heavy, byte light)
    {
        if (SourceSlot < 0) return;
        if (!XInput.TryGetState((uint)SourceSlot, out var g))
        {
            RumbleError = "Controller not found";
            return;
        }
        if (!XInput.TrySetState((uint)SourceSlot, ref g, heavy, light))
        {
            RumbleError = "Controller rejected rumble (XInputSetState failed)";
        }
        else
        {
            RumbleError = null;
        }
    }

    /// <summary>
    /// Manual rumble pulse on the physical controller (for testing).
    /// The motor value is re-sent continuously, because many pads stop
    /// vibrating as soon as the output report stops arriving.
    /// </summary>
    public void TestRumble(byte heavy, byte light, int milliseconds)
    {
        int slot = SourceSlot >= 0 ? SourceSlot : XInput.FindConnectedSlot();
        if (slot < 0) return;

        int saved = SourceSlot;
        SourceSlot = slot;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        int total = Math.Max(50, milliseconds);
        while (sw.Elapsed.TotalMilliseconds < total)
        {
            PushRumble(heavy, light);
            Thread.Sleep(12);
        }
        PushRumble(0, 0);
        SourceSlot = saved;
    }

    public string? LastError { get; private set; }

    private void Loop()
    {
        while (_running)
        {
            if (!XInput.TryGetState((uint)SourceSlot, out var g))
            {
                _vigem.Send(0, 0, 0, 0, 0, 0, 0);
                OnSourceLost?.Invoke();
                Thread.Sleep(16);
                continue;
            }

            short rx = ScaleAxis(g.ThumbRX, Scale);
            short ry = ScaleAxis(g.ThumbRY, Scale);

            short lx = ScaleAxis(g.ThumbLX, LeftScale);
            short ly = ScaleAxis(g.ThumbLY, LeftScale);

            _vigem.Send(g.Buttons, g.LeftTrigger, g.RightTrigger, lx, ly, rx, ry);

            // Many controllers only rumble while output reports keep coming,
            // so re-send the motor values for as long as the game wants them.
            if (RumbleHeavy != 0 || RumbleLight != 0)
                PushRumble(RumbleHeavy, RumbleLight);

            OnFrame?.Invoke(new StickFrame(
                g.ThumbLX, g.ThumbLY, g.ThumbRX, g.ThumbRY,
                lx, ly, rx, ry,
                g.Buttons, g.LeftTrigger, g.RightTrigger));

            // 1 ms keeps the virtual pad within one tick of the physical one.
            // The pad's own report rate (125-250 Hz) is the real limit.
            Thread.Sleep(1);
        }
    }

    public static short ScaleAxis(short v, double f)
    {
        double r = v * f;
        if (r > 32767) r = 32767;
        if (r < -32768) r = -32768;
        return (short)r;
    }

    public void Stop()
    {
        _running = false;
        _vigem.Feedback -= OnFeedback;
        _loop?.Join(500);
        _loop = null;
        _vigem.Send(0, 0, 0, 0, 0, 0, 0);
        _vigem.Dispose();
    }

    public void Dispose()
    {
        Stop();
    }
}
