using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PowerMateCompanion;

/// <summary>Tray icon, menu, and the logic that turns knob reports into actions.</summary>
sealed class TrayApp : ApplicationContext
{

    readonly Control _ui = new();
    readonly NotifyIcon _tray;
    readonly PowerMateDevice _device = new();
    readonly System.Windows.Forms.Timer _longPressTimer = new();
    readonly System.Windows.Forms.Timer _ledTimer = new() { Interval = 500 };
    readonly FileSystemWatcher _watcher;
    readonly Icon _iconOn, _iconOff;
    Config _config;

    // gesture state
    bool _down, _turnedWhileDown, _longFired;
    int _turnAccum, _pressTurnAccum;

    ToolStripMenuItem _statusItem = null!, _turnMenu = null!, _pressTurnMenu = null!, _clickMenu = null!,
        _longMenu = null!, _ledMenu = null!, _reverseItem = null!, _startupItem = null!;

    public TrayApp()
    {
        _ui.CreateControl();
        _config = Config.Load(out var err);
        PowerMateDevice.LogRaw = _config.LogRawUsb;
        Startup.MigrateFromRunKey();
        _startupEnabled = Startup.IsEnabled();
        _iconOn = MakeIcon(true);
        _iconOff = MakeIcon(false);

        _tray = new NotifyIcon { Icon = _iconOff, Visible = true, Text = "PowerMate Companion", ContextMenuStrip = BuildMenu() };
        _tray.ContextMenuStrip.Opening += (_, _) => RefreshMenu();
        RefreshMenu();
        if (err != null) Balloon("Settings file has an error, using defaults", err);

        _longPressTimer.Tick += (_, _) => OnLongPressTimer();
        _ledTimer.Tick += (_, _) => UpdateLed();
        _ledTimer.Start();

        _watcher = new FileSystemWatcher(Config.Folder, "settings.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size };
        var reloadDebounce = new System.Windows.Forms.Timer { Interval = 400 };
        reloadDebounce.Tick += (_, _) => { reloadDebounce.Stop(); ReloadConfig(); };
        _watcher.Changed += (_, _) => _ui.BeginInvoke(() => { reloadDebounce.Stop(); reloadDebounce.Start(); });
        _watcher.EnableRaisingEvents = true;

        _device.StatusChanged += s => _ui.BeginInvoke(() => OnStatus(s));
        _device.Report += (button, delta) => _ui.BeginInvoke(() => OnReport(button, delta));
        _device.Start();
        Log.Write("PowerMate Companion started");
    }

    // ---- device events ------------------------------------------------------------------
    void OnStatus(DeviceStatus s)
    {
        _tray.Icon = s == DeviceStatus.Connected ? _iconOn : _iconOff;
        RefreshMenu();
        if (s == DeviceStatus.Connected) UpdateLed();
        if (s == DeviceStatus.NeedsDriver)
            Balloon("PowerMate needs the libusbK driver",
                "Windows is using it as a mouse. See the README for the one-time driver switch.");
    }

    void OnReport(bool button, int delta)
    {
        if (_config.LogInput) Log.Write($"input button={button} delta={delta}");
        if (_config.ReverseDirection) delta = -delta;

        if (button && !_down)
        {
            _down = true; _turnedWhileDown = false; _longFired = false; _pressTurnAccum = 0;
            _longPressTimer.Interval = Math.Max(150, _config.LongPressMs);
            _longPressTimer.Start();
        }

        if (delta != 0)
        {
            var profile = ActiveProfile();
            if (_down && profile.PressAndTurn.Action != TurnAction.None)
            {
                _turnedWhileDown = true;
                _longPressTimer.Stop();
                Turn(profile.PressAndTurn, delta, ref _pressTurnAccum);
            }
            else if (!_down || !_longFired)
            {
                if (_down) { _turnedWhileDown = true; _longPressTimer.Stop(); }
                Turn(profile.Turn, delta, ref _turnAccum);
            }
        }

        if (!button && _down)
        {
            _down = false;
            _longPressTimer.Stop();
            if (!_turnedWhileDown && !_longFired) Press(ActiveProfile().Click);
        }
    }

    void OnLongPressTimer()
    {
        _longPressTimer.Stop();
        if (_down && !_turnedWhileDown)
        {
            _longFired = true;
            Press(ActiveProfile().LongPress);
        }
    }

    // ---- actions ------------------------------------------------------------------------
    void Turn(TurnBinding b, int delta, ref int accum)
    {
        int per = Math.Max(1, b.ClicksPerStep);
        accum += delta;
        int steps = accum / per;
        if (steps == 0) return;
        accum -= steps * per;

        int dir = Math.Sign(steps);
        for (int i = 0; i < Math.Abs(steps); i++) TurnOnce(b, dir);
    }

    void TurnOnce(TurnBinding b, int dir)
    {
        int amount = b.Amount;
        switch (b.Action)
        {
            case TurnAction.Volume:
                AudioVolume.Change(dir * (amount > 0 ? amount : 2));
                UpdateLed();
                break;
            case TurnAction.VolumeKeys:
                InputSender.Tap(dir > 0 ? Keys.VolumeUp : Keys.VolumeDown);
                break;
            case TurnAction.Scroll:
                // Knob right scrolls down the page, like turning a wheel forward.
                InputSender.Wheel(-dir * (amount > 0 ? amount : 120));
                break;
            case TurnAction.ScrollHorizontal:
                InputSender.Wheel(dir * (amount > 0 ? amount : 120), horizontal: true);
                break;
            case TurnAction.Zoom:
                InputSender.CtrlWheel(dir * (amount > 0 ? amount : 120));
                break;
            case TurnAction.ArrowUpDown:
                InputSender.Tap(dir > 0 ? Keys.Down : Keys.Up);
                break;
            case TurnAction.ArrowLeftRight:
                InputSender.Tap(dir > 0 ? Keys.Right : Keys.Left);
                break;
            case TurnAction.PageUpDown:
                InputSender.Tap(dir > 0 ? Keys.PageDown : Keys.PageUp);
                break;
            case TurnAction.MediaTrack:
                InputSender.Tap(dir > 0 ? Keys.MediaNextTrack : Keys.MediaPreviousTrack);
                break;
            case TurnAction.Keys:
                InputSender.SendCombo(dir > 0 ? b.KeysRight : b.KeysLeft);
                break;
        }
    }

    void Press(ButtonBinding b)
    {
        switch (b.Action)
        {
            case ButtonAction.Mute: AudioVolume.ToggleMute(); UpdateLed(); break;
            case ButtonAction.PlayPause: InputSender.Tap(Keys.MediaPlayPause); break;
            case ButtonAction.NextTrack: InputSender.Tap(Keys.MediaNextTrack); break;
            case ButtonAction.PreviousTrack: InputSender.Tap(Keys.MediaPreviousTrack); break;
            case ButtonAction.Keys: InputSender.SendCombo(b.Keys); break;
            case ButtonAction.Run: InputSender.Run(b.Command); break;
        }
    }

    // ---- per-app profiles ---------------------------------------------------------------
    IntPtr _lastHwnd;
    string _lastProcess = "";

    Profile ActiveProfile()
    {
        if (_config.Profiles.Count == 1) return _config.Default;
        var hwnd = GetForegroundWindow();
        if (hwnd != _lastHwnd)
        {
            _lastHwnd = hwnd;
            _lastProcess = "";
            try
            {
                GetWindowThreadProcessId(hwnd, out uint pid);
                using var p = Process.GetProcessById((int)pid);
                _lastProcess = p.ProcessName;
            }
            catch { }
        }
        for (int i = 1; i < _config.Profiles.Count; i++)
        {
            foreach (var app in _config.Profiles[i].Apps)
            {
                var name = app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app[..^4] : app;
                if (string.Equals(name, _lastProcess, StringComparison.OrdinalIgnoreCase)) return _config.Profiles[i];
            }
        }
        return _config.Default;
    }

    // ---- LED ----------------------------------------------------------------------------
    void UpdateLed()
    {
        if (_device.Status != DeviceStatus.Connected) return;
        var led = _config.Led;
        switch (led.Mode)
        {
            case LedMode.Off: _device.SetLedStatic(0); break;
            case LedMode.On: _device.SetLedStatic(led.Brightness); break;
            case LedMode.Pulse: _device.SetLedPulse(led.PulseSpeed); break;
            case LedMode.Volume:
                var v = AudioVolume.Read();
                if (v == null) { _device.SetLedStatic(0); break; }
                if (v.Value.muted && led.PulseWhenMuted) _device.SetLedPulse(led.PulseSpeed);
                else if (v.Value.muted) _device.SetLedStatic(0);
                else _device.SetLedStatic((int)Math.Round(Math.Pow(v.Value.level, 1.6) * 255));
                break;
        }
    }

    // ---- menu ---------------------------------------------------------------------------
    ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
        _statusItem = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());

