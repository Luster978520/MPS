# MPS 课堂复习 · 39 问

[返回待答题](PROGRESS.md) · [40 天计划](PLAN.md) · [学习首页](../README.md)

[第 1 课　项目与引用](#lesson1) · [第 2 课　启动流程](#lesson2) · [第 3 课　单例和业务对象](#lesson3) · [集合与工站计数](#collections)

先口述答案，再点开问题对照。代码片段用于局部练习。项目行为以对应源码和实际运行配置为准。

<a name="lesson1"></a>

## 第 1 课 · 解决方案、引用和分层

[解决方案](../MPS.sln) · [主项目](../MPS.Apps/MPS.Apps.csproj) · [离线依赖说明](../lib/README.md)

<details>
<summary>1. 删掉 .sln，项目里的代码会丢失吗？</summary>

源文件和项目文件还在，代码就还在。`.sln` 记录项目路径、组织关系和解决方案构建配置。`.csproj` 决定单个项目使用的框架、引用、编译项与输出。可以重建解决方案并添加现有项目，原先的构建配置需要重新核对。

</details>

<details>
<summary>2. TestConnect 项目为什么生成 TestComm.exe？</summary>

项目名称可以和生成的程序集名称不同。先看 OutputType 确定类型，再看 AssemblyName 确定名称。在这个 .NET Framework 4.8 项目里，WinExe 生成 Windows 可执行程序，Library 生成类库 DLL。

```xml
<OutputType>WinExe</OutputType>
<AssemblyName>TestComm</AssemblyName>
```

</details>

<details>
<summary>3. 把类库的 Library 改成 WinExe 就能显示窗口吗？</summary>

还要有合适的启动入口，并在运行时创建和显示窗口。普通的 Run() 实例方法不能充当静态 Main()。如果工程没有任何入口，编译时通常会出现 CS5001。WPF 可以根据应用程序定义生成 Main()。

```csharp
static void Main()
{
    var program = new Program();
    program.Run();
}
```

</details>

<details>
<summary>4. A 引用 B，B 就能直接用 A 的类吗？</summary>

项目引用有方向。A 能在满足访问权限的条件下使用 B 的公开类型。B 不会自动获得反向引用。同一个解决方案也不会让项目自动互相可见。上位机和连接测试工具都可以引用同一份通信库。

</details>

<details>
<summary>5. 引用 MyCompany.dll 后，为什么 using MyCompany 仍然报错？</summary>

DLL 文件名和命名空间可以不同。先看目标类声明的 namespace，注意大小写。添加引用解决编译器到哪里找类型的问题，using 让代码可以用短名称。例如 S7PLC 声明在 Device.Siemens 命名空间时，可以选用下面两种写法。

```csharp
using Device.Siemens;

// 方法内可以用短名称，也能写完整名称
var a = new S7PLC();
var b = new Device.Siemens.S7PLC();
```

</details>

<details>
<summary>6. Teach() 已经是 public，为什么别的项目仍用不了 Teacher？</summary>

命名空间下的顶级类省略修饰符时默认为 internal，通常只有同一程序集内部能访问。外部调用既要能看见类，也要能访问成员。把类和需要公开的方法都声明为 public，并核对引用。

```csharp
public class Teacher
{
    public void Teach() { }
}
```

</details>

<details>
<summary>7. 已经重新生成 DLL，为什么现场仍执行旧逻辑？</summary>

先查启动的 EXE 路径，再在 Visual Studio 的「调试 / 窗口 / 模块」中核对实际加载的 DLL 路径和版本。即使同为 Release，构建目录和运行目录仍可能不同。版本号相同时可以比较文件哈希。旧 DLL 若兼容，程序可能完全不报错。

```text
开发输出    Source/MPS.Tool/bin/Release/MPS.Tool.dll
实际加载    MPS/Release/MPS.Tool.dll
```

</details>

<details>
<summary>8. 缺少 MPS.Tool.dll 就说明 PLC 连接失败了吗？</summary>

先查异常发生在哪一步。程序集或其依赖无法加载时，程序可能还没执行连接代码。开发机编译失败就查项目引用，现场加载失败就查部署目录与依赖版本，连接已执行却失败才继续查协议和网络。

</details>

<details>
<summary>9. bin、obj 和 lib 各存什么？</summary>

bin 通常存放可执行文件、依赖和运行文件。obj 存放构建中间产物，包括 WPF 生成的 App.g.cs。这个项目用 lib 保存第三方依赖。排查时先确认实际路径，运行目录里可能还有配置和日志。

</details>

<details>
<summary>10. 给 TextBox 加了 x:Name，业务类能直接读它吗？</summary>

x:Name 通常由 WPF 在对应的视图分部类中生成字段。把条码字符串交给业务层，返回结果给 ViewModel，再让界面绑定结果。PLC、扫码枪和控制台就能复用同一条规则。

```csharp
public bool CheckBarcode(string barcode)
{
    return !string.IsNullOrWhiteSpace(barcode);
}

// 在业务流程中调用
bool result = business.CheckBarcode(plc.ReadBarcode());
```

</details>

<a name="lesson2"></a>

## 第 2 课 · WPF 启动和 Prism

[应用程序定义](../MPS.Apps/MPS.Apps.csproj#L131) · [OnStartup](../MPS.Apps/App.xaml.cs#L57) · [RegisterTypes](../MPS.Apps/App.xaml.cs#L384) · [CreateShell](../MPS.Apps/App.xaml.cs#L215) · [MainView 构造函数](../MPS.Apps/Views/Layout/MainView.xaml.cs#L19)

<details>
<summary>11. App.xaml.cs 中找不到 Main()，程序从哪儿启动？</summary>

项目的 ApplicationDefinition 指向 App.xaml。构建时 WPF 在 obj 下生成 App.g.cs。它和手写的 App.xaml.cs 通过 partial 合成同一个 App 类。构建可能覆盖生成文件，启动逻辑应写在自己维护的源码中。

```csharp
var app = new App();
app.InitializeComponent();
app.Run();
```

</details>

<details>
<summary>12. new App()、InitializeComponent()、Run() 各干什么？</summary>

先构造应用对象，设置网络选项并注册程序集解析和异常处理。随后加载 App.xaml 的资源。Run() 进入 WPF 运行过程，启动阶段会回调 OnStartup()，正常退出后 Run() 才返回。

</details>

<details>
<summary>13. 连续调用三次 InitializeComponent() 会加载几次？</summary>

同一对象在正常顺序调用下只加载一次。布尔字段默认是 false，第一次把它改为 true，后续调用提前返回。这个标志位本身无法保证多线程互斥。

```csharp
if (_contentLoaded) return;
_contentLoaded = true;
// 随后加载资源
```

</details>

<details>
<summary>14. 父类 Run() 调用虚方法，为什么会进入子类？</summary>

虚方法的执行版本由对象实际类型决定。下面变量声明为 PLC，实际创建的是 SiemensPLC。如果子类 override 了 Connect()，就执行子类版本。删掉基类的 virtual 并保留子类 override 会导致编译错误。

```csharp
PLC plc = new SiemensPLC();
plc.Connect();
```

</details>

<details>
<summary>15. 先进入 App.OnStartup，还是先执行 base.OnStartup(e)？</summary>

先进入子类 App.OnStartup。执行到方法里的 base 调用时才进入基类，基类返回后继续执行子类剩下的语句。依次读出下方四步，就能知道日志配置为什么要提前完成。

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    PrepareLog();
    base.OnStartup(e);
    CheckLayout();
    WarmUp();
}
```

</details>

<details>
<summary>16. 删掉 base.OnStartup(e) 会导致编译错误吗？</summary>

通常仍能编译。override 允许子类决定是否调用基类实现。这个项目依靠该调用启动 Prism，跳过后，正常的容器注册和主窗口创建流程也会被跳过。窗口可能不显示，运行时也可能发生异常。

</details>

<details>
<summary>17. 从双击程序到后台预热，关键方法怎样排序？</summary>

先读入口三句，再跟随 OnStartup 进入基类。Prism 先注册类型再创建主窗口。启动检查通过后，容器解析 MainView。下列顺序表示方法调用，后台任务的完成时间取决于调度。[主窗口的后台初始化](../MPS.Apps/ViewModels/Layout/MainViewModel.cs#L205) 也会获取 AppManager，首次构造由先拿到锁的调用触发。

```text
Main()
  new App()
  InitializeComponent()
  Run()
    App.OnStartup(e)
      base.OnStartup(e)
        RegisterTypes()
        CreateShell()
          StartupGuard(out reason)
          Container.Resolve<MainView>()
      PrewarmBusinessCore()
```

</details>

<details>
<summary>18. 把 new MainView() 写进 CreateShell() 就能编译吗？</summary>

只要唯一的构造函数要求 IRegionManager 参数，换个调用位置仍会缺少实参。手动创建要传入有效的 region。容器可以按注册规则找齐依赖后创建窗口。创建和 Show() 是两个操作，正常的 Prism 启动流程会处理显示。

```csharp
// 方式一，手动传入依赖
var region = Container.Resolve<IRegionManager>();
return new MainView(region);
```

```csharp
// 方式二，让容器解析依赖并创建主窗口
return Container.Resolve<MainView>();
```

</details>

<details>
<summary>19. StartupGuard 返回 true 为什么反而要退出？</summary>

这个方法回答的是“是否需要阻止启动”。true 时用 out reason 带出原因并退出，false 时继续解析主窗口。它依次检查同名进程、全局互斥量和可选的 IP 限制。当前进程自己也计数，所以两个同名进程才会触发第一项检查。

</details>

<details>
<summary>20. ?. 和 ?? 一起用时，空字符串会回退吗？</summary>

?. 遇到 null 就停止本次成员访问。?? 仅在左侧结果为 null 时使用备用值。若协议配置为字符串 ""，仍然得到空字符串。要同时处理空白，需要额外使用 string.IsNullOrWhiteSpace。

```csharp
string mode = config?.StationSettings?.PlcProtocol ?? "默认协议";
```

</details>

<details>
<summary>21. 编译错误、运行时异常和逻辑错误，怎么区分？</summary>

类型不匹配会阻止编译。代码编译通过，执行时访问空引用会抛异常。判断条件写反则可能正常运行但返回错误结果。用一条已知预期的测试数据能快速验证第三种情况。

```csharp
int count = "1";        // 编译错误
int.Parse("ABC");       // 运行时异常
// 约定超过 50 判 NG，下方把结果写反了
var result = temp > 50 ? "OK" : "NG";
```

</details>

<details>
<summary>22. PLC 读取与条码校验一定要分到两个层里调用吗？</summary>

自动触发时，业务流程可以先读 PLC，再调用校验方法。手动录入时，ViewModel 也能把字符串传给同一个方法。把数据来源与规则分开，扫码枪和控制台测试都可以复用规则。

```csharp
string barcode = plc.ReadBarcode();
bool ok = business.CheckBarcode(barcode);
```

</details>

<a name="lesson3"></a>

## 第 3 课 · 单例、属性与工站业务对象

[GetInstance](../MPS.Apps/AppManager.cs#L23) · [TryGetInstance](../MPS.Apps/AppManager.cs#L48) · [日志页](../MPS.Apps/ViewModels/Production/LogViewModel.cs#L574) · [BusinessCore](../MPS.BusinessCore/Business/BusinessCore.cs#L21)

<details>
<summary>23. 两个页面各调一次 GetInstance()，为什么通常只创建一个对象？</summary>

共享静态字段保存实例，私有构造函数限制外部随意创建，公开的静态方法统一检查并返回已保存的引用。静态字段本身不会限制 new 的次数。

```csharp
var a = AppManager.GetInstance();
var b = AppManager.GetInstance();
bool same = ReferenceEquals(a, b);
```

</details>

<details>
<summary>24. 两个线程都判断实例为空，怎样避免重复创建？</summary>

让所有创建路径在同一把锁内完成检查和赋值。先拿到锁的线程创建并保存实例，后一个线程进入后会重新检查。readonly 限制锁字段被重新赋值。创建受保护不代表对象后续的所有操作都有线程保护。

```csharp
lock (_lock)
{
    if (_instance == null)
        _instance = new AppManager();
    return _instance;
}
```

</details>

<details>
<summary>25. 打开日志页时业务对象还没就绪，为什么用 TryGetInstance()？</summary>

GetInstance() 可能初始化对象或等待锁。TryGetInstance() 在尚未就绪时返回 null，页面可以先显示默认菜单，收到 Ready 通知后切回 UI 线程尝试补齐工位。构造函数内发出通知时，外部的 _instance 赋值语句还没完成，因此回调读取时仍需检查结果。返回 null 本身并不表示发生异常。

</details>

<details>
<summary>26. 为什么能写 GetInstance()，却不能直接写 new MainView()？</summary>

GetInstance 的事件聚合器参数有默认值 null，调用时可以省略。MainView 构造函数的 region 参数没有默认值。调用时要逐个核对参数类型、顺序、可选值和方法可见性。

```csharp
// 假设构造函数为 PlcService(string ip, int port = 102)
var a = new PlcService("localhost");
var b = new PlcService("localhost", 102);
```

</details>

<details>
<summary>27. 为什么有了 manager 还不能写 manager.GetInstance()？</summary>

C# 里这个方法带有 `static`，在类外用类型名调用 `AppManager.GetInstance()`。通过实例写 `manager.GetInstance()` 会产生 CS0176。拿到对象后，就能读取它的实例属性。

```csharp
var manager = AppManager.GetInstance();
var core = manager.business;
```

[查看 GetInstance 的声明](../MPS.Apps/AppManager.cs#L23)

</details>

<details>
<summary>28. 构造函数有默认值时，能直接跳过中间的参数吗？</summary>

位置参数从左到右匹配。假设构造函数是 `Device(string name, string ip, int port = 102, bool enabled = true)`，第三个位置要求 int，直接传 false 会产生参数类型错误。用命名参数 `enabled: false` 可以保留端口默认值。

```csharp
var device = new Device("PLC", "localhost", enabled: false);
```

</details>

<details>
<summary>29. 有 a、b、c 三个变量，为什么 Total 只增加两次？</summary>

假设 Student 的构造函数执行一次 `Total++`，初始值为 0。逐行数实际创建对象的次数。

```csharp
var a = new Student();
var b = new Student();
var c = a;
a.Count = 50;
b.Count = 100;
```

两次 new 创建两个对象，第三句复制引用。a 和 c 指向同一对象，Count 都为 50。b.Count 为 100，Student.Total 为 2。

</details>

<details>
<summary>30. Motor 只有 private set，为什么仍然能改 Speed？</summary>

假设 Motor 是引用类型，`device.Motor` 公开可读，只有 Device 内部能替换它，而 `Motor.Speed` 公开可写。把长表达式拆成两句。

```csharp
Motor motor = device.Motor; // 读 Device.Motor
motor.Speed = 100;          // 写 Motor.Speed
```

这两句和 `device.Motor.Speed = 100;` 在此例效果相同。直接执行 `device.Motor = new Motor();` 才需要外部访问 Device.Motor 的 set，会报 CS0272。判断多层属性时，先找等号左侧最后一个要写入的成员。

</details>

<details>
<summary>31. 两个 BusinessDic 连在一起是什么意思？</summary>

在 `public BusinessDic BusinessDic { get; private set; }` 中，前者是属性类型，后者是属性名。把第二个名字换成 MyBusinessDic，职责就更容易看清。`this` 指向当前实例。

对照 `public BusinessCore.BusinessCore business { get; private set; }`。在这个项目里，完整类型名是 `MPS.BusinessCore.BusinessCore`，属性名是 `business`。

[BusinessCore 属性](../MPS.BusinessCore/Business/BusinessCore.cs#L18) · [AppManager 属性](../MPS.Apps/AppManager.cs#L148)

</details>

<details>
<summary>32. AppManager 是单例，能推出 PlcCommunication 也是单例吗？</summary>

不能。两次通过同一个管理对象读到相同引用，说明当时它们共享对象。BusinessCore 在构造时创建 PlcComm，重建通讯时又能用新对象替换它。重建前后管理对象可以相同，而新旧通讯对象不同。可以用 `object.ReferenceEquals(a, b)` 判断两次读取到的引用。

[创建业务对象](../MPS.Apps/AppManager.cs#L65) · [重建通讯](../MPS.BusinessCore/Business/BusinessCore.cs#L63)

</details>

<details>
<summary>33. BusinessDic 为什么需要两个字典和一个列表？</summary>

沿着下面三个问题读源码。

1. 程序认识哪些业务类？`_businessTypes` 用类名查 `Type`。扫描时保留实现 IPlcInProcess 的非抽象具体类型。
2. 这个工站该由谁处理？`ProcessDics` 用变量组名查已经创建的业务实例。
3. 通讯层要监控哪些变量组？`PlcGroups` 保存加入监控的 Group 对象，供通讯层遍历。

`LoadAllBusinessTypes()` 收集类型，`Initialize()` 读取 BusinessConfigs 并获取变量组，`Create()` 根据类型查找两个 string 参数的构造函数，创建业务对象。配置中的组名重复时，初始化逻辑用 seenGroups 去重。

[类型扫描](../MPS.BusinessCore/Business/BusinessDic.cs#L36) · [创建实例](../MPS.BusinessCore/Business/BusinessDic.cs#L61) · [读取配置](../MPS.BusinessCore/Business/BusinessDic.cs#L156)

</details>

<details>
<summary>34. PLC 的一个 DataRequest 变化后，程序怎样找到 Execute？</summary>

在通讯构造函数里，程序把符合条件的 Tag 和所属 Group 关联起来。监控到可用的请求值变化后，通过 `GroupDic` 找到组，调用 `PlcTriggerChanged`。业务层通过 `TriggerChanged` 把工作交给线程池。

`OnTriggerChange` 会检查组名是否存在、请求是否为 true。随后按组名从 `ProcessDics` 获取业务实例。拿到该组的业务执行锁后，才会调用 `Execute(group)`。触发值变成 false 或没拿到锁时，不会在这条路径执行本轮业务。

[建立关联](../MPS.BusinessCore/PlcCommunication.cs#L30) · [检测变化](../MPS.BusinessCore/PlcCommunication.cs#L221) · [查找业务](../MPS.BusinessCore/Business/BusinessCore.cs#L120) · [加锁执行](../MPS.BusinessCore/Business/BusinessCore.cs#L173) · [进站业务示例](../MPS.BusinessCore/Business/General/PlcProcessCheckIn.cs#L29)

</details>

<a name="collections"></a>

## 第 3 课补充 · 集合和工站计数

[本轮成绩和逐行推演](D03-TESTS.md#test4) · [当前待答题](PROGRESS.md#next)

<details>
<summary>35. 列表里三个元素，为什么只创建了两个学生？</summary>

`new List<Student> { s1, s2, s1 }` 存入三个引用。第 0 和第 2 个位置都保存 s1，第 1 个位置保存 s2。若执行 `students[1].Name = "李超";`，随后通过 s2 读取姓名也会得到「李超」。不同索引可以存放相同引用。

</details>

<details>
<summary>36. 通过 OP30 改了 IP，为什么 OP10 也跟着变？</summary>

看添加时传入的第二个参数。两次都传入 plc1，修改的就是同一个对象。

```csharp
plcDic.Add("OP10", plc1);
plcDic.Add("OP30", plc1);
var plc = plcDic["OP30"];
plc.Ip = "192.168.1.88";
```

从 OP10、OP30、plc1 和 plc 读取的 Ip 都是 `192.168.1.88`。把修改语句换成 `plc = new PLC("192.168.1.88");` 则只会让局部变量指向新对象，字典里的两个条目仍然指向原对象。

</details>

<details>
<summary>37. 列表越界、重复 Add 和按缺失键读取分别有什么表现？</summary>

- `List<T>` 索引从 0 到 Count − 1。读 `names[names.Count]` 会抛 `ArgumentOutOfRangeException`。
- 字典重复添加同一个键时，`Add` 会抛 `ArgumentException`。不同键可以保存相同的值。
- 字典按不存在的键用索引器读取时会抛 `KeyNotFoundException`。键可能缺失时可使用 `TryGetValue` 检查。

以上均为运行时行为。把整数传给 `List<string>.Add` 则无法通过编译。

</details>

<details>
<summary>38. 同一工站配置两个 Step，为什么两个集合都只增加一项？</summary>

`seenGroups` 用 `StringComparer.OrdinalIgnoreCase` 比较组名。第二次尝试添加相同组名时，HashSet 的 Add 返回 false，取反后执行 continue。本次迭代不会调用 Create，也不会给 ProcessDics 或 PlcGroups 添加第二项。Step 和业务类名都没有参与这个去重判断。

[项目中的判断与两次添加](../MPS.BusinessCore/Business/BusinessDic.cs#L185)

</details>

<details>
<summary>39. 怎样分别数出配置行、业务类和业务对象的数量？</summary>

数原表时保留每一行。数业务类时合并相同的 BusinessType。数本次初始化的对象时，沿着判断条件走一遍，记录实际成功调用构造函数的次数。第四次课堂检验的原表有 7 行、3 种业务类、5 个不同变量组，每组各创建 1 个业务对象。

[七行配置的逐行推演](D03-TESTS.md#trace) · [创建实例的代码](../MPS.BusinessCore/Business/BusinessDic.cs#L61)

</details>

[继续上课](PROGRESS.md) · [回到学习计划](PLAN.md)


## 第 4 课补充笔记 · 类型与赋值时机

- `var a = container.Resolve<IReader>();` 的编译时类型是 IReader。容器提供的实例可以是 Reader。var 与弱引用无关。
- `vm = DataContext as StationVM;` 只在执行时读取一次。若当时为空，之后给 DataContext 赋值不会更新 vm。调试时在赋值后及 Loaded 调用前对照两个值。若要使用加载时的上下文，可在 Loaded 中写 `if (DataContext is StationVM current) current.Start();`。

[第四课练习](PROGRESS.md#d04-review)

### 第 4 课 · as 与 is

接口能声明方法。调用前看接口是否包含目标成员。转换后要保存结果，用 `var r = x as Reader; r?.Reset();`。只在匹配时调用，用 `if (x is Reader r) r.Reset();`。若需更新字段，直接给字段赋值，局部变量不会自动更新字段。


### 第 4 课 · 接口调用与清空旧引用

- 接口变量能否直接调用方法，先查接口声明。实际对象有额外方法时，可以用 `if (s is Scanner device) device.Calibrate();`。
- DataContext 是属性。模拟加载时要求无效上下文清空旧字段，使用 `_vm = DataContext as MainViewModel;`，再调用 `_vm?.InitializeNavigation();`。转换失败时赋值仍发生。不要写 `dc? as`。

[第四组批改与课后练习](PROGRESS.md#d04-review)


### 第 4 课课后 · 跳过赋值时字段保留什么值？

同一窗口第二次加载时，从上次结束的字段值开始推演。若 `if (DataContext is PanelVM current)` 不成立，块中的赋值不执行，原来指向 B 的字段仍指向 B。后面的 `_panel?.Refresh();` 仍会刷新 B。仅增加日志不会清掉 B。给现有字段赋值并通过同一字段调用，注意区分类名 PanelVM 与字段名 _panel。


## 第 5 课 · 关闭窗口时谁在调用谁？

- 命令链为 [按钮绑定](../MPS.Apps/Views/Layout/MainView.xaml#L157) → [CloseCommand](../MPS.Apps/ViewModels/Layout/MainViewModel.cs#L120) → [CloseWindow](../MPS.Apps/ViewModels/Layout/MainViewModel.cs#L907)。确认后设置标志并交给 UI 队列，稍后先请求停通讯，再调用应用 Shutdown。主窗口 Closing 发现已确认就提前返回。
- Alt+F4 直接触发 [Closing](../MPS.Apps/Views/Layout/MainView.xaml.cs#L50)。普通关窗时取消靠 e.Cancel，return 只结束处理方法。若采用默认 OnLastWindowClose，关闭最后一个窗口才触发隐式应用退出。
- [停通讯](../MPS.Apps/App.xaml.cs#L177) 不调用 OnExit。独立 WPF 示例的调用栈为 ShutdownCallback → ShutdownImpl → DoShutdown → 重写的 OnExit。检查 [App.OnExit](../MPS.Apps/App.xaml.cs#L150) 时逐步看 MainWindow 和 DataContext 类型，方法入口命中不代表内部清理一定运行。
- [PlcCommunication.Shutdown](../MPS.BusinessCore/PlcCommunication.cs#L74) 发出取消请求。两个循环在第 115、191 行检查标志。确认停止要看循环退出或任务完成的证据。

[第五课复测](PROGRESS.md#d05-review)

### 第 5 课 · return 之后还执行什么？

- `Block` 里的 `return true;` 把布尔值交还给 `Run` 的 if。打印 msg 之后的 `return;` 才结束 Run，调用者还能继续执行。可在调用前、打印处和调用结束后的下一行设置断点。
- [CloseWindow](../MPS.Apps/ViewModels/Layout/MainViewModel.cs#L919) 先置位再投递。[Closing](../MPS.Apps/Views/Layout/MainView.xaml.cs#L52) 提前 return 只跳过本处理方法剩余的代码。OnLastWindowClose 控制隐式退出时机。显式 Shutdown 发起整个应用的关闭。

[第五课第三组](PROGRESS.md#d05-review)

### 第 5 课 · 断点处看最后一次赋值

`return false;` 结束布尔方法并提供一个值。void 方法的 `return;` 只交还控制权。判断事件入口的字段值时，先看此前实际执行过的赋值。模拟 Confirm 先置位，再排入关闭操作，因此两种路径进入 Closing 时 ConfirmedExit 都是 true。窗口 Close 与应用 Shutdown 作用范围不同。

[下一课 · 主窗口布局](PROGRESS.md#next)
