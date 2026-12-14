---
name: update-dist-after-every-change
description: User requires publishing to the dist folder after every completed code change
metadata:
  node_type: memory
  type: feedback
  originSessionId: 296e1010-3082-4717-bccb-ea8fdbc7dd7e
  modified: 2026-12-14T03:12:57.517Z
---

每次代码修改完成后,都要把构建产物更新到项目的 `dist` 文件夹(运行 `build.cmd`,即 `dotnet publish ... -o dist`),而不只是编译 Debug/Release。

**Why:** 用户直接运行/分发的是 `dist\Glimmer.exe`,只改源码不更新 dist 的话看不到改动。

**How to apply:** 每次功能/修复完成并验证编译通过后,执行 `dotnet publish src\DesktopFX\DesktopFX.csproj -c Release -r win-x64 --self-contained true -o dist`,确认 `dist\Glimmer.exe` 时间戳已更新;若 exe 正被运行导致写入失败,先结束 `Glimmer` 进程再重试。