        _turnMenu = new ToolStripMenuItem("Turn");
        _pressTurnMenu = new ToolStripMenuItem("Press and turn");
        _clickMenu = new ToolStripMenuItem("Click");
        _longMenu = new ToolStripMenuItem("Long press");
        AddChoices(_turnMenu, Enum.GetValues<TurnAction>(), a => _config.Default.Turn.Action = a);
        AddChoices(_pressTurnMenu, Enum.GetValues<TurnAction>(), a => _config.Default.PressAndTurn.Action = a);
        AddChoices(_clickMenu, Enum.GetValues<ButtonAction>(), a => _config.Default.Click.Action = a);
        AddChoices(_longMenu, Enum.GetValues<ButtonAction>(), a => _config.Default.LongPress.Action = a);
        var defaults = new ToolStripMenuItem("Default profile") { };
        defaults.DropDownItems.AddRange(new ToolStripItem[] { _turnMenu, _pressTurnMenu, _clickMenu, _longMenu });
        menu.Items.Add(defaults);

        _ledMenu = new ToolStripMenuItem("Light");
        AddChoices(_ledMenu, Enum.GetValues<LedMode>(), m => _config.Led.Mode = m, m => m == LedMode.Volume ? "Shows volume level" : m.ToString());
        menu.Items.Add(_ledMenu);

