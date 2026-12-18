# LauncherIcon

![LauncherIcon Banner](Assets/banner.png)

A lightweight Windows utility (C# / WinForms) designed to replace the game icon shown when launching from different runners with a bolder GTA VI-style icon. Built to save time after launcher updates reset the icon back to default.

## Features

- **Easy and fast to use:** Select the `.exe` file and click **Apply**.
- **Embedded icon:** Includes an optimized `.ico` file built directly into the app to avoid compatibility or resolution issues.
- **Remembers the last path:** Automatically saves the location of the last modified `.exe` to save even more time after each update.
- **Lightweight:** Compiled into a single executable file of approximately 340 KB.

## Instructions

**Tested with Vodka:**
1. Run **LauncherIcon**.
2. Open the installation folder of the runner you are using (for example, **Vodka**).
3. Select the game's `.exe` (`vodka.exe`) — **not** the launcher `.exe` (`vodka-launcher`).
4. Click **Apply** and you're done.

Works similarly for other `.exe` targets across different launchers.

## Build

Requires Windows (x64) and the **.NET SDK**.

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o ./publish
