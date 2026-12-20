using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using GameSirStickFix.Core;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// ---------------------------------------------------------------- args
double scale = 2.0;          // right stick multiplier
double leftScale = 1.0;      // left stick multiplier
int sourceSlot = -1;         // physical controller XInput slot
bool probeOnly = false;
bool dinputProbe = false;
bool listHid = false;
bool hidePhysical = false;
bool noElevate = false;
int probeSeconds = 20;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i].ToLowerInvariant())
    {
        case "--scale" or "-s": scale = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--left": leftScale = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--slot": sourceSlot = int.Parse(args[++i]); break;
        case "--probe": probeOnly = true; break;
        case "--dinput": dinputProbe = true; break;
        case "--list-hid": listHid = true; break;
        case "--hide-physical": hidePhysical = true; break;
        case "--no-elevate": noElevate = true; break;
        case "--seconds": probeSeconds = int.Parse(args[++i]); break;
        case "--help" or "-h":
            PrintHelp();
            return;
    }
}

void PrintHelp()
{
    Console.WriteLine("""
GameSir Stick Fix  -  NieR: Automata (DirectInput) right-stick range corrector

  Reads your physical controller over XInput and republishes it as a
  virtual Xbox 360 pad through ViGEmBus, with the right stick scaled so a
  full push reaches the same value a normal pad reaches.

USAGE
  GameSirStickFix.exe [options]

OPTIONS
  -s, --scale <x>     Right stick multiplier        (default 2.0)
      --left <x>      Left stick multiplier         (default 1.0)
      --slot <n>      Source XInput slot 0-3       (default: auto-detect)
      --hide-physical Hide the physical controller from DirectInput so the
                      game is forced to use the corrected virtual pad
                      (needs Administrator)
      --no-elevate    Do not auto-request Administrator
      --list-hid      List gamepad HID nodes
      --probe         Only measure the real controller, then exit
      --seconds <n>   Probe duration in seconds    (default 20)
  -h, --help          This text

HOTKEYS while running
  + / -   adjust right stick scale
  [ / ]   adjust left stick scale
  i       show live values
  q       quit
""");
}

// ---------------------------------------------------------------- auto elevate
if (hidePhysical && !noElevate && !HidNodes.IsAdmin())
{
    Console.WriteLine("Requesting Administrator privileges to hide the physical gamepad...");
    HidNodes.RelaunchElevated(args);
    return;
}

// ---------------------------------------------------------------- list HID nodes
if (listHid)
{
    Console.WriteLine("Gamepad HID nodes (DirectInput-visible path):");
    foreach (var n in HidNodes.ListGamepadHidNodes())
        Console.WriteLine("  " + n);
    Console.WriteLine();
    Console.WriteLine("admin = " + HidNodes.IsAdmin());
    return;
}

// ---------------------------------------------------------------- DirectInput probe
if (dinputProbe)
{
    DirectInputProbe.Run(probeSeconds);
    return;
}

// ---------------------------------------------------------------- probe
if (probeOnly)
{
    if (sourceSlot < 0) sourceSlot = XInput.FindConnectedSlot();
    if (sourceSlot < 0) { Console.Error.WriteLine("No XInput controller found."); return; }

    Console.WriteLine($"Probing XInput slot {sourceSlot} for {probeSeconds}s.");
    Console.WriteLine("PUSH THE RIGHT STICK FULLY RIGHT, THEN FULLY UP AND DOWN, NOW.");

    int minX = 0, maxX = 0, minY = 0, maxY = 0, minLX = 0, maxLX = 0, minLY = 0, maxLY = 0;
    bool first = true;
    var sw = Stopwatch.StartNew();
    while (sw.Elapsed.TotalSeconds < probeSeconds)
    {
        if (!XInput.TryGetState((uint)sourceSlot, out var g)) { Thread.Sleep(10); continue; }
        void T(int v, ref int mn, ref int mx)
        {
            if (first) { mn = v; mx = v; }
            else { if (v < mn) mn = v; if (v > mx) mx = v; }
        }
        T(g.ThumbRX, ref minX, ref maxX);
        T(g.ThumbRY, ref minY, ref maxY);
        T(g.ThumbLX, ref minLX, ref maxLX);
        T(g.ThumbLY, ref minLY, ref maxLY);
        first = false;
        Thread.Sleep(4);
    }

    Console.WriteLine();
    Console.WriteLine($"  Right X : {minX} .. {maxX}   span = {maxX - minX}");
    Console.WriteLine($"  Right Y : {minY} .. {maxY}   span = {maxY - minY}");
    Console.WriteLine($"  Left  X : {minLX} .. {maxLX}   span = {maxLX - minLX}");
    Console.WriteLine($"  Left  Y : {minLY} .. {maxLY}   span = {maxLY - minLY}");
    Console.WriteLine();
    Console.WriteLine("A healthy Xbox pad reads Right X span ~65535 (or 65534).");
    Console.WriteLine("If your right span is ~32767, run with --scale 2 to compensate.");
    return;
}

// ---------------------------------------------------------------- main loop
if (sourceSlot < 0) sourceSlot = XInput.FindConnectedSlot();
if (sourceSlot < 0)
{
    Console.Error.WriteLine("No XInput controller detected. Plug it in and retry.");
    return;
}
Console.WriteLine($"Source controller: XInput slot {sourceSlot}");