        _reverseItem = new ToolStripMenuItem("Reverse direction", null, (_, _) => { _config.ReverseDirection = !_config.ReverseDirection; SaveConfig(); });
        menu.Items.Add(_reverseItem);
        menu.Items.Add(new ToolStripSeparator());

        _startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => SetStartup(!_startupEnabled));
        menu.Items.Add(_startupItem);
        menu.Items.Add("Edit settings file…", null, (_, _) => Open("notepad.exe", Config.FilePath));
        menu.Items.Add("Open log", null, (_, _) => Open("notepad.exe", Log.FilePath));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        return menu;
    }

    void AddChoices<T>(ToolStripMenuItem parent, IEnumerable<T> values, Action<T> set, Func<T, string>? label = null) where T : struct, Enum
    {
        foreach (var v in values)
        {
            var value = v;
            var item = new ToolStripMenuItem(label?.Invoke(v) ?? Friendly(v.ToString())) { Tag = value };
            item.Click += (_, _) => { set(value); SaveConfig(); UpdateLed(); };
            parent.DropDownItems.Add(item);
        }
    }

    static string Friendly(string name) => name switch
    {
        "VolumeKeys" => "Volume (with Windows pop-up)",
        "ScrollHorizontal" => "Scroll sideways",
        "ArrowUpDown" => "Arrow keys up/down",
        "ArrowLeftRight" => "Arrow keys left/right",
        "PageUpDown" => "Page up/down",
        "MediaTrack" => "Next/previous track",
        "Keys" => "Custom keys (settings file)",
        "Run" => "Run program (settings file)",
        "PlayPause" => "Play/pause",
        "NextTrack" => "Next track",
        "PreviousTrack" => "Previous track",
        _ => name,
    };

    void RefreshMenu()
    {
        _statusItem.Text = _device.Status switch
        {
            DeviceStatus.Connected => _device.LightSupported
                ? $"PowerMate connected ({_device.DriverName})"
                : $"PowerMate connected ({_device.DriverName}: no light control)",
            DeviceStatus.NeedsDriver => "PowerMate found: needs libusbK driver",
            _ => "PowerMate not found",
        };
        var tip = "PowerMate Companion: " + _statusItem.Text;
        _tray.Text = tip.Length > 127 ? tip[..127] : tip;
        _ledMenu.Enabled = _device.Status != DeviceStatus.Connected || _device.LightSupported;
        Check(_turnMenu, _config.Default.Turn.Action);
        Check(_pressTurnMenu, _config.Default.PressAndTurn.Action);
        Check(_clickMenu, _config.Default.Click.Action);
        Check(_longMenu, _config.Default.LongPress.Action);
        Check(_ledMenu, _config.Led.Mode);
        _reverseItem.Checked = _config.ReverseDirection;
        _startupItem.Checked = _startupEnabled;
    }

    static void Check(ToolStripMenuItem parent, object value)
    {
        foreach (ToolStripMenuItem i in parent.DropDownItems) i.Checked = Equals(i.Tag, value);
    }

    // ---- settings -----------------------------------------------------------------------
    void SaveConfig()
    {
        _watcher.EnableRaisingEvents = false;
        try { _config.Save(); }
        catch (Exception ex) { Balloon("Could not save settings", ex.Message); }
        finally { _watcher.EnableRaisingEvents = true; }
        RefreshMenu();
    }

    void ReloadConfig()
    {
        var cfg = Config.Load(out var err);
        if (err != null) { Balloon("Settings file has an error", err + "\nKeeping the previous settings."); return; }
        _config = cfg;
        PowerMateDevice.LogRaw = _config.LogRawUsb;
        RefreshMenu();
        UpdateLed();
        Log.Write("Settings reloaded");
    }

    bool _startupEnabled;

    void SetStartup(bool on)
    {
        bool ok = on ? Startup.Enable(out var err) : Startup.Disable(out err);
        if (!ok) Balloon("Could not change Start with Windows", err);
        _startupEnabled = Startup.IsEnabled();
        RefreshMenu();
    }

    static void Open(string exe, string file)
    {
        try { Process.Start(new ProcessStartInfo(exe, $"\"{file}\"") { UseShellExecute = true }); } catch { }
    }

    void Balloon(string title, string text)
    {
        _tray.BalloonTipTitle = title;
        _tray.BalloonTipText = text;
        _tray.ShowBalloonTip(5000);
    }

    static Icon MakeIcon(bool connected)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var body = new LinearGradientBrush(new Rectangle(2, 2, 28, 28), Color.FromArgb(235, 235, 240), Color.FromArgb(120, 120, 130), 45f);
            g.FillEllipse(body, 2, 2, 28, 28);
            using var rim = new Pen(Color.FromArgb(70, 70, 80), 1.5f);
            g.DrawEllipse(rim, 2, 2, 28, 28);
            var glow = connected ? Color.FromArgb(40, 120, 255) : Color.FromArgb(150, 150, 155);
            using var ring = new Pen(glow, 3f);
            g.DrawEllipse(ring, 6, 6, 20, 20);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void ExitThreadCore()
    {
        _watcher.Dispose();
        _ledTimer.Stop();
        _device.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        Log.Write("PowerMate Companion stopped");
        base.ExitThreadCore();
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
