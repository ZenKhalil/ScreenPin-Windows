# ScreenPin

ScreenPin captures the same screen area each time you need a screenshot. Save named regions with exact pixel coordinates and export them as PNG files.

## Getting started

Download **ScreenPin.exe** from [Releases](https://github.com/ZenKhalil/ScreenPin-Windows/releases) and run it on Windows 10 or 11 with .NET Framework 4.8 or later. Choose an area on screen, give it a name and select **Save preset**. Click **Capture PNG** or press **Ctrl + Shift + F8** while ScreenPin is open.

The default destination is your Pictures folder under `ScreenPin`. Settings live in `%LOCALAPPDATA%\ScreenPin\settings.xml`. Presets use physical desktop pixels, so check their placement after rearranging monitors.

## Capture shapes

Choose Rectangle, Square, Circle or Freeform, then **Edit on screen**. Drag inside a shape to move it or drag a corner to resize. Freeform accepts a traced outline. Circle and freeform captures have transparent backgrounds. Choose **Done** to return to the studio.

## Square lock and shortcuts

Square mode keeps both sides equal throughout a resize. To convert an existing rectangle, use **Lock to square** in the editor. **Change shortcut** checks availability with Windows before saving. If another global binding owns the keys, your previous shortcut stays active. Shortcuts handled inside individual programs may still overlap.

## Build

From a Windows PowerShell prompt in this directory, run:

```powershell
.\build.ps1
```

The script uses the installed .NET Framework C# compiler and writes `ScreenPin.exe` in this directory.

## Project history

This repository rebuilds the existing [ScreenPin releases](https://github.com/ZenKhalil/ScreenPin/releases) in stages. Its commit dates record when each rebuild milestone was verified and published.
