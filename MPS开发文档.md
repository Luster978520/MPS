# MPS 上位机开发文档

> CATL MES 上位机（Station Software）· 开发 / 维护参考手册
> 适用版本：V1.x（当前起始 V1.0.0，每次 git 提交构建号 +1，20 进制进位）

---

## 目录
1. [系统概述](#1-系统概述)
2. [解决方案与工程结构](#2-解决方案与工程结构)
3. [技术栈与依赖关系](#3-技术栈与依赖关系)
4. [应用启动与 Prism 组合](#4-应用启动与-prism-组合)
5. [配置系统](#5-配置系统)
6. [日志系统](#6-日志系统)
7. [PLC 通信层（MPS.Tool）](#7-plc-通信层mpstool)
8. [业务层与数据采集管线（MPS.BusinessCore）](#8-业务层与数据采集管线mpsbusinesscore)
9. [MES 接口插件调用](#9-mes-接口插件调用)
10. [数据持久化（SqlSugar + PostgreSQL）](#10-数据持久化sqlsugar--postgresql)
11. [数据库维护与数据生命周期](#11-数据库维护与数据生命周期)
12. [权限模型（RBAC）](#12-权限模型rbac)
13. [多语言机制](#13-多语言机制)
14. [UI 视图 / 模块总览](#14-ui-视图--模块总览)
15. [并发与线程模型](#15-并发与线程模型)
16. [版本号管理与 Git 钩子](#16-版本号管理与-git-钩子)
17. [如何新增一个功能 / 接口 / 业务](#17-如何新增一个功能--接口--业务)
18. [常用文件快速索引](#18-常用文件快速索引)

---

## 1. 系统概述

**MPS（MES 上位机）** 是一套部署在产线工站的 WPF 桌面客户端，核心职责：

1. **采集 PLC 数据**：按"变量表（模块）"组织，周期性轮询西门子 S7 PLC 的 DB 块变量；
2. **业务触发**：监测 PLC 触发信号（StartSignal / UserCardId 等）上升沿，触发对应业务逻辑；
3. **数据收集**：把当前 SFC（模组）下的工艺参数整理成参数集，本地入库（`UploadData` / `LocalData` 热表）；
4. **MES 上传**：通过动态加载的 MES Web Service 插件（SOAP），把参数集批量上传到 CATL MES；
5. **人机界面**：PLC 变量监控、MES 参数配置、数据查询 / 重传、日志、用户权限、系统设置等。

平台约束：**.NET Framework 4.8**、WPF + **Prism（DryIoc）**、**SqlSugar ORM + PostgreSQL**、**NLog**、**MaterialDesign**、**LiveCharts**。

---

## 2. 解决方案与工程结构

解决方案文件：`MPS.sln`。`lib\` 目录统一存放第三方程序集（Prism、DryIoc、NLog、SqlSugar、Npgsql、Newtonsoft.Json、NPOI/EPPlus、LiveCharts、MaterialDesignThemes、libnodave.net 等）。

### 核心工程

| 工程 | 路径 | 角色 |
|---|---|---|
| **MPS.Apps** | `MPS.Apps\` | WPF 主程序（可执行），含全部 View / ViewModel / Converter / App / AppManager / LanguageManager / 权限服务 |
| **MPS.BusinessCore** | `MPS.BusinessCore\` | 业务编排层：`BusinessCore`、`BusinessDic`、`PlcCommunication`、`PnGroupManager`、`VariableTableService`、`MesInterfaceManager` 及 `Business\` 下业务实现 |
| **MPS.Common** | `MPS.Common\` | 底层共享：`DbContext`（SqlSugar）、配置 `SystemConfigManager`、NLog 配置 `LogConfig`、`DiagLog`、`LocalLogReader`、`DatabaseMaintenanceService`、完整 AuthService |
| **MPS.Logger** | `MPS.Logger\` | NLog 薄封装：`ILoggerHelper` / `NLogHelper` / `NLogManager` |
| **MPS.Tool** | `MPS.Tool\` | PLC/通信工具层：`Server` / `Connection` / `Group` / `Tag` / `TagResult` / 协议(`IComProtocol`、`SiemensS7`、`SiemensS7Plus`、`SimulationProtocol`) / `DataConvert` / 枚举(`Enums.cs`) |
| **CatlMesBase** | `CATLMESInterface\CatlMesBase\` | 全部 MES 接口 DLL 的公共基类：`IMesInterface`、`MesInvokeBase`、`MesModel`、`IniFileHelper`、`TxtFile`、`SecureConfigHelper` |
| **TestConnect** | `TestConnect\` | 独立 WinForms 调试工具，用于单独测试 PLC 连通性，**不**被主程序引用 |

### CATLMESInterface 插件工程（约 24 个）

每个插件一个独立类库，对应 CATL MES 的一个 SOAP/端点接口，结构统一：

- 引用 `CatlMesBase`；
- 含 `MesInvoke : MesInvokeBase`，**其命名空间即接口库名**（如 `namespace dataCollectForSfcEx`）——这是 `MesInterfaceManager` 扫描识别的依据；
- 含 `MesDataModel : MesModel` 映射 `MESCFG.ini` 配置节；
- 含生成的 Web References（`.wsdl`、`Reference.cs`）；
- 实现 `GetResult(objs)`（真实 SOAP 调用）与 `GetResultSimulation(objs)`（离线模拟）。

当前插件：`BatchFindWarehouseInventory、`

`cellCustomDCCheck、

DataCollectForResourceInspectTask、

dataCollectForSfcEx、

GetParametricValue、

MHRGetUser、

MachineClose、

MiAssembleAndCollectDataForSfc、

MiAssembleComponentsToSfcs、MiBatchdataCollectForSfc、MiCheckBOMInventory、miCheckInventoryAttributes、miCheckSfcStatusEx、MiCheckShoporderInfo、miFindCustomAndSfcData、MiGetPrintContent、miGetRelabelSfc、miReleaseSfcByOrder、miReleaseSfcWithActivity、MiSFCAttriDataEntry、MiSystemShopOrderRelease、ReleaseSimulationSFC、SfcComplete、ZNJCWebAPI`（`MachineClose`、`ZNJCWebAPI` 在磁盘上存在但未在 .sln 中）。

> 本项目**不使用 Prism Module**：组合完全靠容器注册的导航视图 + 对话框实现，每个导航视图在逻辑上就是一个"模块"。

---

## 3. 技术栈与依赖关系

- 目标框架：**.NET Framework 4.8**（所有工程）。
- MVVM：**Prism 8**（`Prism.DryIoc.Wpf`）— Region 导航 + DialogService + ViewModelLocator。
- ORM：**SqlSugar 5.x**；数据库：**PostgreSQL**（`Npgsql`）。
- 日志：**NLog**。
- UI 库：**MaterialDesignInXamlToolkit**、**LiveCharts**（产能图表）。
- 报表/导出：**NPOI / EPPlus**。
- PLC 通信：**S7NetPlus / libnodave**。

### 依赖方向（自底向上）

```
CATLMESInterface/CatlMesBase ──▶ MPS.Tool ──▶ MPS.Common ──▶ MPS.BusinessCore ──▶ MPS.Apps
                                            └────────────────────────▶ MPS.Logger（横向工具）
```

- `MPS.Apps` → 引用 BusinessCore、Common、Logger、Tool、CatlMesBase；
- `MPS.BusinessCore` → Common、Tool、CatlMesBase + **~19 个 MES 接口工程的静态引用**（`dataCollectForSfcEx` 等）；
- `MPS.Common` → Tool；`MPS.Tool` → `libnodave.net.dll`、`S7.Net.dll`（+ System.Memory/Buffers）；
- `MPS.Logger` → 仅 NLog。

### 关键单例

| 单例 | 访问方式 | 作用 |
|---|---|---|
| `MPS.Common.SystemConfigManager` | `.Instance` | 配置读写 |
| `MPS.Common.DbContext` | 静态 `SqlSugarScope` | 数据库访问 |
| `MPS.BusinessCore.MesInterfaceManager` | `.Instance` | MES 接口发现/调用 |
| `MPS.BusinessCore.PnGroupManager` | `.Instance` | 变量表 / PN / 业务组管理 |
| `MPS.Tool.Server` | `GetInstance()` | PLC 连接与组集合 |
| `MPS.Apps.LanguageManager` | `.Instance` | 多语言 |
| `MPS.Tool.PlcSimulation` / `MPS.BusinessCore.MesSimulation` | 静态 `Enabled` | 仿真开关 |

---

## 4. 应用启动与 Prism 组合

### 启动序列（`MPS.Apps\App.xaml`、`App.xaml.cs`）

1. **`App()` 构造**：提升 `ServicePointManager.DefaultConnectionLimit = 20`，注册全局异常处理。
2. **`RegisterGlobalExceptionHandler()`**：全局禁用右键菜单；挂 3 个全局异常陷阱（`DispatcherUnhandledException`、`TaskScheduler.UnobservedTaskException`、`AppDomain.UnhandledException`），写 `SystemErrorlog\Crash_<ts>.txt` 并平滑退出。
3. **`OnStartup`**：在 Prism 初始化前调用 `LogConfig.InitializeBeforeStartup()`，并**强制关闭** `PlcSimulation.Enabled` 与 `MesSimulation.Enabled`（始终以真实 PLC/MES 启动）。
4. **`CreateShell()`**：先 `StartupGuard`（单实例互斥锁 `Global\MPS.SingleInstance.<proc>`、当前会话进程校验、`StationSettings.AllowedIP` 白名单）；通过后返回 `MainView`。
5. **`RegisterTypes(IContainerRegistry)`**：
   - 注册单例：`ILoggerHelper`、`IEventAggregator`、`IUserActivityMonitor`；
   - `LanguageManager.Instance.Initialize()`；
   - `RegisterForNavigation`：`UserView、LogView、MESCFGView、UploadDataView、PlcTagView、UcOperationView、RoleManagerView、RoleView、AuthMainView、SystemSettingsView`；
   - `RegisterDialog`：`WriteValueDialog、AddPlcTagDialog、BatchAddTagDialog、AddUserDialog、AddRoleManagerDialog、AddRoleView、MenuSelectionDialog、ConfirmDialog、NotificationDialog、CardLoginDialog、TranslationEditorView、BatchSetMesDialog、UploadDataDetailDialog`；
   - 预加载 `MesInterfaceManager.Instance`。
6. **`OnExit`**：停止主 VM 的自动注销计时器。

### 主窗口与导航

- `MainView` 为宿主 `Window`（最大化），含一个 **`ContentRegion`**（`ContentControl`）。
- `Loaded` 时：同步语言下拉 → `MenuRegistrationService.EnsureRegistered()`（写菜单权限表）→ `_vm.InitializeNavigation()`。
- `MainViewModel` 构造 `MenuItems`：`Log / MES / Data / PLC / Operation / User / Settings` 七个菜单。
- `InitializeCoreAsync`（后台线程）：初始化 DB、播种角色（`RoleLevel`）、创建 `AppManager`（触发 BusinessCore → PLC）；之后回 UI 线程刷新设备/数据库状态。
- `NavigateToUserControl(viewName)`：对旧视图调用 `OnNavigatedFrom` → 清空导航历史 → `region.RemoveAll()` → `RequestNavigate` → 导航后 GC。

### 登录

`ShowLoginDialog()` → 弹 `CardLoginDialog`（刷卡登录，PasswordBox 掩码）→ `UserService.Login` → 设置 `AppManager.UserInfo` → 发布 `UserInfoEvent`。自动注销由 `DispatcherTimer` 驱动（`UserSettings.AutoLogoutSeconds`，默认 180s），由 `IUserActivityMonitor` 记录活动。

---

## 5. 配置系统

### 主配置：`Config\SystemConfig.json`

由 `MPS.Common\SystemConfigManager.cs` 管理。首次运行会自动从旧 `BusinessConfig.json` / `MesInterfaces.json` 迁移。

配置节（`MPS.Common\Models\SystemConfig.cs`）：

| 节 | 关键字段 | 说明 |
|---|---|---|
| 根 | `Language`、`AuthSource`、`MesSimulationNgRate` | 语言；登录源（local/MHR）；MES 仿真 NG 率 0–100 |
| `LogSettings` | `MesLogRetentionDays`、`RunLogRetentionDays`、`MesLogPath`(默认 D:\MESLOG)、`RunLogPath`(默认 `<exe>\MPSLogs`)、`MesDataPath`(默认 D:\MESDATA) | 日志/数据落盘路径 |
| `UserSettings` | `AutoLogoutSeconds`(180) | 自动注销 |
| `StationSettings` | `StationName`、`AllowedIP` | 工站名与运行 IP 白名单 |
| `DatabaseSettings` | `DataRetentionDays`(30)、`CleanupMinute`(120)、`BackupPath`、`MigrateTriggerDays`(60)、`DeleteTriggerDays`(120)、`ColdRetentionDays`(90)、`ExportPath` | 数据生命周期 |
| `ShiftSettings` | `MorningShiftStart`(08:00)、`EveningShiftStart`(20:00) | 班次 |
| `BusinessConfigs` | `List<BusinessConfigRow>`：`ConfigFile`、`MesInterfaceLib`、`BusinessType`、`FunctionName`、`Description`，计算属性 `SectionName = FunctionName_Description` | 业务/接口绑定 |

### 运行时 App.config（`MPS.Apps\App.config`）

```xml
<add key="SqlConnectStr" value="PORT=5432; DATABASE=DB; HOST=localhost; PASSWORD=...; USER ID=CATL_Battery" />
<add key="DbType" value="PostgreSQL" />
<add key="LoginByCard" value="false" />
<add key="CardTime" value="10" />
```

`DbContext` 读取 `SqlConnectStr` / `DbType`；`LoginByCard` / `CardTime` 控制刷卡登录。另有 Assembly 绑定重定向。

### MES 接口配置：`MESCFG.ini`

`MesInterfaceManager` 读取当前目录 `MESCFG.ini`，按 `BusinessConfigRow.SectionName` 存取每个接口的 `Url / UserName / PassWord / Site / Operation / Resource / DcGroup / ActivityId` 等；密码读取时自动加解密（`MesInvokeBase.EncryptPlaintextPasswords` + `SecureConfigHelper`）。

### 数据库驱动的配置

- PLC 变量表：DB 表 **`TagDefinition`**（`TagDefEntity`）；
- MES 参数组配置：DB 表 **`MesTagConfig`**（按 Pn / GroupName / TagName）。

---

## 6. 日志系统

两套分层：

**(a) `MPS.Logger`（NLog 规范封装）**
- `ILoggerHelper`（Debug/Info/Warn/Error/Error(ex)/Fatal）；
- `NLogManager.GetLogger(name)`（`ConcurrentDictionary` 缓存）；
- 默认 `nlog.config`：`runlog / meslog / errorlog` 三个文件目标 + console。

**(b) `MPS.Common\LogConfig.cs`（运行时动态配置）**
- `LogConfig.InitializeBeforeStartup()` / `LogConfig.Apply()` 以编程方式重建整套 NLog 配置；
- 在 `LogSettings.RunLogPath`（默认 `<exe>\MPSLogs`）下建 `run / mes / error` 三个子目录；
- Layout：`${longdate}|${level}|${event-properties:item=InterfaceName}|${...ProductID}|${...Code}|${message} ${exception}`。

### 日志落盘位置

| 类型 | 位置（默认） |
|---|---|
| 运行/业务日志 | `<RunLogPath>\run\yyyy-MM\yyyy-MM-dd.log` |
| MES 日志 | `<RunLogPath>\mes\yyyy-MM\...` |
| 错误日志 | `<RunLogPath>\error\yyyy-MM\...` |
| 崩溃日志 | `<exe>\SystemErrorlog\Crash_<ts>.txt` |
| 临时诊断 | `<basedir>\DiagUpload.log`（`MPS.Common\DiagLog.cs`） |
| MES 调用报文 | `D:\MESLOG\...`（`CatlMesBase\TxtFile` 逐条追加） |

### 三条通道严格分流（强制规范）

三类日志**互不交叉**，任何新增代码都必须遵守：

| 通道 | logger | 级别 | 只收纳 |
|---|---|---|---|
| 运行日志 `run` | `runLogger` | Info | **全部流程信息**：收到触发信号、写 PLC 变量、耗时统计、连接状态变化、加载配置等 |
| MES 日志 `mes` | `mesLogger` | Info | **只收纳调用 MES 接口的信息**：接口名、上传结果、错误码 |
| 错误日志 `error` | `errorLogger` | Error / Fatal | **只收纳报错信息**：连接失败、轮询异常、加载失败、变量缺失、维护任务告警 |

**约束细则**

1. 运行日志**不得**出现报错信息，也**不得**出现 MES 接口调用细节。
2. MES 日志**不得**出现流程信息（如耗时统计、PLC 变量写入）。
3. 错误日志**不得**出现正常流程信息。
4. **禁止在 `LogConfig` 中配置任何指向文件目标的 `"*"` 通配规则**。NLog 的 `"*"` 会匹配具名 logger（`runLogger`/`mesLogger`/`errorLogger`），导致重复写入并破坏分流。历史上曾配置 `new LoggingRule("*", LogLevel.Warn, LogLevel.Fatal, runlog)`，正是把报错写进运行日志的根因。
5. 业务代码**不得**自行用 `LogManager.GetCurrentClassLogger()` 或裸 NLog logger 写文件（其 logger 名不属于三条专用通道）。必须统一经 `DbContext.Info / MesInfo / Error`（及其 K 系列）落盘，由方法选择正确通道。

**写入方法对照**

| 用途 | 平文本方法 | key + 参数方法 |
|---|---|---|
| 流程信息 → 运行日志 | `DbContext.Info(...)` | `DbContext.InfoK(...)` |
| MES 接口调用 → MES 日志 | `DbContext.MesInfo(...)` | `DbContext.MesInfoK(...)` |
| 报错信息 → 错误日志 | `DbContext.Error(...)` | `DbContext.ErrorK(...)` |

读取入口 `LocalLogReader.ReadLogs(...)` 解析成 `LogModel`，并在 UI 经 `LogLocalizer`/`LanguageManager.TranslateLogMessage` 做日志反向翻译。

---

## 7. PLC 通信层（MPS.Tool）

### 对象模型与层级

| 类 | 说明 |
|---|---|
| `IComProtocol` | PLC 设备抽象：`Connected / Connect() / ReadBytes / WriteBytes / WriteBit` |
| `Server` | **单例**，线程安全持有 `Connections` / `Groups`，`GetConnection(...)` 按 IP 去重复用 |
| `Connection` | 一个 PLC 设备端点：持有 `IComProtocol`、有序 `List<Tag>`、把连续地址打包为 `Interpreter` 块 |
| `Group` | 一个**变量表（模块）**：由 `List<TagDefinition>`（DB `TagDefinition` 表）构建，映射标签名→PLC 地址 |
| `Tag` | 单个 PLC 变量：`Dbnr / StartAddress / DataLength / DataType / DataBit` + 可变 `TagResult` |
| `TagResult` | 最近一次读数，`INotifyPropertyChanged`（可被 UI 订阅） |
| `TagDefinition` | DTO，镜像 `TagDefinition` 表行：`GroupName/TagName/Protocol/IP/DataType/DbNumber/StartAddress/Length/Bit/Remark` |

### S7 协议实现

通过 `TagDefinition.Protocol` 按标签选择：

| 协议 | 库 | 说明 |
|---|---|---|
| `SIEMENSS7` | libnodave | 原生 ISO-over-TCP，Socket `IP:102`，daveInterface/daveConnection（rack0,slot1），失败自动 `connectPLC` |
| `SIEMENSS7PLUS` | S7.Net Plus 0.20.0（`lib\S7.Net.dll`） | 默认 `S7CpuType.S71200`，rack0/slot1；依赖 System.Memory/System.Buffers，须由 `App.config` 的 bindingRedirect 滚动到 lib 提供的 4.0.5.0 |

**协议选择优先级**：`PlcProtocolMode.Protocol`（系统设置 → PLC 通信协议，存 SystemConfig.json `StationSettings.PlcProtocol`）优先于变量表 `TagDefinition.Protocol`；该开关可在系统设置中一键切换所有变量的连接方式，保存后立即重建 PLC 通信。

`Group` 构造时若 `PlcSimulation.Enabled` → 用 `SimulationProtocol`（内存 64KB/DB 缓冲，恒连通）。

### 读取循环（每连接一线程）

- `Group` 构造对每个不同 IP 的 `Connection` `Task.Factory.StartNew(conn.Run, LongRunning)`；
- `Connection.Run`：约 **30ms** 一轮，`ReadTags()` 对每个 `Interpreter` 做整块同步读取；`busy` 标志防止两个循环抢占同一连接（超时 500ms 让渡）；
- `Interpreter` 把同 DB、地址跨度 ≤ **210 字节**的连续标签打包成一块网络读取；
- `Interpreter.GetResult` 按各标签切片 + `DataConvert.GetTagValue` 解析（失败整块标 `Available=false`）；
- `DataConvert`（`MPS.Tool\TagHelper.cs`）：**GBK 编码**字符串、**大端序**字节、S7 风格 STRING（byte0 最大长度、byte1 实际长度），支持 `DataType` 枚举 NONE/BIT/BYTE/INT/UINT/DINT/UDINT/REAL/LREAL/STRING/DTL/CHARARRAY。

### 通信事件中枢（MPS.BusinessCore\PlcCommunication.cs）

构造时扫描所有标签按命名归类：

- 含 `StartSignal` → **triggers**（业务触发，上升沿）；
- 含 `HeartBeat` → **heartBeats**（心跳，每秒翻转写入）；
- 含 `UserCardId` → **cardId**（刷卡 → 用户身份）。

两线程：
1. `PlcTagMonitor()`（约 50ms）：检测连接/断开、初始化首次触发值快照、比较上升沿后触发 `PlcTriggerChanged` / `UserChanged`；
2. `PlcCommonTag()`（约 100ms）：每秒翻转并写入心跳标签。

`Shutdown()` 取消令牌停止两线程，防止重建时线程泄漏。

---

## 8. 业务层与数据采集管线（MPS.BusinessCore）

### 业务抽象

- `IPlcInProcess`：`Group PlcGroup`、`void Execute(Group group)`、`ActionChanged` / `ErrorOccured`。
- `PlcInProgressBase`：子类核心的基类，提供回写 PLC 的辅助方法：
  - `WriteResult(int)` → 写 `ResCode` 标签；
  - `WriteResult(key, object)` → 写任意命名标签并拼 `"key:value,"`（状态日志）；
  - `WriteFinishSignal(bool)` → 翻转 `FinishSignal` 标签（通知 PLC 完成）。
- `BusinessLock`：按 `GroupName` 的 `SemaphoreSlim(1,1)` 可重入保护；占用超过 `ForceUnlockSeconds`(30s) 强制释放，防止上次调用卡死。

### 编排：`BusinessCore` / `BusinessDic`

- `BusinessCore` 构建 `BusinessDic`、创建 `PlcCommunication`、订阅 `PlcTriggerChanged` / `UserChanged`，**用 `ThreadPool.QueueUserWorkItem` 分发业务**，全部异常被捕获避免逃逸到 `UnobservedTaskException` 崩溃。
- `TriggerChanged`：上升沿 → `BusinessDic.ProcessDics[GroupName]` 取 `IPlcInProcess` → `Execute`。
- `BusinessDic.Initialize()`：遍历 `SystemConfigManager.Config.BusinessConfigs`，`groupName = Path.GetFileNameWithoutExtension(ConfigFile)`，从 `PnGroupManager` 取 `Group`，实例化业务对象并注册进 `ProcessDics` / `PlcGroups`。
- `BusinessCore.RebuildPlcCommunication()`：停连 → `RefreshAllGroups()` → `BusinessDic.Reload()` → 重建 `PlcCommunication`。

### 旗舰采集类：`PlcProcessDataCollectForSfcEx`

`Execute(Group group)` 完整管线（由 `DataRequest` 上升沿触发）：

1. **应答**：`WriteTag("In_Requestprocess", true)`，日志"收到出站开始信号"。
2. **读 SFC**：`group.GetTag("SFC")`；缺失 → `OnTagNullError` + `ResCode=30001`；空 → 30001。
3. **解析 PN**：`Invoke("MiFindCustomData",[sfc])` → `[code,msg,pn]`；失败/空 PN → 对应 ResCode。
4. **加载配置**：`MesTagConfig.Where(Pn==pn && GroupName==group.GroupName)`；无 → 30002。
5. **逐项处理**（每条 `cfg`）：
   - 取标签值；缺失/null → `hasError`；
   - `cfg.IsChecked`：按 `LowerLimit/UpperLimit` 校验，超限 → `hasError`；
   - `cfg.IsUpload` → 加入 `allUploadParams`（`UploadParameterItem{ name=MesName, type=((ParameterDataType)cfg.MesDataType).ToString(), value, upperLimit, lowerLimit, isCheck=cfg.IsChecked }`）；否则加入 `allLocalParams`。
6. **守卫**：`hasError` → `WriteResult(30001)` 返回。
7. **按数据组上传**：`uploadGroups = ...GroupBy(DataGroup)`；每组 `BuildMachineParametricList` → `Invoke(接口,[SFC,paramList])`；失败继续（各组独立）。
8. **本地 CSV**：写 `MesDataPath\{sfc}_{yyyyMMdd-HHmmssfff}.csv`（UTF-8 BOM，自有清单）。
9. **落库**：`allUploadParams` 有值 → `Insertable<UploadData>{...}.AS("UploadData")`；`allLocalParams` 有值 → `.AS("LocalData")`。**一次执行在对应热表写一行**，整批参数以 JSON 字符串存入 `UploadDataValue`（jsonb）。
10. **完成**：`WriteTag("ResCode", resultCode)`、`WriteTag("In_Requestprocess", false)`、`MesInfo(...)`。

### 第二业务类：`PlcProcessGetMHRUsers`

由 `UserCardId` 变化触发。按 `LoginBy`：
- **MHR 模式**：`MHRUser` 表最新 `updatetime` 跨班次（08:00/20:00）或超 12h → `Invoke("GetMHRUser",[cardID])` 解析 JSON → 整表替换 `MHRUser`；再按 `card_id` 查出 `WorkId` / `AccessLevel` 写回 PLC。未知用户 → `AccessLevel=7`。
- **本地模式**：遍历 `User`，`VerifyPassword(cardID, salt, hash)`（SHA-256），写 `EmployeeId→WorkId`、`RoleLevel→AccessLevel`。

---

## 9. MES 接口插件调用

### 插件基类：`CatlMesBase\MesInvokeBase`

- `IMesInterface`：`GetResult(List<object>)` + `GetResultSimulation(List<object>)`。
- 构造 `(configfile, SectionName, interfaceName, paramsConfigFile="")`，用 `MesModel` 读 `MESCFG.ini` 节，建 `TxtFile` 日志（`MesLogPath`，默认 D:\MESLOG）。
- `EncryptPlaintextPasswords`：幂等迁移加密 INI 敏感键。
- 默认模拟 `GetResultSimulation` 返回 `[0, "校验成功(模拟)", objs[0], null]`；`SimulateVerdict()` 依 `MesSimulationNgRate` 掷随机判定。

### 动态发现/加载：`MesInterfaceManager`

`LoadMesInterfaceTypes()` **惰性/选择性**加载（非全 bin 扫描）：
1. 读 `BusinessConfigs`，收集去重 `MesInterfaceLib`；
2. `FindInterfaceDll`：找 `lib.dll` → `lib\bin\Debug\*.dll` → `CATLMESInterface\{lib}\bin\Debug`；
3. `GetOrLoadAssembly`：**按简单名复用 AppDomain 已加载程序集**（规避"加载上下文 LoadNeither 重复类型导致无法强制转换"）；失败 `LoadFrom`；
4. `RegisterInvokeTypes`：扫描类名恰为 `"MesInvoke"`、可赋给 `MesInvokeBase` 的具体类，按**命名空间**登记；
5. 引用加载核心成功即返回，否则回退递归扫描 `bin\Debug\*.dll`。

### 调用入口

```csharp
// Invoke —— 中心调度
var mesInvoke = GetMesInvoke(interfaceName);
if (bMesSimulation) { result = mesInvoke.GetResultSimulation(inputs); /* NG 率改写 */ }
else                { result = mesInvoke.GetResult(inputs); }
```

- `GetMesInvoke(interfaceName)`：按 `BusinessConfigRow.SectionName.Contains(interfaceName)` → 读 `MesInterfaceLib` → `Activator.CreateInstance(type, mesCfgPath, sectionName, description, "")`。**`SectionName` 即 INI 配置节**。
- `BuildMachineParametricList(interfaceName, List<Tuple<name,value,dataTypeInt>>)`：在接口程序集内动态构造 `List<machineIntegrationParametricData>`（核心不能静态引用插件，故反射 `name/value/dataType` 枚举），为出站上传提供参数列表。
- `InitPropertyDictionary` / `ScanAllAvailableLibs` / `ReloadBusinessConfigs` / `DeleteMesCfgSection` 等辅助。

### 示例插件：`dataCollectForSfcEx`

`GetResult([sfc, List<machineIntegrationParametricData>])` 构造 `sfcDcExRequest`（site/operation/…/parametricDataArray）→ 设 `webservice.Url/Timeout/Credentials`（来自 INI `MesDataModel`）→ `webservice.dataCollectForSfcEx(request)` → 返回 `[retCode, errMsg, sfc, datas]`。`GetResultSimulation` 构建同请求后返回 `SimulateVerdict()` 元组。

> `MPS.Apps` 的"重新上传"也走 `dataCollectForSfcEx` 风格：`MesInterfaceManager.BuildMachineParametricList`（避免 `List<object>→List<machineIntegrationParametricData>` 的强转异常）。

---

## 10. 数据持久化（SqlSugar + PostgreSQL）

### `DbContext`

- `SqlSugarScope` 单例，双检锁初始化；连接串/DbType 取自 `App.config`；
- `IsAutoCloseConnection=true`、`IsAutoRemoveDataCache=true`、`InitKeyType=Attribute`；
- **Code-First** `InitTables<T>` 创建：`User, Role, Menu, RoleMenu, UserRole, RoleManage, UserOperationLog, UploadData, MHRUser, MesTagConfig, TagDefEntity`；
- `CodeFirst.As<UploadData>("LocalData")` 额外创建一张与 `UploadData` 同构的表 **`LocalData`**（上传热表 / 本地热表）；
- 建表后做幂等 Schema 迁移：`UploadDataValue→jsonb`、删弃列 `UploadDataName/UploadDataType/IsReupload`；`u_operation_log` 补 `Level` 列；
- 播种：默认管理员 `Firstadmin`/`123456`（仅当无 Admin 时）、角色与角色-菜单关系。

### 表与命名约定

**一律使用小写表名**（`SugarTable` 覆盖 PascalCase）。

| 模型类 | 表名 | 说明 |
|---|---|---|
| `UploadData` | `UploadData`（及别名 `LocalData`） | 上传/本地参数热表 |
| `UserOperationLog` | `u_operation_log` | 操作日志 |
| `MHRUser` | `MHRUser` | 刷卡用户（sql snake_case 列） |
| `MesTagConfig` | `MesTagConfig` | MES 参数组配置 |
| `TagDefEntity` | `TagDefinition` | 变量表 |

**列名约定**：PostgreSQL 对小写不加引号的标识符会转小写。C# 侧 PascalCase 默认列名（如 `UploadDataValue`）在 PG 会存为小写 `uploaddatavalue`；原始维护 SQL 中刻意用引号显式限定 `"Time"` / `"UploadDataValue"`，并在 `information_schema` 检查用全小写。

### `UploadData` 实体（参数存储）

- 主键 `ID`（自增）、`SFC`(30)、`InterfaceName`(50)、`StationName`(20)、`UploadDataValue`（`[jsonb, IsJson]` JSON 数组）、`Time`（默认 `CURRENT_TIMESTAMP`）。
- 内嵌 `UploadParameterItem`：`name / type / value / upperLimit / lowerLimit / isCheck` + 计算 `TypeDisplay`（把遗留整型类型 ID 归一为枚举名）。
- `GetParameters()` 健壮反序列化：兼容 `[...]` 或 jsonb 包裹后的 `"[...]"` 两种形式，返回 `List<UploadParameterItem>`。

---

## 11. 数据库维护与数据生命周期

`MPS.Common\DatabaseMaintenanceService.cs` 保证存储有界：

| 方法 | 作用 |
|---|---|
| `ArchiveOldData / ArchiveTable` | 把热表旧行迁入 `uploaddata_history` / `localdata_history`（INSERT SELECT + DELETE，单事务，自动建历史表） |
| `PerformDataLifecycle`（驱动） | ① `MigrateHotToCold`：热表最旧行超过 `MigrateTriggerDays` 后，把早于 `DataRetentionDays` 的行迁冷；② `DeleteExpiredCold`：把冷表早于 `ColdRetentionDays` 的行导出到 `ExportPath`，**导出成功才删**（否则中止并报警 `DataLifecycleAlert`） |
| `BackupDatabase` | `DbMaintenance.BackupDataBase` + 清旧日志 / 回收磁盘空间检查 |

由 `AppManager` 的 `DispatcherTimer`（30 分钟）在 `Task.Run` 后台触发（受 `DatabaseSettings.CleanupMinute` 周期控制）。

---

## 12. 权限模型（RBAC）

### 角色

`MPS.Tool\Enums.cs`：`RoleLevel { PRDOP=1, PRDTL=2, PE=3, ME=4, Admin=5 }`。启动时 `InitializeRoles` 在 DB 播种角色/默认关系：Admin 管理全部；ME/PE 管理 PRDTL/PRDOP；PRDTL 管理 PRDOP；默认账户 `Firstadmin/123456`（自建首个 Admin 后删除）。

### 表

`User、Role、Menu、RoleMenu、UserRole、RoleManage`（RBAC 六表）+ `UserOperationLog`。

### 页面权限

- `PermissionAwareViewModelBase`：订阅 `UserInfoEvent`（弱引用），用户变化自动刷新全部 `Can*` 属性。
- `HasPermission(elementName)`：按 `PageName = 类名去 ViewModel 加 View`（如 `PlcTagView`）查 `PermissionService`；**Admin 与 `Firstadmin` 全过**。
- `PermissionKeys`（`MPS.Common\AuthService`）枚举各页面元素名（添加用户、删除用户、编辑管理菜单、保存、新增变量表、添加Tag、EditAllTag、重新上传 等）。
- 按钮通过 `CanXxx` 绑定属性控制可用/隐显。典型：`UserView` 添加/删除/导出/导入用户；`PlcTagView` 新增变量表、添加/编辑/删除/导入/导出 Tag、编辑 Tag 全部、保存 MES、导入/导出 MES、新增/删除项目。

### 登录源

`AuthSource`: `local`（本地 `User` 表，SHA-256）或 `MHR`（联网 `MHRUser` 表 + `GetMHRUser` 接口）。登录成功后写 `UserOperationLog(Operation.Login)`。

---

## 13. 多语言机制

- `MPS.Apps\LanguageManager.cs` 单例，扫描 `Resources/Languages/*.xaml`；
- 内置 6 语言：zh-CN / en-US / es / id / hu / de，各配国旗图；
- **XAML**：`{Binding [App_Title], Source={x:Static lang:LanguageManager.Instance}}`；
- **代码**：`LanguageManager.Instance["Key"]` / `.L("Key", args)`；
- 切换：`SwitchLanguage(code)` → 持久化 `SystemConfig.json.Language` → 全量 `PropertyChanged` + `LanguageChanged` 事件（**免重启生效**）；
- **热编辑**：`TranslationEditorView`（系统设置→常规→语言编辑器）读写 XAML 文件，`SetTranslation` 内存+回写，即时生效；
- **日志反向翻译**：`LogLocalizer` + `TranslateLogMessage` 把中文日志片段按当前语言显示。

> ⚠️ **DataGridColumn 表头绑定陷阱**：`DataGridColumn` 不参与逻辑树、不继承 DataContext。表头要么用 `Source={x:Static lang:LanguageManager.Instance}`，要么用 `{Binding DataContext.Xxx, RelativeSource={RelativeSource AncestorType=UserControl}}` 指向 ViewModel 属性。

---

## 14. UI 视图 / 模块总览

| 菜单 | 视图 | ViewModel |
|---|---|---|
| Log 交互日志 | `LogView` | `LogViewModel` |
| MES 设置 | `MESCFGView` | `MESCFGViewModel` |
| Data 数据查询 | `UploadDataView` | `UploadDataViewModel` |
| PLC 变量监控 | `PlcTagView` | `PlcTagViewModel` |
| Operation 操作记录 | `UcOperationView` | `UcOperationViewModel` |
| User 用户管理 | `AuthMainView`（内含 User/Role/RoleManager 三页签） | `User\AuthMainViewModel` 等 |
| Settings 系统设置 | `SystemSettingsView` | `SystemSettingsViewModel` |

对话框：`CardLoginDialog`、`NotificationDialog`、`ConfirmDialog`、`AddPlcTagDialog`、`BatchAddTagDialog`、`BatchSetMesDialog`、`WriteValueDialog`、`UploadDataDetailDialog`、`AddUserDialog`、`MenuSelectionDialog`、`AddRoleManagerDialog`、`AddRoleView`、`TranslationEditorView`。

UI 刷新约定：`PlcTagViewModel` 订阅 `tag.Result.PropertyChanged` 并 `Dispatcher.BeginInvoke` 回 UI；`LogViewModel`/`UploadDataViewModel` 用 `DispatcherTimer` 轮询（2s/3s），并以 DB `ProgressInfoChange` 事件节流重查。

---

## 15. 并发与线程模型

1. **每 IP 一线程轮询**（`Connection.Run`）：约 30ms 批量读；`busy` + 500ms 让渡防抢占；`CancellationToken` 停止。组重建时旧循环有 500ms 释放窗口。
2. **两监控线程**（`PlcCommunication`）：`PlcTagMonitor` ~50ms、`PlcCommonTag`（心跳）~100ms；`Shutdown()` 取消。
3. **ThreadPool 分发业务**（`BusinessCore`）：全部异常本地捕获，绝不逃逸到 `UnobservedTaskException`（否则进程崩溃）。
4. **`BusinessLock` 可重入保护**：按组 `SemaphoreSlim(1,1)`，超 30s 强制解锁。
5. **`Server` / `Connection` 并发**：列表 `lock(_gate)`、`TagGroups` `lock(locker)` 快照。
6. **单写 ORM**：所有写走 `DbContext.GetInstance()`；批量用 `UseTran` 原子。
7. **UI 线程**：PLC 值桥接、对话框、设置应用均 `Dispatcher.Invoke/BeginInvoke`；维护任务在 `Task.Run` 后台并回 UI 弹窗。

---

## 16. 版本号管理与 Git 钩子

### 规则

- 版本 = `major.minor.build`（`MPS.Apps\Version.txt`）；
- **每次编译不再自增**——构建不触碰版本；
- **每次 `git commit` 由 pre-commit 钩子自增**：`build + 1`；
- **20 进制进位**：`build` 达 20 → `build` 归 0、`minor + 1`（如 `1.0.19 → 1.1.0`）。

### 实现

- `MPS.Apps\update_version.ps1`（已入库，可追溯）：读 `Version.txt` → `build++` → 进位判定 → 写回 `Version.txt` 并重新生成 `MPS.Apps\Properties\VersionInfo.cs` 的 `ProductVersion`。
- `.git\hooks\pre-commit`（本地钩子，git 不跟踪）：调脚本 + `git add Version.txt` + `git add VersionInfo.cs`，使新版本随提交入库。
- UI 展示：`MainViewModel` 界面用 `$"V{VersionInfo.ProductVersion}"` 显示软件版本（状态栏）。
- 另一个既有钩子 `commit-msg`：总提交数每满 100 打一个 `v{N}.0` 标签（互不影响）。

---

## 17. 如何新增一个功能 / 接口 / 业务

### 新增一个 MES 接口插件

1. 在 `CATLMESInterface\` 建类库 `MyInterface`，引用 `CatlMesBase`，添加 WSDL Web Reference（指向 CATL MES 端点）。
2. 写 `MesInvoke : MesInvokeBase`（命名空间 = `MyInterface`），实现 `GetResult` / `GetResultSimulation`；`MesDataModel : MesModel` 定义 INI 配置键。
3. 生成 DLL（输出到 `lib` 或自身 `bin\Debug`）。
4. 在 `SystemConfig.json` 的 `BusinessConfigs` 加一行：`MesInterfaceLib = MyInterface`、`BusinessType`、`FunctionName`、`Description`；首次进入 MES设置页自动建 `MESCFG.ini` 节并填 `Url/UserName/PassWord...`。

### 新增一个 PLC 业务（数据采集类）

1. 在 `MPS.BusinessCore\Business\General\` 新建类继承 `PlcInProgressBase`，实现 `Execute(Group)`。
2. 用 `group.GetTag(...)` 取值、`WriteTag("ResCode"/"In_Requestprocess", ...)` 回写 PLC、`mesMgr.Invoke(...)` 调 MES、`DbContext.Insertable(...).AS("UploadData"/"LocalData")` 落库。
3. 在 `SystemConfig.json` 的 `BusinessConfigs` 配 `BusinessType`（该类名），并准备同名变量表（`ConfigFile` 基名 = 变量表组名），`MesTagConfig` 里配好参数组。
4. 重建 PLC 通信或重启使 `BusinessDic.Initialize()` 生效。

### 新增一个界面（页面）

1. `Views\` 建 `XxxView.xaml(.cs)`，`ViewModels\` 建 `XxxViewModel`（记得继承 `PermissionAwareViewModelBase` 以支持权限）。
2. 在 `App.xaml.cs` `RegisterTypes` 加 `containerRegistry.RegisterForNavigation<XxxView, XxxViewModel>()`（如涉及对话框再加 `RegisterDialog`）。
3. 在 `MainViewModel.InitializeMenu` 加菜单项，语言文件加 `Menu_Xxx` 词条。
4. 需要权限控制则加 `CanXxx` 属性 + `PermissionKeys` 元素名。

---

## 18. 常用文件快速索引

| 关注点 | 文件 |
|---|---|
| 应用启动/DI | `MPS.Apps\App.xaml(.cs)`、`AppManager.cs` |
| 主窗/导航/登录 | `MPS.Apps\Views\MainView.xaml(.cs)`、`ViewModels\MainViewModel.cs` |
| 多语言 | `MPS.Apps\LanguageManager.cs` |
| 数据查询/重传/导出 | `MPS.Apps\Views\UploadDataView.xaml(.cs)`、`ViewModels\UploadDataViewModel.cs` |
| 详情弹窗 | `MPS.Apps\Views\UploadDataDetailDialog.xaml`、`ViewModels\UploadDataDetailDialogViewModel.cs` |
| PLC 变量监控/MES配置 | `MPS.Apps\Views\PlcTagView.xaml(.cs)`、`ViewModels\PlcTagViewModel.cs` |
| 日志/实时上传 | `MPS.Apps\Views\LogView.xaml(.cs)`、`ViewModels\LogViewModel.cs` |
| 系统设置 | `ViewModels\SystemSettingsViewModel.cs` |
| PLC 通信中枢 | `MPS.BusinessCore\PlcCommunication.cs`、`PlcCommArgs.cs` |
| 变量表/PN 管理 | `MPS.BusinessCore\PnGroupManager.cs`、`VariableTableService.cs` |
| MES 接口管理 | `MPS.BusinessCore\MesInterfaceManager.cs`、`MesSimulation.cs` |
| 业务编排 | `MPS.BusinessCore\Business\BusinessCore.cs`、`BusinessDic.cs`、`IPlcInProcess.cs`、`PlcInProgressBase.cs`、`BusinessLock.cs` |
| SFC 采集管线 | `MPS.BusinessCore\Business\General\PlcProcessDataCollectForSfcEx.cs` |
| 刷卡用户下载 | `MPS.BusinessCore\Business\General\PlcProcessGetMHRUsers.cs` |
| PLC 原语 | `MPS.Tool\Server.cs`、`Connection.cs`、`Group.cs`、`Tag.cs`、`TagResult.cs`、`TagDefinition.cs`、`TagHelper.cs` |
| S7 协议 | `MPS.Tool\SiemensS7.cs`、`SiemensS7Plus.cs`、`IComProtocol.cs`、`SimulationProtocol.cs`、`PlcSimulation.cs` |
| DB 访问 | `MPS.Common\DataContext\DbContext.cs` |
| 参数模型/热表 | `MPS.Common\Models\UploadData.cs` |
| 系统配置 | `MPS.Common\Models\SystemConfig.cs`、`SystemConfigManager.cs` |
| 数据生命周期 | `MPS.Common\DatabaseMaintenanceService.cs` |
| 变量表实体/MES配置实体 | `MPS.Common\AuthService\Model\TagDefEntity.cs`、`MesTagConfig.cs` |
| MES 插件基类 | `CATLMESInterface\CatlMesBase\MesInvokeBase.cs`、`IMesInterface.cs`、`MesModel.cs` |
| 示例插件 | `CATLMESInterface\dataCollectForSfcEx\MesInvoke.cs`、`MesDataModel.cs` |
| 版本管理 | `MPS.Apps\update_version.ps1`、`Version.txt`、`Properties\VersionInfo.cs`、`.git\hooks\pre-commit` |