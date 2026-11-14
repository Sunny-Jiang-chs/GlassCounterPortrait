# 离线测试

这些可执行测试直接编译 `src/` 中对应的实际实现。Unity、游戏对象、资源加载、输入和文件存取等边界由 `Shims/` 或测试文件中的受控替身提供；不会启动游戏、写入游戏目录或渲染画面。测试代码与替身不会进入模组 DLL。

安装 **.NET 10 SDK** 后，从工程根目录运行：

```powershell
.\scripts\Test.ps1
```

脚本读取 `local.settings.json` 的 `DotnetPath` 和 `GameDir`，也可显式指定：

```powershell
.\scripts\Test.ps1 -DotnetPath 'C:\Program Files\dotnet\dotnet.exe' -GameDir 'C:\Games\Probably Stolen'
```

Profile 和 Runtime 两组使用游戏安装目录中的 `Newtonsoft.Json.dll`，以验证实际 JSON 序列化行为；仓库不分发该库。其余八组不需要游戏文件，可以单独运行：

```powershell
.\scripts\Test.ps1 -Suite Identity,ConfigReadout,Alpha,Placement,View,Geometry,Floor,GlassCounter
```

测试没有 NuGet 包依赖，`NuGet.Config` 清空外部软件源。脚本先生成本地 SDK 的还原元数据，再编译运行；所有构建输出、日志与本次结果写入 `tmp/tests/`，可以重新生成。

| 测试组 | 编译的实际实现 | 主要覆盖范围 |
| --- | --- | --- |
| Profile | ProfileStore、PortraitProfile、ProfilePersistence | 整包覆盖与后续单图例外顺序、模组隔离、不解析历史键、旧JSON迁移、数值边界、备份恢复、文件失败注入 |
| Runtime | PortraitRuntime、ProfileStore、PortraitProfile | 自动设置即时变化、整包应用与当前图例外、跨模组隔离、归属变化与晚加载、几何失败恢复、退出与换图、进出场、射击期间原生Idle/伤色/隐藏/幸存退出、清理与渲染器所有权 |
| Identity | SpriteIdentity | 注册对象、复制纹理内容归属、同ID别名、跨模组歧义、同名不同对象、启停与晚注册、旧单图缓存独立性 |
| ConfigReadout | AutomaticConfigReadout | 官方设置滑块当前数值、tooltip保留、拖动与重置/应用读数更新、模组窗口隔离和生命周期 |
| Alpha | PortraitContentBounds | 主体透明边界、阴影与离散噪点、旋转/紧密图集、拆分 alpha、读回失败清理 |
| Placement | PortraitAutoPlacement、PortraitProfile | 内置 140% 与自选 125%、只向下移动、半身截边遮挡、头部空间、稳定停靠点、换肤恢复 |
| View | PortraitViewBounds | 窗口范围、布局拒绝、晚加载/换图恢复 |
| Geometry | StoreArtGeometry | 合成透明开口/柜台遮挡、矩形网格、阈值、缓存失效、读回异常与资源清理 |
| Floor | FloorBackdrop | 延迟资源、重试节流、自有材质、换肤图片独立性、场景/资源生命周期 |
| GlassCounter | GlassCounter | 私有局部合成、遮罩隔离、地板与立绘顺序、可见性与资源释放、不读写原柜台 |

默认 Geometry 测试使用程序生成的合成像素。原先用于本机验证的游戏和第三方美化素材均不包含在仓库中。开发者若已合法取得对应 alpha 样本，可显式执行额外检查：

```powershell
.\scripts\Test.ps1 -Suite Geometry -NativeAlphaFolder 'C:\LocalFixtures\native-alpha'
```

该目录需要六个原始字节文件：`Originals-wall.alpha`、`Originals-wall2.alpha`、`Originals-desk.alpha`、`Skin-wall.alpha`、`Skin-wall2.alpha`、`Skin-desk.alpha`。每个文件包含 960 × 540 个 alpha 字节，行顺序从底部到顶部。样本不属于默认测试的依赖，也不应提交到仓库。

这些检查验证分支、算法和资源所有权，不验证 Unity/GPU 的真实合成、Shader、鼠标时序、像素 UI 或所有立绘的视觉效果。模组仍需另行构建和官方扫描；实机兼容性应以游戏中的复现结果为准。
