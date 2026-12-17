# LauncherIcon

![LauncherIcon Banner](Assets/banner.png)

A lightweight Windows utility (C# / WinForms) to quickly replace an `.exe` file's icon. Built to save time after launcher updates reset the icon back to default.

## Features

- Fast workflow: select an `.exe`, click **Apply**.
- Uses an embedded `.ico` file for consistency.
- Remembers the last selected `.exe` path.

## Build

Requires Windows (x64) and the **.NET SDK**.

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o ./publish
```
portwatch-verify-9lfo5fgqdk3n
