# MPS 项目学习计划

[继续上课](PROGRESS.md) · [教学方式](TEACHING.md) · [问答与错题](REVIEW.md) · [项目开发文档](../MPS开发文档.md) · [返回首页](../README.md)

每周 5 天，每天约 1.5–2 小时，共 40 天。这里的「天」表示学习单元，可以分多次对话完成。先讲解，一次给出整组问题，集中作答后统一批改、分析薄弱点并补讲。按整天勾选，课内的小项单独记录。提前读过的内容，后续到对应周再结合实际案例复习和验证。

## 8 周计划表

| 周次 | 主题 | 验收目标 |
|---|---|---|
| [第 1 周](#week1) | 工程与启动 | 画出从 Main 到主窗口的调用顺序，指出业务对象在哪里创建。 |
| [第 2 周](#week2) | WPF 与 MVVM | 独立做一个条码输入页，让命令读取输入并显示校验结果。 |
| [第 3 周](#week3) | 配置与数据库 | 给定一个模拟条码，能关联配置、日志和数据库记录。 |
| [第 4 周](#week4) | PLC 通信 | 沿着一个模拟变量追踪从地址、类型转换到业务读取和结果回写的过程。 |
| [第 5 周](#week5) | 核心业务流程 | 从模拟触发开始，独立讲清业务选择、采集、保存和结果回写。 |
| [第 6 周](#week6) | MES 接口与插件 | 用模拟报文解释参数从哪里来、发往哪个接口，以及如何解析返回结果。 |
| [第 7 周](#week7) | 并发与问题排查 | 针对一条故障现象，能给出证据、定位步骤和复测方法。 |
| [第 8 周](#week8) | 模拟工站实战 | 独立完成模组电压检测工站，用模拟值验证正常与异常流程。 |

## 每日清单

实际项目启动时会关闭 PLC 与 MES 模拟开关。实操使用隔离练习副本、模拟设备和测试库，先核实运行配置。

<a name="week1"></a>

### 第 1 周　工程与启动

开发文档第 1–5、18 章

- [x] **第 1 天　认识解决方案与项目引用**　画出主程序、业务层和通信层的引用方向，写下各自生成的文件名。（MPS.sln · MPS.Apps.csproj）
- [x] **第 2 天　跟读 WPF 启动流程**　从生成的 Main() 追到 CreateShell()，解释日志初始化为什么放在基类调用前。（App.g.cs · App.xaml.cs）
- [x] **第 3 天　读懂 AppManager 单例**　模拟两个线程首次获取对象，解释 lock 的作用和日志页为什么用 TryGetInstance()。（AppManager.cs · LogViewModel.cs）
  - [x] 第一轮自测和批改，复查构造函数、单例和线程安全。
  - [x] 第二轮自测和批改，跟读 BusinessCore、BusinessDic、PlcCommunication。
  - [x] [第三次课堂检验](D03-TESTS.md#test3) 83 分。复查对象共享，跟读 BusinessDic 如何按组名查找业务。
  - [x] [第四次课堂检验](D03-TESTS.md#test4) 84 分。用学生和工站示例练习 List、Dictionary、共享引用与按组名去重。
  - [x] 完成第 7 行组名改为 OP60 的变式练习，复查集合数量和对象关系。
  - [x] 结合 IPlcInProcess、PlcInProgressBase 和两个具体业务类，解释同一句 Execute(group) 如何进入不同实现。
- [x] **第 4 天　用 Prism 创建主窗口**　[已完成 · 78 → 63 → 91 → 85 分，课后 74 分](PROGRESS.md#d04-review)　写出 MainView 需要的构造参数，对照 RegisterTypes 和 Resolve 解释容器如何提供依赖。（App.xaml.cs · MainView.xaml.cs）
- [x] **第 5 天　复盘启动与退出顺序**　[已完成 · 79 → 86 → 98 分](PROGRESS.md#d05-review)　分两列标出 UI 线程与后台任务。再找出重复启动时的返回点、退出时的通信清理位置。（App.xaml.cs · MainViewModel.cs）

<a name="week2"></a>

### 第 2 周　WPF 与 MVVM

开发文档第 12–14 章

- [ ] **第 6 天　读懂主窗口布局**　[进行中 · 第一组四题待答](PROGRESS.md#next)　用草图标出菜单、内容区和状态栏，在 XAML 里找到对应的 Grid 和共享样式。（MainView.xaml · App.xaml）
- [ ] **第 7 天　追踪数据绑定**　挑一个显示值，从 Binding 反查 DataContext、ViewModel 属性和最初赋值的位置。（MainView.xaml · MainViewModel.cs）
- [ ] **第 8 天　让属性变化显示在界面上**　在练习项目中使用 SetProperty 更新结果文字，比较触发和省略属性通知时的现象。（BindableBase · SetProperty）
- [ ] **第 9 天　用命令校验条码**　把按钮绑定到 DelegateCommand，传入字符串，分别测试空白和有效条码。（ICommand · DelegateCommand）
- [ ] **第 10 天　跟踪菜单导航**　从一次菜单点击追到目标区域和页面。记录导航名、注册位置和目标 View。（LayoutRegistry · IRegionManager）

<a name="week3"></a>

### 第 3 周　配置与数据库

开发文档第 5、6、10、11 章

- [ ] **第 11 天　追踪配置项**　选择 PlcProtocol，记录配置文件、读取位置、默认值和应用时机。（SystemConfigManager · StationSettings）
- [ ] **第 12 天　练习 JSON 和 XML**　把模拟工艺参数序列化为 JSON 再还原，对比 XML 中的字段名称和类型。（Newtonsoft.Json · XML）
- [ ] **第 13 天　从日志定位源码**　找出一条示例日志的关键字和写入位置，解释运行目录变化为何可能影响日志路径。（LogConfig · NLog · LocalLogReader）
- [ ] **第 14 天　按条码查询数据**　在练习库中按条码和时间段查询，核对上传数据和本地记录各保留了哪些字段。（PostgreSQL · UploadData · LocalData）
- [ ] **第 15 天　用 C# 操作练习库**　在独立测试库完成一条数据的增、查、改、删，标记真正执行 SQL 的那一行。（DbContext · SqlSugar）

<a name="week4"></a>

### 第 4 周　PLC 通信

开发文档第 7 章 · 上位机交互时序说明

- [ ] **第 16 天　读懂 PLC 地址和数据类型**　以示例 DB100.DBD20 为起点，说明偏移、长度和类型为什么都要核对。（S7 · DB 块 · BOOL / INT / REAL）
- [ ] **第 17 天　整理通信对象的关系**　画出一台模拟 PLC、一个变量组和三个 Tag，标注每个对象的职责。（Server · Connection · Group · Tag）
- [ ] **第 18 天　比较协议实现**　找出协议选择入口，解释同一个读取动作如何交给不同协议。用模拟值核对数据转换。（IComProtocol · SimulationProtocol · DataConvert）
- [ ] **第 19 天　跟踪轮询和数据变化**　标注轮询启动、读取结果、变化通知和断线处理位置，记录一次模拟变化。（PlcCommunication.cs · VariableTableService.cs）
- [ ] **第 20 天　画出一次握手**　用模拟信号复现请求、处理中、结果回写和复位，检查失败分支是否也能结束。（WriteTag · 交互时序说明）

<a name="week5"></a>

### 第 5 周　核心业务流程

开发文档第 8 章

- [ ] **第 21 天　跟踪业务初始化**　从管理对象的构造函数进入 BusinessCore，列出创建的主要对象和配置来源。（AppManager.cs · BusinessCore.cs）
- [ ] **第 22 天　查找工站对应的业务类**　选一个变量组，找出它匹配哪个业务对象，以及匹配失败时会发生什么。（BusinessDic.cs · 变量表）
- [ ] **第 23 天　比较接口与基类**　列出接口约定、基类公共逻辑和子类重写的内容，解释 Execute 由谁调用。（IPlcInProcess.cs · PlcInProgressBase.cs）
- [ ] **第 24 天　追踪一次数据采集**　沿 Execute 记录条码、工艺值、上传集合和本地集合。画出正常与提前返回两条路径。（PlcProcessDataCollectForSfcEx.cs）
- [ ] **第 25 天　比较不同工站的互锁**　对照通用与加热业务，说明两个请求同时到达时哪些资源需要互斥访问。（BusinessLock.cs · General · Heating）

<a name="week6"></a>

### 第 6 周　MES 接口与插件

开发文档第 9 章

- [ ] **第 26 天　认识 MES 和 SOAP**　在一份模拟请求里标出条码、资源、工序和数据收集组，对比 HTTP JSON 请求。（SFC · Resource · Operation · DC Group）
- [ ] **第 27 天　阅读接口公共基类**　找出接口输入、输出和基类提供的公共处理。写下一次成功和一次失败的结果。（CatlMesBase · IMesInterface · MesInvokeBase）
- [ ] **第 28 天　追踪插件加载与调用**　从程序集解析注册走到插件预加载，再追踪接口名如何选中具体实现。（MesInterfaceManager.cs · Invoke）
- [ ] **第 29 天　对比两种接口**　比较状态校验和数据采集的输入结构、返回字段及失败处理。（miCheckSfcStatusEx · dataCollectForSfcEx）
- [ ] **第 30 天　模拟新增一个工艺参数**　逐项核对模拟 PLC 值、参数名、请求报文、本地记录和响应。区分请求已生成与服务端已接收。（上传参数集合 · SOAP 请求与响应）

<a name="week7"></a>

### 第 7 周　并发与问题排查

开发文档第 15、16 章

- [ ] **第 31 天　区分线程与任务**　标出两条后台初始化路径。记录调用先后与完成先后可能有哪些差异。（Thread · Task.Run · 线程池）
- [ ] **第 32 天　排查界面卡顿**　在练习项目模拟耗时读取，用 await 和 Dispatcher 更新界面，记录卡顿与跨线程访问的区别。（async / await · Dispatcher）
- [ ] **第 33 天　验证并发和重复触发**　用两个模拟任务访问共享对象，对比加锁前后构造次数，区分对象创建和业务互锁。（lock · BusinessLock）
- [ ] **第 34 天　复现超时与异常**　模拟接口超时，核对日志、结果码和 finally 中的清理动作，确认下次触发能继续。（try / catch / finally · 超时）
- [ ] **第 35 天　完成一份排查记录**　选取 DLL 未更新或重复上传场景，附上模块路径、调用堆栈、日志证据和复测结论。（Visual Studio · 模块 · 调用堆栈）

<a name="week8"></a>

### 第 8 周　模拟工站实战

开发文档第 17 章 · 独立练习副本

- [ ] **第 36 天　定义模拟变量组**　列出触发、条码、电压、温度、处理中和结果码，标注类型、读写方向及初始值。（模拟 PLC · 变量表）
- [ ] **第 37 天　编写并注册检测业务**　建立检测类，让模拟触发找到对应的 Execute 方法。记录首次进入和复位行为。（BusinessDic · Execute）
- [ ] **第 38 天　校验并保存测试数据**　自行约定练习阈值，测试边界值、空条码和无效数据，用条码查回测试记录。（规则校验 · 测试数据库）
- [ ] **第 39 天　模拟 MES 返回**　构造成功、业务拒绝和超时三种响应，校对本地记录与模拟 PLC 结果。（模拟服务 · 响应映射）
- [ ] **第 40 天　验收完整工站**　展示结果与日志，复测正常、NG、超时和重复触发，保存时序图和每个用例的结果。（WPF · 日志 · 交互时序图）
