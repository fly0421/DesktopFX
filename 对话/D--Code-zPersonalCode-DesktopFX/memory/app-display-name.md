---
name: app-display-name
description: "应用显示名已定为“拾光桌”,但 exe 文件名/程序集/配置目录保留 DesktopFX 以兼容"
metadata:
  node_type: memory
  type: project
  originSessionId: 296e1010-3082-4717-bccb-ea8fdbc7dd7e
  modified: 2026-12-14T03:13:00.470Z
---

2026-12-14 用户把应用显示名定为「拾光桌」,英文名定为「Glimmer」。UI 标题、托盘提示、气泡通知、弹窗、README 和 exe 文件属性(ProductName/FileDescription)使用“拾光桌”;exe 文件名和程序集名已改为 `Glimmer`。为了保留已有配置,配置目录仍是 `%AppData%\DesktopFX`,主题包扩展名仍是 `.dfxpack`,命名空间仍是 DesktopFX,开机自启注册表值名仍是 DesktopFX。

**Why:** 用户明确选了中英文名并要求 exe 改成英文;配置目录/注册表值名保持不变可以无缝保留设置和自启逻辑。

**How to apply:** 以后新增用户可见文案用“拾光桌”,构建产物是 `dist\Glimmer.exe`;不要擅自改配置目录或命名空间。若再改英文名,同步改 AssemblyName、README、build.cmd 和 dist 产物名。
