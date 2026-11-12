# 玻璃柜台 · GlassCounterPortrait

《深空当铺 / Probably Stolen》的显示增强模组，作者 **SunnyJ**，当前源码版本 **0.1.5**。

把客人面前的小柜台改成玻璃，补上后方与走廊衔接的地面，并让玩家在原版顾客视窗中调整每张立绘的大小和位置。

[Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3837715835) · [玩家说明](PLAYER_README.md) · [实现与兼容范围](docs/DESIGN.md) · [MIT 许可证](LICENSE)

## 功能

- **小柜台玻璃化**：保留灰绿像素风的厚边、切边与反光。玩家侧大柜台保持原样，只维护这一版本。
- **地面补景**：在玻璃后方原本没有绘制的区域补上暗紫灰地面，与原走廊下沿连接。
- **自动摆放**：未手动调整的立绘默认放大到 140%，根据主体透明边界向下摆放，尽量把半身图截边藏到大柜台后，减少逐张初始化的负担。
- **按图微调**：打开顶部顾客视窗后，用滚轮缩放、左键拖动、右键退出。侧栏可拖动，提供“恢复自动适配”和“原图大小”。
- **退出后继续生效**：调整用于正常营业及进出场显示，并按实际立绘保存；复用同一张图的客人共用设置，手动设置优先于自动摆放。
- **同布局换肤兼容**：0.1.5 按实际画布和透明区域识别场景布局，支持只替换外观的同布局店铺美化，不依赖原图名称。

本模组不附带人物立绘，也不会补画人物原图中没有的部分。自动摆放是构图启发式，特殊立绘仍可手动调整。

## 使用

推荐通过上方工坊页面订阅。游戏中启用“玻璃柜台”后，未设置的立绘会自动适配；只有需要微调时才打开顾客视窗。

手动安装时，把完整的 `glass_counter_portrait` 文件夹放入游戏的 `Mods` 目录。应包含 `GlassCounterPortrait.dll`、`manifest.xml`、`README.md` 和 `Textures/customer_floor.png`，不能只复制 DLL。本地 `Mods` 中的同 ID 副本会覆盖工坊订阅版，更新时请确认实际使用的副本。

## 从源码构建

需要 Windows、PowerShell 7、已安装的游戏，以及包含 Roslyn 的 .NET SDK。项目构建直接引用游戏自身的 Managed 程序集，不下载或分发游戏库。CPU 测试的 SDK 要求见 [测试说明](tests/README.md)。

1. 克隆仓库并进入目录。
2. 复制配置样例，填写自己安装游戏和 .NET 的路径：

   ```powershell
   Copy-Item local.settings.example.json local.settings.json
   ```

3. 构建并调用安装游戏中的官方扫描器：

   ```powershell
   pwsh -File ./build.ps1
   ```

也可以不创建本机配置，直接传入路径：

```powershell
pwsh -File ./build.ps1 -GameDir '你的游戏安装目录' -DotnetPath '你的 dotnet.exe 路径'
```

候选运行目录为 `tmp/runtime/OutsideOnly/glass_counter_portrait/`，构建与扫描记录位于 `tmp/build/OutsideOnly/`。`tmp` 只用于中间产物；需要长期保留的安装包可另存到 `dist/`。两者均不纳入 Git。

构建不会安装模组或启动游戏。默认扫描整个候选目录，并拒绝未声明或已弃用能力。`-SkipScan` 仅供分步开发，分发前仍应对最终运行目录执行 `scripts/Scan.ps1`。`-Variant OutsideOnly` 保留兼容；旧的 `Both` 内外透明版已停止维护，构建会拒绝该选项。

## 测试与验证

```powershell
pwsh -File ./scripts/Test.ps1
```

测试编译实际生产代码，并以受控替身模拟 Unity 和游戏边界，覆盖立绘偏好与保存失败恢复、显示生命周期、主体范围、自动摆放、窗口范围、场景几何及地面补景。测试入口、依赖和可选本机素材检查见 [tests/README.md](tests/README.md)。测试源码、替身及输出不进入模组 DLL。

CPU 测试和官方扫描不能代替游戏内验收。当前目标为 Steam build `26525552` / `VERSION 100-Rev13`，清单匹配 `Application.version = 0.46D`。游戏升级后需要重新核对原版顾客视窗、场景布局和扫描器接口。

## 兼容边界

- 已针对《阿梓店铺美化》0.1.26 的同布局换肤修复，并获得作者本机使用反馈。
- 改变窗口开口、柜台遮挡几何、原生对象位置或使用特殊 Shader 的场景需要单独适配。无法确认布局时，自动摆放和补景保守回退，手动记录继续保留。
- 本项目只对原版顾客视窗的 `Update` 输入路径作一处 Harmony 补丁；同样接管该输入或替换小柜台图层的模组可能发生冲突。
- 对《更大的柜台》0.1.5 的静态核对未发现直接共享的补丁目标或渲染对象，但尚不能据此保证任意模组组合都兼容。

反馈问题时请提供游戏版本、本模组版本、相关模组名称和复现步骤。公开日志前请移除个人路径和账户信息。

## 开发结构

| 路径 | 内容 |
| --- | --- |
| `src/Core.cs` | 官方模组生命周期和顾客视窗输入接点 |
| `src/PortraitRuntime.cs` | 显示绑定、编辑输入与状态恢复 |
| `src/Profiles/`、`src/Infrastructure/` | 按图偏好、稳定图像身份、官方数据文件持久化 |
| `src/Visuals/` | 玻璃、补景、主体与场景几何测量、自动摆放 |
| `src/UI/` | 游戏风格的侧栏控件 |
| `Textures/` | 自带的地面补绘 |
| `scripts/`、`tests/` | 构建检查与可复现 CPU 测试 |

## 许可与致谢

源码按 **MIT** 开源，署名 **SunnyJ**。欢迎修改、分发和提交改进，使用时请保留许可及版权声明。

本作品基于「何小鲁框架」创作。框架作者：BiliBili **何小鲁**。游戏、第三方立绘和依赖库的权利不包含在本项目的 MIT 授权中。地面使用 AI 辅助补绘；详情见 [CREDITS.md](CREDITS.md) 与 [美术说明](docs/ART.md)。
