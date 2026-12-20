using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;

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

    public bool Connect()
    {
        try
        {
            _client = new ViGEmClient();
            _pad = _client.CreateXbox360Controller();
            _pad.Connect();
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ViGEm connect failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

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
        try { _pad?.ResetReport(); } catch { }
        try { _pad?.Disconnect(); } catch { }
        try { _client?.Dispose(); } catch { }
        _pad = null;
        _client = null;
    }
}