using var vigem = new ViGEm();
if (!vigem.Connect())
{
    Console.Error.WriteLine("""
Could not start the virtual gamepad.

ViGEmBus driver must be installed and running:
  - Check:  sc query ViGEmBus
  - Install: https://github.com/nefarius/ViGEmBus/releases
""");
    return;
}
Console.WriteLine("Virtual Xbox 360 pad: created (visible to DirectInput games).");

int virtualSlot = -1;
Console.WriteLine("Waiting for the virtual pad to appear in XInput...");
var swWait = Stopwatch.StartNew();
while (swWait.Elapsed.TotalSeconds < 5)
{
    for (uint i = 0; i < 4; i++)
    {
        if ((int)i == sourceSlot) continue;
        if (XInput.TryGetState(i, out _)) { virtualSlot = (int)i; break; }
    }
    if (virtualSlot >= 0) break;
    Thread.Sleep(50);
}
Console.WriteLine(virtualSlot >= 0
    ? $"Virtual pad detected on XInput slot {virtualSlot}."
    : "Virtual pad did not enumerate in XInput (it may still be visible to DirectInput).");

Console.WriteLine();
Console.WriteLine($"  right stick scale = {scale:0.00}x     left stick scale = {leftScale:0.00}x");
Console.WriteLine("  hotkeys: +/- right scale | [ ] left scale | i values | q quit");
Console.WriteLine();

// Hide the physical controller from DirectInput so the game can only see
// the corrected virtual pad. Requires admin; skipped silently otherwise.
if (hidePhysical)
{
    var hidNodes = HidNodes.ListGamepadHidNodes();
    if (!HidNodes.IsAdmin())
    {
        Console.WriteLine("  [--hide-physical] needs Administrator. Run this tool as admin to apply.");
    }
    else if (hidNodes.Count == 0)
    {
        Console.WriteLine("  [--hide-physical] no gamepad HID nodes found.");
    }
    else
    {
        Console.WriteLine($"  [--hide-physical] disabling {hidNodes.Count} gamepad HID node(s):");
        foreach (var n in hidNodes)
            Console.WriteLine($"      {n}  -> {(HidNodes.SetDisabled(n, true) ? "disabled" : "FAILED")}");
        Console.WriteLine("  (physical controller stays available over XInput for reading input)");
    }
    Console.WriteLine();
}

double curScale = scale, curLeft = leftScale;
bool showValues = false;
bool running = true;

Console.CancelKeyPress += (_, e) => { e.Cancel = true; running = false; };

var keyThread = new Thread(() =>
{
    while (running)
    {
        try
        {
            if (!Console.KeyAvailable) { Thread.Sleep(30); continue; }
            var k = Console.ReadKey(true).Key;
            switch (k)
            {
                case ConsoleKey.Add or ConsoleKey.OemPlus: curScale = Math.Min(8.0, curScale + 0.1); break;
                case ConsoleKey.Subtract or ConsoleKey.OemMinus: curScale = Math.Max(0.1, curScale - 0.1); break;
                case ConsoleKey.Oem4: curLeft = Math.Max(0.1, curLeft - 0.1); break;
                case ConsoleKey.Oem6: curLeft = Math.Min(8.0, curLeft + 0.1); break;
                case ConsoleKey.I: showValues = !showValues; break;
                case ConsoleKey.Q: running = false; break;
            }
            Console.WriteLine($"  right scale = {curScale:0.00}x   left scale = {curLeft:0.00}x   ");
        }
        catch { Thread.Sleep(50); }
    }
}) { IsBackground = true };
keyThread.Start();

short Scale(short v, double f)
{
    double r = v * f;
    if (r > 32767) r = 32767;
    if (r < -32768) r = -32768;
    return (short)r;
}

int frame = 0;

while (running)
{
    if (!XInput.TryGetState((uint)sourceSlot, out var g))
    {
        vigem.Send(0, 0, 0, 0, 0, 0, 0);
        Thread.Sleep(16);
        continue;
    }

    short rx = Scale(g.ThumbRX, curScale);
    short ry = Scale(g.ThumbRY, curScale);

    vigem.Send(
        g.Buttons,
        g.LeftTrigger,
        g.RightTrigger,
        Scale(g.ThumbLX, curLeft),
        Scale(g.ThumbLY, curLeft),
        rx,
        ry);

    if (showValues && frame % 6 == 0)
    {
        XInput.TryGetState((uint)(virtualSlot >= 0 ? virtualSlot : 0), out var vs);
        Console.WriteLine($"  PHYS slot{sourceSlot}: RX={g.ThumbRX,6} RY={g.ThumbRY,6}   ->   VIRT slot{virtualSlot}: RX={vs.ThumbRX,6} RY={vs.ThumbRY,6}   btn={g.Buttons:X4}");
    }

    frame++;
    Thread.Sleep(4);
}

Console.WriteLine();
if (hidePhysical && HidNodes.IsAdmin())
{
    foreach (var n in HidNodes.ListGamepadHidNodes())
        HidNodes.SetDisabled(n, false);
    Console.WriteLine("Physical gamepad HID nodes re-enabled.");
}
Console.WriteLine("Stopped.");
