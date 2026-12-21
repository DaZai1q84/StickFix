using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace GameSirStickFix.Core;

/// <summary>
/// Publishes a virtual Xbox 360 controller through ViGEmBus so games that
/// read DirectInput/XInput see a corrected stick range.
/// </summary>
public sealed class ViGEm : IDisposable
{
    private ViGEmClient? _client;
    private IXbox360Controller? _pad;

    public bool Connected => _pad is not null;

    /// <summary>Rumble requested by the game: (heavy/low, light/high), 0-255.</summary>
    public event Action<byte, byte>? Feedback;

    public bool Connect()
    {
        try
        {
            _client = new ViGEmClient();
            _pad = _client.CreateXbox360Controller();
            _pad.Connect();
            _pad.FeedbackReceived += OnFeedback;
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ViGEm connect failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private void OnFeedback(object? sender, Xbox360FeedbackReceivedEventArgs e)
        => Feedback?.Invoke(e.LargeMotor, e.SmallMotor);

    public void Send(ushort buttons, byte lt, byte rt, short lx, short ly, short rx, short ry)
    {
        if (_pad is null) return;
        _pad.ButtonState = buttons;
        _pad.LeftTrigger = lt;
        _pad.RightTrigger = rt;
        _pad.LeftThumbX = lx;
        _pad.LeftThumbY = ly;
        _pad.RightThumbX = rx;
        _pad.RightThumbY = ry;
        _pad.SubmitReport();
    }

    public void Release() => _pad?.ResetReport();

    public void Dispose()
    {
        try { if (_pad is not null) _pad.FeedbackReceived -= OnFeedback; } catch { }
        try { _pad?.ResetReport(); } catch { }
        try { _pad?.Disconnect(); } catch { }
        try { _client?.Dispose(); } catch { }
        _pad = null;
        _client = null;
    }
}
