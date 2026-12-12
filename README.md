# 桌面特效 · DesktopFX

在 Windows 桌面上漂浮雪花、雨滴、樱花、落叶、萤火、星光、气泡,鼠标滑动带流光轨迹。全局点击穿透,不影响正常操作。

单文件 exe,自包含 .NET 运行时,目标机器无需安装任何环境,双击即用(Windows 10/11 x64)。

## 功能

- **36 种主题**:飘雪 / 细雨 / 樱花 / 落叶 / 萤火 / 星光 / 气泡 / 流星 / 彩纸 / 蒲公英 / 光斑 / 星尘 / 余烬 / 银杏 / 冰晶 / 极光 / 蝴蝶 / 烟花 / 银河 / 彩虹 / 水母 / 涟漪 / 星旋 / 霓虹雨 / 雷雨 / 星云 / 彩带 / 流星雨 / 萤火之森 / 云海 / 赛博霓虹 / 水墨 / 星轨 / 数字雨 / 花瓣龙卷 / 云隙光
- **参数可调**:粒子大小、密度、速度、风向(0°–360°)、透明度、帧率上限(30/60/120)
- **鼠标轨迹**:随移动速度生成流光,大小可调;独立开关,关闭"启用特效"后轨迹仍会保留
- **点击特效**:鼠标左/右键按下时在光标处炸开粒子
- **自定义 PNG 粒子**:用自己的图片作为飘落粒子,大小可调;支持主题包导入/导出(`.dfxpack`,内含设置与图片)
- **托盘主题切换**:右键托盘的"主题"子菜单,或 `Ctrl+Alt+1~7` 快速切换
- **夜间定时关闭**:指定时间段内自动暂停全部特效
- **电池省电**:电池供电时帧率上限 30、粒子密度降低
- **主题轮换**:勾选一组主题,按顺序在每次启动 / 每小时 / 每天自动切换
- **界面主题**:设置界面支持深色 / 白色两套配色
- **音乐律动**:WASAPI 回环采集系统声音,按节拍炸开粒子,灵敏度可调
- **桌面光灵**:一只跟随光标的光灵,移动时留下微光,大小可调
- **多显示器**:每块屏可单独开关、覆盖主题、调整密度倍率
- **两种显示模式**
  - 桌面层:特效位于壁纸与桌面图标之间,只在桌面可见(新系统使用 DirectComposition 渲染)
  - 覆盖层:置顶 + 点击穿透,所有窗口上方可见
- **托盘控制**:双击托盘图标打开设置,右键菜单暂停/恢复、退出
- **全局热键**:`Ctrl+Alt+S` 暂停 / 恢复,`Ctrl+Alt+1~9、0` 切换前 10 个主题
- **开机自启**:写入当前用户注册表 Run 项,无需管理员权限
- **全屏自动暂停**:检测全屏游戏 / 视频,自动隐藏特效
- **配置持久化**:`%AppData%\DesktopFX\settings.json`
- **单实例**:重复启动会唤起已运行实例的设置面板

## Windows 11 24H2+ 桌面层说明

从 Windows 11 24H2 开始,微软改成了 "raised desktop" 桌面拓扑:

- `Progman` 带 `WS_EX_NOREDIRECTIONBITMAP`
- `SHELLDLL_DefView`(图标层)变成分层子窗口
- 壁纸 `WorkerW` 变成 `Progman` 的子窗口

传统的 WPF/GDI 分层子窗口在这套拓扑下不再参与 DWM 合成。程序会自动检测,并改用 **DirectComposition + D3D11** 渲染桌面层:

- 在 `Progman` 下创建 `WS_EX_LAYERED` 子窗口;
- z 序位于 `SHELLDLL_DefView`(图标)之后、`WorkerW`(壁纸)之前;
- 把每帧的预乘 Alpha 像素上传到 D3D11 纹理,再拷贝到 DirectComposition 表面提交;
- 窗口完全点击穿透,不影响桌面图标和右键菜单。

如果 DirectComposition 初始化失败(驱动/系统异常),会自动回退到覆盖层,并在托盘提示,不会导致程序不可用。

在 Windows 10 / Windows 11 23H2 及更早版本上,仍然使用原来的 WorkerW 挂载方式。

> 依赖的是未公开的桌面窗口结构,未来 Windows 更新仍可能变化;程序已做失败回退。

## 使用

1. 双击 `DesktopFX.exe`。
2. 首次运行会自动打开设置面板。
3. 调整主题与参数,改动即时生效。
4. 关闭设置面板后程序驻留托盘。

配置目录:`%AppData%\DesktopFX\`(设置面板底部按钮可直接打开)。自定义粒子图片放在 `%AppData%\DesktopFX\particles\`。

主题包是 zip 结构:根目录 `settings.json` + `particles/*.png`。可以在设置面板里导出/导入,也可以直接改后缀为 `.zip` 查看内容。

## 构建

需要 .NET 8 SDK 或更高版本。

```bat
build.cmd
```

或手动:

```bat
dotnet publish src\DesktopFX\DesktopFX.csproj -c Release -r win-x64 --self-contained true -o dist
```

输出 `dist\DesktopFX.exe`(单文件、自包含,约 60–80 MB)。

调试运行:

```bat
dotnet run --project src\DesktopFX\DesktopFX.csproj
```

## 已知限制

- 混合 DPI 多显示器环境下,粒子/轨迹坐标按主显示器 DPI 近似换算,可能有轻微偏移。
- 锁屏、UAC 安全桌面不会显示特效(系统限制)。
- 全屏独占游戏(D3D exclusive)不会显示覆盖层。
- 开机自启记录的是当前 exe 路径,移动程序后需在设置里重新勾选。
- DirectComposition 初始化失败时自动回退覆盖层;桌面层依赖未公开的 Windows 桌面结构,系统大版本更新后可能需要适配。

## 目录结构

```
src/DesktopFX/
  Engine/       粒子引擎、主题定义
  Rendering/    WriteableBitmap 渲染器
  Interop/      Win32 互操作、桌面层检测
  Models/       设置模型与持久化
  Services/     宿主、托盘、自启、单实例
  Windows/      特效窗口、设置窗口
tools/make-icon.ps1   图标生成脚本
```
