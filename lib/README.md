# lib 目录依赖说明

本目录是 MPS 解决方案的**唯一第三方依赖来源**。所有 `.csproj` 的 `<HintPath>` 都必须指向本目录，
不得指向 `bin\`、NuGet 缓存、GAC 或其他机器的路径，确保异地部署/离线编译不依赖任何本机环境。

## 强制规则

1. **新增第三方库**：把 dll 直接放进 `lib\`，csproj 用 `<HintPath>..\lib\xxx.dll</HintPath>`（子目录工程用 `..\..\lib\`）。
2. **禁止** `<PackageReference>`（离线环境无法还原）。
3. **禁止** HintPath 指向 `..\SomeProject\bin\Debug\xxx.dll`（构建产物会被清理，且顺序不确定）。
4. **原生 dll**（非托管，如 `libnodave.dll`）：无法通过 `<Reference>` 引入，
   必须在引用它的可执行工程里用 `<None Include="..\lib\xxx.dll"><Link>xxx.dll</Link><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory></None>` 复制到输出目录。
5. 曾因缺失导致异地失败的检查项：运行下面命令应无输出。
   ```
   # 应无输出（所有 HintPath 都指向 lib 且文件存在）
   ```
   历史问题记录：
   - 2026-12：`lib` 曾缺失 28 个 dll（DryIoc/Prism/MaterialDesign/EPPlus/NPOI/Npgsql 等），
     本机靠 NuGet 缓存与 GAC 侥幸编译通过，异地必然启动失败。
   - `libnodave.dll`（原生 C++ 库）曾只手工放在 `bin\Debug`，从未入库，构建不会自动复制。
   - `TestConnect` 曾引用 `..\CATLMESInterface\CatlMesBase\bin\Debug\CatlMesBase.dll`（构建产物）。
   - `ZNJCWebAPI` 的 HintPath 曾写成 `..\lib\`（实际解析到不存在的 `CATLMESInterface\lib\`）。

## 版本锁定

以下版本取自**本机 `MPS.Apps\bin\Debug` 实际编译产物**（即工程原本锁定的版本），
不得随意替换为 NuGet 上更新的版本，避免行为变更。

| 文件 | 程序集版本 | 用途 |
|---|---|---|
| DryIoc.dll | 4.7.7.0 | Prism 的 IoC 容器 |
| Prism.dll / Prism.Wpf.dll / Prism.DryIoc.Wpf.dll | 8.1.97.5141 | MVVM 框架 |
| MaterialDesignColors.dll / MaterialDesignThemes.Wpf.dll | 5.2.0.0 | Material Design 主题（NuGet 包 5.2.1） |
| Microsoft.Xaml.Behaviors.dll | 1.1.0.0 | XAML 行为 |
| EPPlus.dll | 7.4.2.0 | Excel 导出 |
| NPOI.Core / OOXML / OpenXml4Net / OpenXmlFormats.dll | 2.7.2.0 | Office 文档读写 |
| Npgsql.dll | 4.0.6.0 | PostgreSQL 驱动（SqlSugar 通过反射加载） |
| MySql.Data.dll | 8.0.28.0 | MySQL 驱动（SqlSugar 通过反射加载） |
| SqlSugar.dll | 5.1.4.207 | ORM |
| Newtonsoft.Json.dll | 13.0.0.0 | JSON |
| NLog.dll | 4.0.0.0 | 日志落地 |
| SixLabors.Fonts.dll | 1.0.0.0 | 字体处理 |
| Microsoft.IO.RecyclableMemoryStream.dll | 3.0.1.0 | 内存流池 |
| System.ValueTuple / Memory / Buffers / Runtime.CompilerServices.Unsafe / Threading.Tasks.Extensions | 见文件 | 现代 BCL 兼容包 |
| LiveCharts.dll / LiveCharts.Wpf.dll | 0.9.7.0 | 图表 |
| S7.Net.dll | 0.20.0.0 | SIEMENSS7PLUS 协议 |
| libnodave.net.dll + **libnodave.dll（原生）** | 0.0.0.0 / 2013 | SIEMENSS7 协议（ISO-over-TCP） |
| CatlMesBase.dll | 1.0.0.0 | MES 接口基类（TestConnect 引用） |

## 绑定重定向

程序集版本冲突通过 `MPS.Apps\App.config` 的 `<assemblyBinding>` 统一，
新增依赖后请确认 App.config 中是否需要补 `<bindingRedirect>`。
