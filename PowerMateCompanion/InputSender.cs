using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PowerMateCompanion;

/// <summary>Sends keystrokes and mouse-wheel input with SendInput.</summary>
static class InputSender
{
    public static void Wheel(int amount, bool horizontal = false)
    {
        var input = new INPUT { type = 0 };
        input.u.mi.mouseData = amount;
        input.u.mi.dwFlags = horizontal ? 0x1000u : 0x0800u; // HWHEEL : WHEEL
        Send(input);
    }

    public static void CtrlWheel(int amount)
    {
        Send(Key(Keys.ControlKey, false));
        Wheel(amount);
        Send(Key(Keys.ControlKey, true));
    }

    public static void Tap(Keys key) => SendCombo(new[] { key });

    /// <summary>Parses and sends a combo such as "Ctrl+Shift+Z", "PageDown", "Win+D", "MediaPlayPause".</summary>
    public static bool SendCombo(string combo)
    {
        var keys = Parse(combo);
        if (keys == null) { Log.Write($"Could not understand key combination \"{combo}\""); return false; }
        SendCombo(keys);
        return true;
    }

    static void SendCombo(IReadOnlyList<Keys> keys)
    {
        var inputs = new List<INPUT>();
        foreach (var k in keys) inputs.Add(Key(k, false));
        for (int i = keys.Count - 1; i >= 0; i--) inputs.Add(Key(keys[i], true));
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    public static List<Keys>? Parse(string combo)
    {
        if (string.IsNullOrWhiteSpace(combo)) return null;
        var result = new List<Keys>();
        foreach (var raw in combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            Keys k;
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": k = Keys.ControlKey; break;
                case "shift": k = Keys.ShiftKey; break;
                case "alt": k = Keys.Menu; break;
                case "win": case "windows": k = Keys.LWin; break;
                case "esc": k = Keys.Escape; break;
                case "del": k = Keys.Delete; break;
                case "pgup": k = Keys.PageUp; break;
                case "pgdn": k = Keys.PageDown; break;
                default:
                    if (raw.Length == 1 && char.IsDigit(raw[0])) k = Keys.D0 + (raw[0] - '0');
                    else if (!Enum.TryParse(raw, true, out k)) return null;
                    break;
            }
            result.Add(k);
        }
        return result;
    }

    public static void Run(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        try { Process.Start(new ProcessStartInfo(command) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write($"Could not run \"{command}\": {ex.Message}"); }
    }

    static readonly HashSet<Keys> Extended = new()
    {
        Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.PageUp, Keys.PageDown, Keys.Home, Keys.End,
        Keys.Insert, Keys.Delete, Keys.LWin, Keys.RWin, Keys.Apps, Keys.Divide, Keys.NumLock,
    };

    static INPUT Key(Keys k, bool up)
    {
        var input = new INPUT { type = 1 };
        input.u.ki.wVk = (ushort)k;
        input.u.ki.wScan = (ushort)MapVirtualKey((uint)k, 0);
        input.u.ki.dwFlags = (up ? 0x2u : 0u) | (Extended.Contains(k) ? 0x1u : 0u);
        return input;
    }

    static void Send(INPUT i) => SendInput(1, new[] { i }, Marshal.SizeOf<INPUT>());

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public InputUnion u; }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy, mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
}
