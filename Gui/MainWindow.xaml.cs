using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace GameSirStickFix.Gui;

public partial class MainWindow : Window
{
    private Core.StickRelay? _relay;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Core.StickFrame> _uiQueue = new();
    private int _uiPump;
    private bool _hidden;
    private bool _elevated;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private static string UiRoot => Path.Combine(AppContext.BaseDirectory, "ui");

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Keep the browser profile out of the install folder.
        string profile = Path.Combine(Path.GetTempPath(), "StickFixWebView");
        Directory.CreateDirectory(profile);
        var env = await CoreWebView2Environment.CreateAsync(null, profile);
        await webView.EnsureCoreWebView2Async(env);

        webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "ui.local", UiRoot, CoreWebView2HostResourceAccessKind.DenyCors);

        webView.CoreWebView2.WebMessageReceived += OnWebMessage;
        webView.CoreWebView2.NavigationCompleted += (_, _) =>
            webView.CoreWebView2.ExecuteScriptAsync("window.__ready && window.__ready();");

        webView.CoreWebView2.Navigate("https://ui.local/index.html");

        var idxTimer = new System.Threading.Timer(_ => RefreshVirtualIndex(), null, 1500, 1500);

        _relay = new Core.StickRelay();
        _relay.OnFrame += OnRelayFrame;
        _relay.OnRumble += OnRumble;
        _relay.OnVirtualPadDetected += idx =>
        {
            Core.Log.Write($"VIRTUAL_PAD_DETECTED idx={idx}");
            Send("virtualPadFound", new { index = idx });
        };

        // The physical pad is hidden only while the correction is running
        // (there is no virtual pad to fall back on before that).
        _elevated = Core.HidNodes.IsAdmin();
        Core.Log.FilePath = Path.Combine(AppContext.BaseDirectory, "stickfix.log");
        Core.Log.Write($"=== START admin={_elevated} slot={Core.XInput.FindConnectedSlot()} ===");

        // Self-heal: if a previous run was killed while the pad was hidden,
        // bring it back so games are not left without a controller.
        if (_elevated)
            foreach (var n in Core.HidNodes.ListGamepadHidNodes())
                Core.HidNodes.SetDisabled(n, false);
    }

    private void SendHello()
    {
        Send("hello", new
        {
            admin = _elevated,
            hidden = _hidden,
            virtualPadIndex = Core.DirectInputProbe.FindVirtualPadIndex(),
            slot = Core.XInput.FindConnectedSlot(),
            hidNodes = Core.HidNodes.ListGamepadHidNodes(),
            scale = _relay?.Scale ?? 2.0,
            leftScale = _relay?.LeftScale ?? 1.0,
        });
    }

    private int _lastVirtualIndex = -2;
    private int _lastPlayedIndex = -1;

    private void RefreshVirtualIndex()
    {
        int idx = Core.DirectInputProbe.FindVirtualPadIndex();
        if (idx == _lastVirtualIndex) return;
        _lastVirtualIndex = idx;
        Send("virtualIndex", new { index = idx });
        Core.Log.Write($"VIRTUAL_INDEX {idx}");
    }

    private void OnRelayFrame(Core.StickFrame f)
    {
        _uiQueue.Enqueue(f);
        if (Interlocked.Exchange(ref _uiPump, 1) == 0)
            Dispatcher.BeginInvoke(DispatcherPriority.Background, PumpUi);
    }

    private void OnRumble(byte heavy, byte light)
    {
        _rumble[0] = heavy;
        _rumble[1] = light;
        _rumbleDirty = 1;
    }

    private readonly byte[] _rumble = new byte[2];
    private int _rumbleDirty;

    private void PumpUi()
    {
        Interlocked.Exchange(ref _uiPump, 0);
        Core.StickFrame? last = null;
        while (_uiQueue.TryDequeue(out var f)) last = f;
        byte heavy = _rumble[0], light = _rumble[1];
        if (Interlocked.Exchange(ref _rumbleDirty, 0) == 0) { heavy = 0; light = 0; }
        if (last is { } v)
        {
            Send("frame", new
            {
                rumbleHeavy = heavy,
                rumbleLight = light,
                rumbleErr = _relay?.RumbleError ?? "",
                rlx = v.RawLX, rly = v.RawLY, rrx = v.RawRX, rry = v.RawRY,
                olx = v.OutLX, oly = v.OutLY, orx = v.OutRX, ory = v.OutRY,
                btn = v.Buttons, lt = v.LeftTrigger, rt = v.RightTrigger,
            });
        }
    }

    private void Send(string type, object payload)
    {
        try
        {
            if (webView.CoreWebView2 is null) return;
            var json = System.Text.Json.JsonSerializer.Serialize(new { type, payload });
            webView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch { }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            string type = root.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
            var p = root.TryGetProperty("payload", out var pv)
                ? pv
                : System.Text.Json.JsonDocument.Parse("{}").RootElement.Clone();

            switch (type)
            {
                case "uiReady": SendHello(); break;
                case "start": StartRelay(p); break;
                case "stop":
                    _relay?.Stop();
                    RestorePhysical();
                    Send("state", new { running = false, hidden = false });
                    break;
                case "params": ApplyParams(p); break;
                case "hidePhysical": SetHidden(p.GetBoolean()); break;
                case "restartElevated": RestartElevated(); break;
                case "virtualPadFound":
                    break;
                case "manualRumble":
                    if (_relay is not null)
                        _relay.SuppressRumble = p.TryGetProperty("active", out var ma) && ma.GetBoolean();
                    Core.Log.Write($"MANUAL_RUMBLE active={_relay?.SuppressRumble}");
                    break;
                case "playIndex":
                    _lastPlayedIndex = p.TryGetProperty("index", out var pi) ? pi.GetInt32() : -1;
                    if (_relay is not null) _relay.LastPlayedIndex = _lastPlayedIndex;
                    break;
                case "log":
                    Core.Log.Write("UI " + (p.TryGetProperty("msg", out var lm) ? lm.GetString() : ""));
                    break;
                case "close": Close(); break;
            }
        }
        catch { }
    }

    private void ApplyParams(System.Text.Json.JsonElement p)
    {
        if (_relay is null) return;
        if (p.TryGetProperty("scale", out var sc)) _relay.Scale = sc.GetDouble();
        if (p.TryGetProperty("leftScale", out var ls)) _relay.LeftScale = ls.GetDouble();
    }

    private void RestartElevated()
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            var psi = new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.CurrentDirectory,
            };
            System.Diagnostics.Process.Start(psi);
            Application.Current.Shutdown();
        }
        catch { }
    }

    private void RestorePhysical()
    {
        if (!_hidden) return;
        foreach (var n in Core.HidNodes.ListGamepadHidNodes())
            Core.HidNodes.SetDisabled(n, false);
        _hidden = false;
    }

    private void SetHidden(bool hide)
    {
        var nodes = Core.HidNodes.ListGamepadHidNodes();
        foreach (var n in nodes) Core.HidNodes.SetDisabled(n, hide);
        _hidden = hide;
        Send("hiddenState", new { hidden = hide, count = nodes.Count });
    }

    private void StartRelay(System.Text.Json.JsonElement p)
    {
        if (_relay is null) return;
        ApplyParams(p);

        int slot = p.TryGetProperty("slot", out var s) ? s.GetInt32() : -1;
        if (slot < 0) slot = Core.XInput.FindConnectedSlot();
        if (slot < 0) { Send("error", new { message = "No controller detected." }); return; }

        if (!_relay.Start(slot))
        {
            Send("error", new { message = _relay.LastError ?? "Failed to start relay." });
            return;
        }

        // With the corrected virtual pad live, hide the physical one so the
        // game can only read the fixed data.
        if (_elevated)
        {
            foreach (var n in Core.HidNodes.ListGamepadHidNodes())
                if (Core.HidNodes.SetDisabled(n, true)) _hidden = true;
        }

        RefreshVirtualIndex();
        Send("state", new { running = true, slot = slot, virtualSlot = _relay.VirtualSlot, hidden = _hidden });
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try { _relay?.Stop(); } catch { }
        try
        {
            if (_hidden && Core.HidNodes.IsAdmin())
                foreach (var n in Core.HidNodes.ListGamepadHidNodes())
                    Core.HidNodes.SetDisabled(n, false);
        }
        catch { }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    // Match the native title bar to the dark UI.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int useDark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
            int cornerPref = 2;                                          // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref cornerPref, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE
        }
        catch { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
