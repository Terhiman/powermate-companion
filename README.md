# PowerMate Companion

<p align="center">
  <img src="docs/powermate.jpg" alt="Griffin PowerMate USB knob, brushed aluminium with the blue light glowing around its base" width="360">
</p>

A small Windows 11 tray app that brings the original **Griffin PowerMate** USB knob (the aluminium one from the 2000s, USB ID `077D:0410`) back to life. Griffin's software no longer runs on modern Windows. This app replaces it:

| Gesture | Default action |
|---|---|
| **Turn** | System volume up / down |
| **Press and turn** | Scroll |
| **Click** | Mute / unmute |
| **Long press** | Play / pause |
| **Blue light** | Shows the volume level, pulses while muted |

Every gesture can be remapped (volume, scroll, zoom, arrow keys, media keys, any key combo, or launching a program), with different settings for each app.

---

## Contents

1. [What you need](#1-what-you-need)
2. [Install the .NET 10 Desktop Runtime](#2-install-the-net-10-desktop-runtime)
3. [Download PowerMate Companion](#3-download-powermate-companion)
4. [Switch the PowerMate to the libusbK driver (one time)](#4-switch-the-powermate-to-the-libusbk-driver-one-time)
5. [Run the app](#5-run-the-app)
6. [Start with Windows](#6-start-with-windows)
7. [Using the tray menu](#7-using-the-tray-menu)
8. [Settings file and per-app profiles](#8-settings-file-and-per-app-profiles)
9. [Troubleshooting](#9-troubleshooting)
10. [Uninstalling](#10-uninstalling)
11. [Building from source](#11-building-from-source)
12. [How it works](#12-how-it-works)

---

## 1. What you need

- Windows 10 or 11, 64-bit
- A Griffin PowerMate **USB** (the wired one; the later Bluetooth model is a different device and isn't supported)
- Administrator rights once, to change the knob's driver

## 2. Install the .NET 10 Desktop Runtime

The app is small because it uses Microsoft's .NET runtime, which you install once.

1. Go to <https://dotnet.microsoft.com/download/dotnet/10.0>.
2. Under **.NET Desktop Runtime 10.x**, download the **Windows x64** installer and run it.

Skip this if it's already installed. If it's missing, Windows offers to download it the first time you start the app.

## 3. Download PowerMate Companion

1. Open the [**Releases**](../../releases/latest) page and download `PowerMateCompanion.exe`.
2. Put it in a permanent folder, for example `C:\Tools\PowerMate\`. Don't run it from Downloads, because *Start with Windows* points at wherever the exe is.

The exe isn't code-signed, so the first time you run it, Windows SmartScreen may say *"Windows protected your PC"*. Click **More info → Run anyway**. If you'd rather not trust a downloaded exe, [build it yourself](#11-building-from-source); it takes one command.

## 4. Switch the PowerMate to the libusbK driver (one time)

Out of the box, Windows treats the PowerMate as a **mouse**: turning it nudges the pointer and pressing it clicks. Windows also blocks other apps from reading mouse devices directly. So the knob needs the generic **libusbK** USB driver instead. Once it's switched, the knob stops acting as a mouse and the app reads it directly, light included.

The easiest way is **Zadig**, a free, widely used open-source tool made for exactly this:

1. **If PowerMate Companion is already running, quit it** (tray icon → Exit). If the app has the knob open, Windows can't swap the driver and asks for a restart.
2. Plug in the PowerMate.
3. Download Zadig from its official site, <https://zadig.akeo.ie>, and run it (approve the administrator prompt).
4. In Zadig, open the menu **Options** and tick **List All Devices**.
5. In the drop-down list, choose the PowerMate. It may be listed as *Griffin PowerMate* or *USB Input Device*.
6. **Check that the USB ID boxes read `077D` and `0410`.** If they don't, you've picked the wrong device. Choosing your real mouse or keyboard here would stop it working until you undo it (see [Uninstalling](#10-uninstalling)).
7. Use the arrows next to the right-hand driver box to select **libusbK** (the version number doesn't matter).
8. Click **Replace Driver** (or **Install Driver**) and wait about a minute for *"The driver was installed successfully"*.
9. **Unplug the knob and plug it back in.**

You can check it worked in Device Manager: the knob now appears under **libusbK USB Devices**.

> **Why libusbK and not WinUSB?** The knob also works on Microsoft's WinUSB driver, but the light doesn't. The PowerMate only accepts light commands addressed to its USB *interface*, and for exactly that kind of request WinUSB overwrites the brightness value with the interface number. libusbK passes the request through untouched. The app still runs on WinUSB, but the tray menu then shows *(WinUSB: no light control)*.

## 5. Run the app

Double-click `PowerMateCompanion.exe`. Nothing opens on screen: the app lives in the **system tray** (bottom-right, by the clock; you may need the **^** arrow to see it). Its icon is a knob:

- **Blue ring**: the PowerMate is connected and working
- **Grey ring**: no knob found, or it still needs the driver switch from step 4

Hover over the icon or right-click it to see the status, for example *PowerMate connected (libusbK)*.

Turn the knob and the volume changes; the blue light follows the volume level. Click to mute, and the light pulses.

The app reconnects by itself if you unplug the knob and plug it back in.

## 6. Start with Windows

Right-click the tray icon and tick **Start with Windows**.

The app then starts a few seconds after you sign in. It does this with a **Task Scheduler** task named **PowerMateCompanion**. No administrator rights are needed. Because it's a scheduled task, it **won't** appear in *Settings → Apps → Startup*; look in **Task Scheduler → Task Scheduler Library** instead. Untick the menu item to remove the task.

If you move the exe to another folder, untick and re-tick **Start with Windows** so the task points at the new location.

## 7. Using the tray menu

| Menu item | What it does |
|---|---|
| Status line | Whether the knob is connected, and through which driver |
| Default profile → Turn / Press and turn / Click / Long press | Pick an action for each gesture |
| Light | *Shows volume level*, On, Off, or Pulse |
| Reverse direction | Swap clockwise and anticlockwise |
| Start with Windows | Create or remove the sign-in task (see above) |
| Edit settings file… | Opens the full settings in Notepad; saved changes apply immediately |
| Open log | Connection messages and errors |
| Exit | Quit the app |

**Turn actions**

| Action | Effect |
|---|---|
| `Volume` | Smooth volume change, 2% per click by default |
| `VolumeKeys` | Uses the Windows volume keys, so the Windows volume pop-up appears |
| `Scroll` / `ScrollHorizontal` | Mouse wheel, vertical or horizontal |
| `Zoom` | Ctrl + mouse wheel |
| `ArrowUpDown` / `ArrowLeftRight` / `PageUpDown` | Arrow or page keys |
| `MediaTrack` | Previous / next track |
| `Keys` | Your own keys for left and right (see below) |
| `None` | Nothing |

**Button actions** (Click and Long press): `Mute`, `PlayPause`, `NextTrack`, `PreviousTrack`, `Keys` (your own combo), `Run` (open a program, file or web address), `None`.

## 8. Settings file and per-app profiles

All settings live in `%APPDATA%\PowerMateCompanion\settings.json` (paste that into File Explorer's address bar). The easiest way to open it is **Edit settings file…** in the tray menu. The app re-reads the file every time you save it. If the file has a mistake, a tray notification says so and the previous settings stay in use.

**Profiles:** the **first profile is the default**. Every later profile applies while one of its `Apps` is the active window. Use the program's process name without `.exe`; *Task Manager → Details* lists them. A gesture that a profile leaves out gets the built-in default (turn: volume, press and turn: scroll, click: mute, long press: play/pause), not the first profile's setting.

```json
{
  "ReverseDirection": false,
  "LongPressMs": 600,
  "Led": { "Mode": "Volume", "Brightness": 120, "PulseSpeed": 200, "PulseWhenMuted": true },
  "LogInput": false,
  "Profiles": [
    {
      "Name": "Default",
      "Apps": [],
      "Turn":         { "Action": "Volume", "Amount": 2 },
      "PressAndTurn": { "Action": "Scroll", "Amount": 120 },
      "Click":        { "Action": "Mute" },
      "LongPress":    { "Action": "PlayPause" }
    },
    {
      "Name": "Browsers",
      "Apps": ["chrome", "msedge", "firefox"],
      "Turn":         { "Action": "Scroll", "Amount": 120 },
      "PressAndTurn": { "Action": "Zoom", "Amount": 120 },
      "Click":        { "Action": "Keys", "Keys": "Ctrl+T" },
      "LongPress":    { "Action": "Keys", "Keys": "Ctrl+Shift+T" }
    },
    {
      "Name": "Video editor",
      "Apps": ["Resolve", "Premiere Pro"],
      "Turn":         { "Action": "Keys", "KeysLeft": "Left", "KeysRight": "Right" },
      "PressAndTurn": { "Action": "Keys", "KeysLeft": "Shift+Left", "KeysRight": "Shift+Right", "ClicksPerStep": 2 },
      "Click":        { "Action": "Keys", "Keys": "Space" }
    },
    {
      "Name": "Spotify",
      "Apps": ["Spotify"],
      "PressAndTurn": { "Action": "MediaTrack", "ClicksPerStep": 4 },
      "LongPress":    { "Action": "Run", "Command": "https://open.spotify.com" }
    }
  ]
}
```

| Setting | Meaning |
|---|---|
| `ReverseDirection` | `true` swaps clockwise and anticlockwise |
| `LongPressMs` | How long (in milliseconds) a press must be held to count as a long press |
| `Amount` | Volume percent per step (`Volume`), or wheel units (`Scroll`, `Zoom`): 120 is one mouse-wheel notch; try 40 for finer scrolling |
| `ClicksPerStep` | How many knob clicks make one action. Raise it to make the knob less sensitive |
| `Keys`, `KeysLeft`, `KeysRight` | A key, optionally with modifiers `Ctrl`, `Shift`, `Alt`, `Win` joined with `+`, e.g. `Ctrl+Shift+Z`. Key names: letters, digits, `F1`–`F24`, `Left`, `Right`, `Up`, `Down`, `PageUp`, `PageDown`, `Home`, `End`, `Space`, `Enter`, `Escape`, `Tab`, `Delete`, `Back` (Backspace), `MediaPlayPause`, `MediaNextTrack`, `VolumeMute`, and so on |
| `Command` | For `Run`: a program path, a file, or a web address |
| `Led.Mode` | `Volume` (brightness follows volume), `On`, `Off`, or `Pulse` |
| `Led.Brightness` | 0–255, used in `On` mode |
| `Led.PulseSpeed` | 0 (slow) to 510 (fast) |
| `Led.PulseWhenMuted` | Pulse while the sound is muted (in `Volume` mode) |
| `LogInput` | `true` writes every knob movement to the log, for troubleshooting |

## 9. Troubleshooting

**The tray menu says "PowerMate found: needs libusbK driver".**
Windows still has the knob on its mouse driver. Do [step 4](#4-switch-the-powermate-to-the-libusbk-driver-one-time).

**The menu says "PowerMate not found".**
Check the cable, try another USB port, and look in Device Manager under *libusbK USB Devices*. The app keeps looking every two seconds, so it connects as soon as the knob appears.

**Zadig says a restart is required, or the app still shows WinUSB after switching.**
The app had the knob open during the switch. Quit the app, unplug the knob, plug it back in, and start the app again.

**The knob works but the light doesn't.**
The knob is on WinUSB rather than libusbK (the status line says *WinUSB: no light control*). Run Zadig again and choose **libusbK**. (On WinUSB the *Light* menu is greyed out.) Also check that *Light* isn't set to *Off*.

**The light pulses although the sound isn't muted.**
*Light* is set to *Pulse*. Choose *Shows volume level* in the tray menu.

**It doesn't start when I sign in.**
Open Task Scheduler and check that a task named *PowerMateCompanion* exists and that its action points at the exe's current location. If not, untick and re-tick **Start with Windows** in the tray menu.

**"PowerMate Companion is already running".**
Only one copy runs at a time; look for the icon in the tray (behind the **^** arrow).

**Something else.**
Use **Open log** in the tray menu. Setting `"LogInput": true` in the settings records every turn and press as well.

## 10. Uninstalling

1. Untick **Start with Windows** in the tray menu, then choose **Exit**.
2. Delete `PowerMateCompanion.exe`, and the folder `%APPDATA%\PowerMateCompanion` (settings and log).
3. To give the knob back to Windows' own driver: open Device Manager → **libusbK USB Devices** → right-click the PowerMate → **Uninstall device** → tick **Attempt to remove the driver for this device** → **Uninstall**. Unplug the knob and plug it back in. It's a mouse again.

## 11. Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). There are no other dependencies. Run this from the repository folder:

```powershell
dotnet publish PowerMateCompanion -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -p:DebugType=none -o App
```

The app is `App\PowerMateCompanion.exe`.

To get one exe that also runs without the .NET runtime installed (about 115 MB), use `-p:SelfContained=true` instead.

## 12. How it works

Notes for anyone curious or porting this to another platform.

- **USB IDs:** vendor `077D` (Griffin Technology), product `0410`. The device has one interface with one interrupt IN endpoint (`0x81`, max packet size 3, 10 ms interval).
- **Input:** every interrupt packet is one report. Byte 0 bit 0 is the button (1 = pressed). Byte 1 is the rotation since the last report as a signed byte (positive = clockwise; fast turns give values up to about ±10). Read exactly the endpoint's max packet size per transfer, or reports get merged and button releases arrive one packet late.
- **Light:** a vendor control request with `bmRequestType = 0x41` (vendor, host-to-device, recipient *interface*), `bRequest = 0x01`, `wValue` = command, `wIndex` = argument, no data:

  | Command (`wValue`) | Argument (`wIndex`) | Effect |
  |---|---|---|
  | `0x01` | 0–255 | Static brightness |
  | `0x02` | 0 / 1 | Pulse while the computer sleeps |
  | `0x03` | 0 / 1 | Pulse while awake |
  | `0x04` | `(op << 8) \| arg` | Pulse speed: `op` 0 = slower by `arg`, 1 = normal, 2 = faster by `arg` |

  The device stalls requests with any other recipient (`0x40`, `0x42`, `0x43`).
- **Drivers:** the app talks to the knob through libusbK's `libusbK.dll`, which Zadig installs, and falls back to `winusb.dll` without light control.
- **Actions:** volume uses the Windows Core Audio API (`IAudioEndpointVolume`); keys and scrolling use `SendInput`; per-app profiles follow the foreground window's process.

## License

[MIT](LICENSE)
