# My Hardware Gallery · معرض أجهزتي

A compact Windows tray app that shows what is connected to your PC and how much battery each wireless piece has — gamepads, mice, keyboards, headsets, cameras, disks and USB hubs — as tidy cards or on a 3D shelf, in English or Arabic.

<div dir="rtl" align="right">

**معرض أجهزتي** أداة صغيرة تسكن شريط مهام ويندوز وتعرض ما هو موصول بحاسبك وحالة بطاريته: ذراع التحكم، الفأرة، لوحة المفاتيح، السماعة، الكاميرا، الأقراص، وموزعات USB — بطاقاتٍ مرتبة أو على رف ثلاثي الأبعاد، بالعربية أو الإنجليزية.

النقر الأيسر على أيقونة الشريط يفتح النافذة، والنقر الأيمن يفتح القائمة. تبويبات حسب نوع الجهاز مع «الكل» و«غير متصلة» و«المخفية»، ومرشّح «إظهار المخفية» في إعدادات الأجهزة يضع علامة **[مخفي]** بجانب كل جهاز مخفي. لكل جهاز إعداداته: الاسم، الأيقونة، الصورة، حد التنبيه، الكتم، الإخفاء، السجل، التعريف والبرنامج الثابت، فحص تحديث السائق، وروابط الصفحات الرسمية.

لا قياس ولا حساب ولا رفع. تُكتب الإعدادات في `HKCU\Software\MyHardwareGallery`، وتُحفظ الصور والذاكرة المؤقتة في `%LOCALAPPDATA%\MyHardwareGallery`، ولا يخرج التطبيق إلى الشبكة إلا عند طلبك.

</div>

## Screenshots

| English | العربية |
| --- | --- |
| ![My Hardware Gallery — 3D shelf, English](docs/main-en.png) | ![معرض أجهزتي — الرف ثلاثي الأبعاد](docs/main-ar.png) |
| ![Per-device settings with the hidden filter](docs/devices-en.png) | ![إعدادات الأجهزة مع مرشّح المخفية](docs/devices-ar.png) |
| ![Options](docs/options-en.png) | ![الخيارات](docs/options-ar.png) |

## What it does

### One window, two rooms
- **Cards** — a scrollable list of every piece, grouped with the online devices first and a “Not connected” section underneath. Each card carries the device picture, name, bus, state or battery gauge, plus **Details** and **Windows settings** actions.
- **3D shelf** — the same devices standing on a wooden case, drawn with WPF's 3D renderer and lit per row. Drag a piece to turn it, scroll the case when it holds more than one row.
- A segmented switch flips between the two rooms and remembers the choice.

### Tabs and rooms
- **All**, one tab per kind of hardware (pads, mice, keys, audio, cameras, disks, scanners, hubs, other), plus **Offline** and **Hidden**.
- The *Hidden* tab appears only while something is hidden, so it never promises an empty room.

### Tray
- **Right click** — the menu, grouped by device, with a line per device and each device's own icon.
- **Left click** — opens the window.
- The tray icon can follow one chosen device, or fall back to the live device with the lowest battery; style and tooltip lines are configurable.
- Hidden devices leave the tray too: menu rows, tooltip, and follower target.

### Per-device settings
- Name shown, icon or picture, alert threshold, mute alerts, hide the device, show it in the tooltip.
- History: name Windows reported, last seen, sample count, and a battery trend line.

### Firmware, drivers and pages
- Identity read from PnP: VID/PID, instance path, reported name, firmware revision and driver version/date.
- A Windows Update driver check run on demand.
- Verified official links (product page, support, updater) per known model, plus a website you set yourself for any device.
- Picture bar: import a file, paste a link, or fetch the maker's own picture; automatic import only from the maker's verified page, with a retry cool-off.

### 3D shelf artwork
- Product pictures are turned into stand-up cutouts on the shelf; the chip under each piece follows the picture's shape.
- Import your own picture, page link or **OBJ/STL** model, and rotate pieces by dragging.

### Alerts
- Low-battery alert with a threshold you choose, optional sound, repeat delay, quiet hours and charging start/stop events.
- Connect/disconnect announcements with a grace time, so a controller that sleeps is not reported as removed.

### Hidden devices
- Hide one device from its own dialog, or tick several cards in the window and hide them in one action.
- **Show hidden** filter in Per-device settings, with a `[hidden]` tag on every hidden row, so the list stays usable when the hidden set is large.
- Restore any device from the Hidden tab.

### Options
- Tray icon style, tooltip lines, count rows with no percentage, sort order, card spacing, column count, scan interval.
- Notification source (the device's own picture), card/notice style, motion, connect/disconnect, departure grace, charging events, repeat low alerts, sound, quiet hours.
- History on/off, optional online name lookup, language, theme (follows Windows, or fixed), start with Windows.

### Look and feel
- Arabic UI with full RTL layout; English UI is left-to-right.
- Dark and light themes follow Windows live, with a manual override.
- Per-monitor DPI aware; sizes are kept in 96-dpi units so the window keeps its footprint on 150 % and 300 % monitors.
- Single instance, no UAC prompt, no NuGet packages — only what Windows and .NET already carry.

## Where the readings come from

- **Xbox wireless controllers** — the Windows GIP battery report, the same number the Xbox Accessories app shows.
- **ROG Raikiri** — the power log written by Armoury Crate (command 10200); it is the only real percentage for that pad. The wired row wins over the dongle row when both exist. The dongle alone does not push a value.
- **Other peripherals** — the battery report the device itself exposes over HID. Devices without a gauge show their connected/offline state, driver and firmware instead.
- **Presence** — device arrival/removal events plus a periodic scan. Receiver slots do not raise a Windows event, so a short poll covers them.

Honest limits: a sleeping Xbox pad exposes no battery to any app, and a device that never publishes a gauge cannot be given an invented percentage.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/) to build; the app targets `net10.0-windows10.0.19041.0` with WPF + WinForms.

## Build and run

```sh
dotnet build src/MyHardwareGallery/MyHardwareGallery.csproj -c Release
```

The executable lands in `src/MyHardwareGallery/bin/Release/net10.0-windows10.0.19041.0/MyHardwareGallery.exe`.

For a folder you can copy elsewhere:

```sh
dotnet publish src/MyHardwareGallery/MyHardwareGallery.csproj -c Release -r win-x64 --self-contained true
```

There are no NuGet dependencies. No prebuilt binaries are committed to this repository.

## Project layout

```
src/MyHardwareGallery/
  MyHardwareGallery.csproj   project file (WinForms + WPF, .NET 10)
  Program.cs                 the whole app: tray, window, dialogs, device reads, stores
  Relief3D.cs                the 3D renderer used by the shelf
  app.ico                    application icon
  Logos.png                  logo used by the About page and notices
docs/                        screenshots used above
```

## Local data and privacy

- No telemetry, no account, no background upload.
- Settings and per-device choices: `HKCU\Software\MyHardwareGallery`.
- Cache (device pictures, lookup results, history): `%LOCALAPPDATA%\MyHardwareGallery`.
- The app only goes online when you ask it to: fetch a maker's picture, look up an unknown model (switch in Options), check a driver through Windows Update, or open a link.

## License

MIT — see [LICENSE](LICENSE).

## Author

BoFawzi — [bofawzi.blogspot.com](https://bofawzi.blogspot.com)
