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
        _loop = new Thread(Loop) { IsBackground = true, Name = "stick-relay" };
        _loop.Start();
        return true;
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

            OnFrame?.Invoke(new StickFrame(
                g.ThumbLX, g.ThumbLY, g.ThumbRX, g.ThumbRY,
                lx, ly, rx, ry,
                g.Buttons, g.LeftTrigger, g.RightTrigger));

            Thread.Sleep(4);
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
