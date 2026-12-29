# MPS 学习进度

**第 1 周 · 第 4 课已完成**　｜　已完成 4 / 40 天（10%）

> **新窗口请沿用整组教学。** 先用简体中文讲清原理和 MPS 项目代码，再在同一条回复里发完多道大题和相关小问。等我集中回答后，统一批改、评分，结合多题证据分析薄弱点，针对性补讲并给出一组变式题。讲解中间不用停下来等我逐个回答。手机和电脑都按这个节奏进行。

> **每轮主动同步。** 先读 GitHub 上的最新进度，回复前将本轮 MPS 学习变化按[同步说明](TEACHING.md#sync)写回学习文档。保留其他窗口的更新，只记学习摘要，不上传聊天原文。核对后给出提交链接。无变化或写入失败时如实说明。

**[继续作答 · 第 4 课课后练习](#next)**　｜　[详细教学方式](TEACHING.md)

第四课已完成，第四组 85 分。已能说明 Prism 创建主窗口的过程。课后两题巩固接口成员与字段更新，批改后接第 5 课启动与退出流程。

[40 天清单](PLAN.md) · [检验与批改记录](D03-TESTS.md) · [集合复习](REVIEW.md#collections) · [手机使用说明](../README.md)

<a name="next"></a>

## 第 4 课 · Prism 依赖注入

### 第四组批改 · 85/100 · 第 4 课完成

| 小题 | 得分 | 依据 |
|---|---:|---|
| 1.1 | 10/10 | IScanner 声明了 Scan，运行时执行 Scanner.Scan。 |
| 1.2 | 3/10 | 声明类型与实际类型判断正确，但 IScanner 未声明 Calibrate，直接调用编译失败（CS1061）。 |
| 1.3 | 10/10 | 模式匹配成功，device 和 s 指向同一个 Scanner，执行校准。 |
| 1.4 | 10/10 | 第一种写法按半角标点可用。第二种补分号，可简写成 (s as Scanner)?.Calibrate()。 |
| 2.1 | 15/15 | current 使用 B，_vm 仍引用 A。改变属性值不会自动重写另一个字段。 |
| 2.2 | 17/25 | 更新字段和空条件调用思路正确。DataContext 是属性，不能当类型名（CS0246）。dc? as 写法无效（CS1525）。 |
| 2.3 | 20/20 | 能解释注册、主窗口解析和构造注入。Prism 在进入构造函数体前提供 IRegionManager，活动监控服务是另一条注册。 |

**补讲**　能否直接调用先查变量声明类型的成员。对象的实际类型决定接口调用的具体实现。模拟 Loaded 要求每次更新字段，写成：

```csharp
_vm = DataContext as MainViewModel;
_vm?.InitializeNavigation();
```

独立 C# 示例验证了切换到 B 时只调用 B，空值和不兼容类型均清空字段且跳过调用。未运行 MPS。对照[实际构造函数和 Loaded](../MPS.Apps/Views/Layout/MainView.xaml.cs#L19)，原项目在构造时取值。

### 第 4 课课后练习 · 两题待答（100 分）

集中批改后接第 5 课。以下代码均为模拟示例，按普通 C# 规则判断，无扩展方法。

**一（40 分）** 假设有以下类型和局部变量。

```csharp
interface ILog { void Write(); }
class FileLog : ILog
{
    public void Write() { }
    public void Flush() { }
}
// 方法内
ILog log = new FileLog();
var copy = log;
```

独立判断 A、B、C 能否编译并说明理由（各 10 分）。再用 is 写出安全调用 Flush 的代码，要求 log 为空或是其他实现时跳过（10 分）。

```csharp
log.Write();                 // A
copy.Flush();                // B
(log as FileLog)?.Flush();   // C
```

**二（60 分）** 模拟窗口中，PanelVM 是类，Refresh() 只记录调用。字段 _panel 初始指向 A。两次 Loaded 按顺序发生，第一次 DataContext 是新 PanelVM 对象 B，第二次是字符串，期间无其他字段赋值。

```csharp
if (DataContext is PanelVM current)
    _panel = current;
_panel?.Refresh();
```

逐次写出 _panel 指向谁、调用谁的 Refresh（每次 15 分）。改写为两行代码，保证上下文为空或不兼容时清空字段且不调用（20 分）。说明原代码在第二次加载时为何出现该结果（10 分）。

### 第三组批改 · 91/100

- 一 39/40（18+11+10）。三组编译时类型和实际类型全部正确。x、z 共享实例，共两个 Reader。x 不能直接调用 Reset 的准确理由是 IReader 未声明 Reset，接口可以声明方法。额外尝试的转换语法需修正。
- 二 52/60（10+18+14+10）。第 3 行读乙，引用表全对，第 5 行打印乙未明确写出。原程序 ReferenceEquals 为 False。Loaded 中重新读取并判空的思路正确，但混用了 as 与 is，不能编译。题设没有说明 Prism 预先赋过值。
- 类型推断与对象追踪明显进步。补讲：`var current = DataContext as StationVM; current?.Start();` 或 `if (DataContext is StationVM current) current.Start();`。局部变量不会更新同名或其他字段。

### 第四组 · 已批改（100 分）

**一（40 分）** IScanner 只声明 void Scan()，Scanner 实现它且另有公开实例方法 Calibrate()。给定 IScanner s = new Scanner(); 独立判断下列各行能否编译并说明理由（每行 10 分）。再将 C 改成使用 as 的安全调用，要求 s 为空或指向其他实现时跳过（10 分）。

```csharp
s.Scan();                                   // A
s.Calibrate();                              // B
if (s is Scanner device) device.Calibrate(); // C
```

**二（60 分）** 假设 Prism 能解析 MainView，唯一构造函数为 MainView(IRegionManager region)。模拟 Loaded 代码如下，_vm 是 MainViewModel 字段，最初指向旧对象 A，DataContext 当前指向新对象 B，两者都是 MainViewModel，InitializeNavigation() 不改引用。

```csharp
if (DataContext is MainViewModel current)
    current.InitializeNavigation();
```

调用谁？之后 _vm 指向谁（15 分）？改写为每次 Loaded 都更新 _vm，若上下文为空或类型不符，清空旧引用且不调用导航（25 分）。结合 MPS 的 RegisterTypes、Container.Resolve<MainView>() 和构造函数，解释 region 何时由谁提供，是否来自 IUserActivityMonitor 的注册（20 分）。

### 第二组批改 · 63/100

- 一 23/30（18+0+5）。A、B 编译失败，C 缺注册导致运行时解析失败，D 能提供 Reader 所以成功。C、D 缺理由。p 为 Page，var 是编译时类型推断。参数声明 IReader，实际 Reader。
- 二 33/40（0+3+15+10+5）。a 为 IReader。第 3 行后为 M，简答与后续正确推演冲突，给过程分。最终 N、P、P，False、True。第 1、4 行创建两个对象，文字推演正确，表格需分开记对象编号和属性。
- 三 7/30（4+0+0+3）。Loaded 时 DataContext 有值，vm 仍为 null，跳过 Start，无空引用异常。应在 Loaded 重新读取当前上下文，赋值后和调用前同时观察两者。
- 已补讲：按方法声明推断类型，区分改属性与换引用，普通赋值只读取当时的值。共享实例推演有进步，重点复测类型与赋值时机。

### 第三组 · 已批改（100 分）

**一（40 分）** Reader 实现 IReader，两者都有可读写的 string Code，Reader 另有公开的 Reset()。给定方法和调用：

```csharp
IReader GetDevice() => new Reader();
var x = GetDevice();
var y = new Reader();
var z = x;
```

写出 x、y、z 的编译时类型和实际对象类型（18 分）。独立判断 x.Reset()、y.Reset() 能否编译并说明理由（12 分）。创建几个 Reader？哪两个变量共享对象（10 分）？

**二（60 分）** StationVM 是类，有可读写的 string Name，Start() 只打印当前 Name。vm 是 StationVM 字段。按顺序执行，无其他赋值。

```csharp
DataContext = new StationVM { Name = "甲" };
vm = DataContext as StationVM;
vm.Name = "乙";
DataContext = new StationVM { Name = "丙" };
vm?.Start(); // Loaded
```

第 3 行后通过 DataContext 看到的 Name 是什么（10 分）？第 4 行后两个变量各指向谁，最后打印什么（20 分）？只改 Loaded 里的代码，让它使用当前上下文且在类型不匹配或为空时安全跳过（20 分）。在调用前用什么表达式判断两者是否引用同一对象，原代码结果是什么（10 分）？

### 第一组批改 · 78/100

| 题 | 分项 | 核对依据 |
|---|---|---|
| 一 | 5+5=10/15 | 看出缺参数。无参调用编译失败，接口不能直接 new。调用者传入 manager 或容器解析依赖，返回窗口实例。 |
| 二 | 9+4+4=17/20 | 最终 D、D、C、False。第 4 行原对象变 B，第 5 行只有 r 改指新对象，第 6 行 x、y 共享的对象变 D。Reader 共两个。 |
| 三 | 7+7+4=18/20 | 单例 X、True、1 个，瞬时 0、False、2 个。var 按 Resolve<IReader>() 的声明返回类型推断为 IReader，实际为 Reader。 |
| 四 | 4+4+7=15/20 | 两次均为 UserActivityMonitor，同一单例引用，True。Prism 创建窗口时提供区域管理器，活动监控服务不是导航目标。B C D A 正确，_vm 为空时跳过 A。 |
| 五 | 11+7=18/25 | A 注册方向正确，解析参数失败时构造函数体还没执行，修复后检查构造参数和返回点。B 再注册 IReader 无法给 vm 赋值，追踪 DataContext 类型、字段赋值时机及 Loaded 时的引用。 |

补讲重点：编译检查与运行时解析、变量类型与实例身份、共享对象的最后一次写入。单例在第三题判断正确，第四题迁移不稳。第二题漏跟踪写入与第三课表现相似。

### 第二组 · 变式三题（100 分，已批改）

以下均为模拟题。Reader 实现 IReader，有公开无参构造，接口有可读写的 string Code，初值 "0"。

**一（30 分）** Page 只有公开构造函数 Page(IReader reader)。容器能创建 Page，接口必须显式注册。每行独立判断编译失败、运行时解析失败或成功，说明理由。A、B、C 均未注册 IReader，D 已注册 IReader → Reader。

```csharp
new Page();                         // A
new Page(new IReader());            // B
container.Resolve<Page>();          // C
var p = container.Resolve<Page>();  // D
```

D 中 p 的编译时类型是什么？构造参数接收到的对象实际类型是什么？

**二（40 分）** 同一空容器只注册 RegisterSingleton<IReader, Reader>()，按顺序执行。

```csharp
var a = container.Resolve<IReader>();
var b = container.Resolve<IReader>();
b.Code = "M";
a = new Reader { Code = "N" };
var c = container.Resolve<IReader>();
c.Code = "P";
```

写出 a 的编译时类型、第 3 行后 a.Code、最终 a/b/c 的 Code、ReferenceEquals(a,b) 和 ReferenceEquals(b,c) 的结果。共创建几个 Reader？说明每次写入影响谁。

**三（30 分）** 模拟窗口构造时 DataContext 为 null，顺序如下，期间无其他赋值。StationVM 是类，Start 返回 void。

```csharp
vm = DataContext as StationVM; // 构造时，vm 是 StationVM 字段
DataContext = new StationVM(); // 构造结束后
vm?.Start();                   // Loaded 中
```

Loaded 时 DataContext 和 vm 各是什么？Start 是否执行？说明原因，给出一种修复写法和两个断点验证位置。

<details><summary>第一组原题（已批改）</summary>


#### 一、创建主窗口（15 分，沿用课前题）

在 [App.xaml.cs 的 `CreateShell()`](../MPS.Apps/App.xaml.cs#L223) 中，创建主窗口的语句如下。

```csharp
return Container.Resolve<MainView>();
```

对照 [MainView.xaml.cs 中的构造函数](../MPS.Apps/Views/Layout/MainView.xaml.cs#L19)（节选）。

```csharp
public MainView(IRegionManager region)
{
    InitializeComponent();
    regionManager = region;
    // 其余代码省略
}
```

假设只把 `CreateShell()` 的最后一行换成下面这行，其他代码保持不变。

```csharp
return new MainView();
```

**修改后能否通过编译？请结合 `MainView` 的构造函数说明理由。**

补充独立判断：假设已有有效的 IRegionManager manager，改用 `return new MainView(manager);` 能否编译？谁提供参数？

#### 二、跟踪引用（20 分）

模拟代码，按顺序执行。Reader 是类，Code 为可读写字符串属性。

```csharp
class Panel
{
    public Reader Device;
    public Panel(Reader input) { Device = input; }
}
// 以下在方法内
Reader r = new Reader { Code = "A" };
Panel x = new Panel(r);
Panel y = new Panel(r);
r.Code = "B";
r = new Reader { Code = "C" };
y.Device.Code = "D";
```

写出 x.Device.Code、y.Device.Code、r.Code 和 object.ReferenceEquals(x.Device, r)。哪行让 r 改指另一个对象？共创建几个 Reader？

#### 三、两种注册（20 分）

模拟容器，两次实验各从空容器开始。Reader 实现 IReader，具有公开无参构造，Code 初值为 "0"，接口允许读写 Code。A 用 RegisterSingleton<IReader, Reader>()，B 用 Register<IReader, Reader>()（每次新建）。分别执行：

```csharp
var a = container.Resolve<IReader>();
a.Code = "X";
var b = container.Resolve<IReader>();
Console.WriteLine(b.Code);
Console.WriteLine(object.ReferenceEquals(a, b));
```

各输出什么？各创建几个 Reader？两次实验中 a 的编译时类型和实际对象类型分别是什么？

#### 四、回到源码（20 分）

对照 [RegisterTypes](../MPS.Apps/App.xaml.cs#L384)、CreateShell 和 [MainView](../MPS.Apps/Views/Layout/MainView.xaml.cs#L19)。同一容器按项目注册连续解析两次 IUserActivityMonitor，预计具体类型和引用关系如何？能否凭这条注册解释 region 的来源？将 Resolve 开始、保存 region、Loaded 回调、调用 InitializeNavigation 按正常路径排序，说明最后一步的空值条件。

#### 五、模拟排障（25 分）

假设 StationView 只有公开构造函数 StationView(IReader reader)，构造体内先记录“进入构造”，再保存 reader。容器能创建具体类，接口必须显式注册，无其他错误。两次独立启动均调用 container.Resolve<StationView>()。

- A 未注册 IReader，解析报无法提供 IReader，没有“进入构造”。
- B 已正确注册，出现“进入构造”，窗口已显示。Loaded 内执行 vm?.Start()，已确认此时 vm 为 null。

各自执行到哪里？各给出一个修复方向和一个验证点。B 再注册一次 IReader 能否解决？说明理由。

以上仅为源码推演和模拟题，未运行现场程序。

</details>

## 课堂记录

| 课程 | 各次成绩（满分 100） | 进度 |
|---|---|---|
| 1　解决方案、引用和分层 | 86 → 81 | 已完成 |
| 2　WPF 启动和 Prism | 76 → 95 → 100 → 90 | 已完成 |
| 3　单例、业务对象和集合 | 84 → 82 → 83 → 84 | 已完成 |
| 4　Prism 依赖注入 | 78 → 63 → 91 → 85 | 已完成 · [课后两题待答](#next) |

- **第 1 课**　能区分项目引用、命名空间与部署依赖，练过把条码校验从界面里分离出来。
- **第 2 课**　跟读过生成的 `Main()`、`App.OnStartup`、`StartupGuard` 和主窗口创建。第 4 天已学习容器如何提供构造参数。
- **第 3 课**　能解释单例、锁、预热、非阻塞读取，已学过 `BusinessDic` 的类型扫描、按工站创建业务对象和集合的基本用法。静态调用和可选参数在第三次检验中已全对。
- **后续计划**　第 5 周的工站匹配、接口和业务执行已经预览，第 21–23 天仍保留完整练习。反射目前只需理解用途。

<details>
<summary>第三课历史记录与复习材料（已完成）</summary>

### 第四次检验

第四次检验共 **84 / 100 分**。第一题 15/15，第二题 18/20，第三题 15/15，第四题 16/20，第五题 20/30。

已经能说清 `ProcessDics` 用组名找业务对象，`PlcGroups` 供通讯层遍历变量组。接下来读代码时做两件事。

1. **先执行赋值，再写输出。** `students[1]` 和 `s2` 指向同一个对象，改名后读到「李超」。练习中 OP10 和 OP30 都保存了 `plc1` 的引用，改完 IP 后两处都读到 `.88`。
2. **分开数配置行、组名和业务类。** 原题有 7 行、5 个不同组名、3 种业务类。第 2、7 行遇到重复组名时直接跳过。创建成功 5 次，两个集合各有 5 项。即使业务类相同，不同组也分别调用构造函数。

### 接口、多态与工站业务

- 为什么同一个 `Dictionary<string, IPlcInProcess>` 能存进站、首件和数据采集对象？
- 为什么同一句 `plcProgress.Execute(group)` 可以执行不同业务类的代码？

读码顺序为 [接口约定](../MPS.BusinessCore/Business/IPlcInProcess.cs#L10) → [抽象基类](../MPS.BusinessCore/Business/PlcInProgressBase.cs#L19) → [进站实现](../MPS.BusinessCore/Business/General/PlcProcessCheckIn.cs#L29) 和 [首件实现](../MPS.BusinessCore/Business/General/PlcProcessFirstArticle.cs#L38) → [按工站查找](../MPS.BusinessCore/Business/BusinessCore.cs#L120) → [持锁执行](../MPS.BusinessCore/Business/BusinessCore.cs#L173)。

只在手机上看本文时，可以先用下面的类声明和方法签名讲解。这里省略了其他成员和实现，展示的是结构。

```csharp
public interface IPlcInProcess
{
    void Execute(Group group);
}

public abstract class PlcInProgressBase : IPlcInProcess
{
    public virtual void Execute(Group group) { /* 省略 */ }
}

public class PlcProcessCheckIn : PlcInProgressBase
{
    public override void Execute(Group group) { /* 进站 */ }
}

public class PlcProcessFirstArticle : PlcInProgressBase
{
    public override void Execute(Group group) { /* 首件 */ }
}
```

### 第三课原组卷提纲（供复习）

| 大题 | 分值 | 出题方向 |
|---|---:|---|
| 一、基础判断 | 15 | 给出几种接口、抽象类、具体类的声明或实例化写法，分别判断能否编译并说明理由 |
| 二、逐行推演 | 20 | 用两个实现类和一个接口变量，比较改写字段与重新赋值，预测输出 |
| 三、项目源码 | 20 | 跟读 IPlcInProcess、PlcInProgressBase 和两个业务类，解释声明类型、实际类型和 Execute 的调用 |
| 四、集合复习 | 20 | 把下方 OP60 配置、代码和三个小问作为本组第四题，与其余题一起发出 |
| 五、工站应用 | 25 | 换一个模拟工站和触发条件，从组名追踪到业务实例与实际调用，分析提前返回分支 |

### 第四题素材 · 只改第 7 行

原题的练习配置如下。假设所有配置完整、变量组都能获取、业务对象均能成功创建。

| 行 | GroupName | BusinessType | Step |
|---|---|---|---|
| 1 | OP10 | PlcProcessCheckIn | 1 |
| 2 | OP10 | PlcProcessCheckIn | 2 |
| 3 | OP20 | PlcProcessFirstArticle | 1 |
| 4 | OP30 | PlcProcessDataCollectForSfcEx | 1 |
| 5 | OP40 | PlcProcessCheckIn | 1 |
| 6 | OP50 | PlcProcessFirstArticle | 1 |
| 7 | OP50 | PlcProcessFirstArticle | 2 |

**只把第 7 行的组名从 OP50 改成 OP60，其他列保持原样，重新从空集合开始初始化。** 不考虑后续 MES 调用。读下面的代码回答。

```csharp
// 位于遍历配置的 foreach 循环中
if (!seenGroups.Add(group.GroupName))
    continue;

IPlcInProcess process = Create(
    row.BusinessType, group.GroupName, row.SectionName);
if (process != null)
{
    ProcessDics.Add(group.GroupName, process);
    PlcGroups.Add(group);
}
```

1. 现在跳过哪几行？`Create()` 成功几次？
2. `ProcessDics.Count` 和 `PlcGroups.Count` 分别是多少？
3. OP50 和 OP60 的业务类型相同吗？`object.ReferenceEquals(ProcessDics["OP50"], ProcessDics["OP60"])` 返回什么？请结合创建过程说明。

以我的最新作答为准。这里的 OP 编号都是练习配置，之前的输出用独立 C# 示例核对，未连接 PLC、MES 或数据库。

</details>
