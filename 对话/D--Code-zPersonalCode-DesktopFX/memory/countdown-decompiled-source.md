---
name: countdown-decompiled-source
description: countdown.exe 反编译源码的位置、构建方式和已修复问题
metadata:
  node_type: memory
  type: project
  originSessionId: a10feeec-9cec-4a0b-baca-b5bd39c3d4db
  modified: 2026-12-13T02:09:19.488Z
---

用户在桌面上的 `countdown.exe` 是自己早期写的 .NET Framework 4.7.2 WPF + Prism 程序。2026-12-13 已用 dnSpy 6.1.8(BAML→XAML)反编译还原到 `C:\Users\_TKW_\Desktop\countdown_src\src\countdown`;依赖 DLL 在 `countdown_src\libs`。

- 构建:`countdown_src\build.cmd`(VS 2022 MSBuild)
- 运行:`countdown_src\run.cmd`
- 原 `countdown.exe` 启动崩溃原因:`MainView` 读 `D:\countdown\hue.txt`,文件不存在时返回 null,`ColorConverter.ConvertFromString(null)` 抛 NRE。重建源码已用 `AppPaths` + `ParseThemeColor` 修复。
- 数据目录优先 `D:\countdown`,不存在时回退 `%AppData%\countdown`。
- 详细说明见 `countdown_src\README.md`。

**Why:** 用户希望继续优化这个旧程序,后续会话需要知道源码位置和已做过哪些改动。
**How to apply:** 继续改 bug 时直接在 `countdown_src\src\countdown` 修改并重新构建;不要把该工程和 DesktopFX 仓库混在一起。
