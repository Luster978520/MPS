# MPS 学习进度

**第 1 周 · 第 3 课进行中**　｜　已完成 2 / 40 天（5%）

**从这里接着答 → [第三次课堂检验 · 第一题](#q1)**

第 3 课已完成两轮批改。第三次检验已出题，六道题均未作答，暂不计分。上次刚讲完 `BusinessDic` 怎样按工站建立业务对象。下一步先答题，再用工站例子深入学习 `List<Group>`、`Dictionary<string, IPlcInProcess>` 和接口。完成这一段后回到第 4 天的 Prism 依赖注入。

[40 天清单](PLAN.md) · [课堂复习](REVIEW.md) · [手机使用说明](../README.md)

## 已学到哪里

| 课程 | 各次成绩（满分 100） | 进度 |
|---|---|---|
| 1　解决方案、引用和分层 | 86 → 81 | 已完成 |
| 2　WPF 启动和 Prism | 76 → 95 → 100 → 90 | 已完成 |
| 3　单例和业务对象初始化 | 84 → 82 | 第三次待答 |

- **第 1 课**　能区分项目引用、命名空间与部署依赖，也练过把条码校验从界面中分离出来。
- **第 2 课**　已跟读生成的 `Main()`、`App.OnStartup`、`StartupGuard` 和主窗口创建。第 4 天会继续研究容器如何提供构造参数。
- **第 3 课**　能解释锁、共享引用、后台预热和日志页的非阻塞读取。上次六题依次得 17/20、12/15、13/15、10/15、16/20、14/15。重点复查静态调用、可选参数、构造次数、属性写权限、类型名与属性名、单例与共享对象。
- **已预览**　第 5 周的工站匹配和业务执行。只读过部分源码，第 21–23 天仍保留完整练习。反射目前只需理解用途。

## 在新对话里怎样学

我在学习自己的 MPS 工程，希望用简体中文讲课。每次聚焦一个问题，结合当前仓库中的真实类、方法和短代码。新知识先讲解再提问。下面是已经讲过并布置的检验，直接从未答题开始。

- 手机上一次出一道大题，带上所需代码，等待我作答。也接受我一次提交多题，已交答案优先批改，未答的题保留待答状态。
- 批改先给对错和分数，再解释错在哪一行、运行或编译会出现什么、怎样最小改正。区分编译错误、运行时异常和逻辑错误。答完六题再给总分。
- 读源码时指出仓库路径和方法。这里用的 OP 工站是练习数据。当前以源码阅读和独立示例为主，没有验证现场 PLC、MES 或数据库行为。
- 以我在新对话中补充的最新进度为准。需要保存时，按我的要求更新 GitHub 学习记录，注明尚未批改的题号。

## 第三课 · 第三次课堂检验

共 100 分，建议 20–30 分钟。每个选项单独判断。手机上可以按「A 可以，原因……」的格式逐题回答。

[1 静态成员](#q1) · [2 属性](#q2) · [3 参数](#q3) · [4 源码](#q4) · [5 初始化](#q5) · [6 工站](#q6)

<a name="q1"></a>

### 一、静态方法与实例方法 · 15 分

```csharp
public class PlcManager
{
    public static int Total = 0;
    public int Count = 0;
    private static PlcManager _instance;

    private PlcManager()
    {
        Total++;
        Count++;
    }

    public static PlcManager GetInstance()
    {
        if (_instance == null)
        {
            _instance = new PlcManager();
        }
        return _instance;
    }

    public void Connect()
    {
        Console.WriteLine("连接PLC");
    }
}
```

已执行 `PlcManager manager = PlcManager.GetInstance();`。以下各行分别能否编译？说明原因。

```csharp
manager.Connect();                    // A
PlcManager.Connect();                 // B
manager.GetInstance();                // C
PlcManager.GetInstance().Connect();   // D
manager.Total = 100;                  // E
PlcManager.Total = 100;               // F
PlcManager.GetInstance().Count = 200; // G
```

<a name="q2"></a>

### 二、属性的访问权限 · 20 分

```csharp
public class Plc
{
    public string Ip { get; set; }
    public int Port { get; private set; }

    public Plc()
    {
        Ip = "192.168.1.1";
        Port = 102;
    }

    public void ChangePort(int port)
    {
        Port = port;
    }
}

public class Device
{
    public Plc Plc { get; private set; }

    public Device()
    {
        Plc = new Plc();
    }
}
```

已执行 `Device device = new Device();`。以下各行分别能否编译？说明原因。

```csharp
device.Plc = new Plc();              // A
device.Plc.Ip = "192.168.1.2";       // B
device.Plc.Port = 5000;              // C
device.Plc.ChangePort(5000);         // D
Plc plc = device.Plc;                // E
Console.WriteLine(device.Plc.Port);  // F
```

另起一次练习，只执行下面的代码。

```csharp
Device device = new Device();
Plc plc = device.Plc;
plc.Ip = "192.168.1.88";
plc.ChangePort(6000);
Console.WriteLine(device.Plc.Ip);
Console.WriteLine(device.Plc.Port);
```

1. 两行输出分别是什么？
2. 一共创建了几个 `Plc` 对象？
3. 为什么修改 `plc` 会影响从 `device.Plc` 读到的值？

<a name="q3"></a>

### 三、构造函数与参数 · 10 分

```csharp
public class Camera
{
    public Camera(string name, string ip,
        int port = 8000, bool enabled = true)
    {
    }
}
```

判断哪些调用能通过编译。对能编译的调用，写出实际使用的 `port` 和 `enabled`。

```csharp
new Camera("相机1", "192.168.1.1");         // A
new Camera("相机2", "192.168.1.2", false);  // B
new Camera("相机3", "192.168.1.3", 9000);   // C
new Camera("相机4", "192.168.1.4",
           enabled: false);                 // D
new Camera("相机5", "192.168.1.5",
           6000, false);                    // E
```

<a name="q4"></a>

### 四、项目源码阅读 · 15 分

查看 [BusinessCore.cs](../MPS.BusinessCore/Business/BusinessCore.cs#L18) 和 [AppManager.cs](../MPS.Apps/AppManager.cs#L148)。

```csharp
// BusinessCore 类
public PlcCommunication PlcComm { get; private set; }
public BusinessDic BusinessDic { get; private set; }

// AppManager 类
public BusinessCore.BusinessCore business { get; private set; }
```

1. `PlcCommunication` 表示什么？
2. `PlcComm` 表示什么？
3. 第一个 `BusinessDic` 表示什么？
4. 第二个 `BusinessDic` 表示什么？
5. 为什么允许外部读取 `PlcComm`，又要限制外部直接给它赋值？
6. 在外部调用下方 A 能否编译？为什么？
7. 在外部调用下方 B 能否编译？为什么？

```csharp
var business = AppManager.GetInstance().business;
business.PlcComm = null;     // A
var plc = business.PlcComm;  // B
```

<a name="q5"></a>

### 五、BusinessDic 业务初始化 · 25 分

阅读 [构造与类型扫描](../MPS.BusinessCore/Business/BusinessDic.cs#L24)、[Create](../MPS.BusinessCore/Business/BusinessDic.cs#L61) 和 [Initialize](../MPS.BusinessCore/Business/BusinessDic.cs#L156)。

```csharp
public BusinessDic()
{
    _businessTypes = LoadAllBusinessTypes();
    Initialize();
}
```

1. `LoadAllBusinessTypes()` 负责什么？
2. 刚从这个方法返回时，是否已为每个工站创建业务实例？
3. `_businessTypes` 的键和值各保存什么？
4. `Initialize()` 主要做什么？
5. `SystemConfigManager.Instance.Config.BusinessConfigs` 获取的是什么？
6. `Create(row.BusinessType, group.GroupName, row.SectionName)` 做了什么？
7. `ProcessDics.Add(group.GroupName, process)` 和 `PlcGroups.Add(group)` 各保存什么？
8. 为什么要先调用 `LoadAllBusinessTypes()` 再调用 `Initialize()`？
9. 如果业务类名拼错且找不到匹配项，`Create` 会发生什么？可以顺着调用处继续看这一行配置如何处理。

<details>
<summary>手机读题用的源码节选 · 展开查看</summary>

下列片段保留原来的关键判断，省略了部分异常处理、日志和参数检查，方便离线阅读。

```csharp
// LoadAllBusinessTypes 内
var result = new Dictionary<string, Type>(
    StringComparer.OrdinalIgnoreCase);
var types = Assembly.GetExecutingAssembly().GetTypes();
foreach (var type in types)
{
    if (type == null) continue;
    if (!typeof(IPlcInProcess).IsAssignableFrom(type)
        || type.IsInterface || type.IsAbstract)
        continue;
    result[type.Name] = type;
}
return result;
```

```csharp
// Create 内
if (!_businessTypes.TryGetValue(businessType, out var type))
    throw new ArgumentException(
        "business type not found: " + businessType);

var constructor = type.GetConstructor(
    new[] { typeof(string), typeof(string) });
if (constructor == null)
    throw new MissingMethodException(
        "no matching constructor for: " + businessType);

return (IPlcInProcess)constructor.Invoke(
    new object[] { groupName, mesInterface });
```

```csharp
// Initialize 内，假设配置项完整
ProcessDics = new Dictionary<string, IPlcInProcess>();
var configs = SystemConfigManager.Instance.Config.BusinessConfigs;
var seenGroups = new HashSet<string>(
    StringComparer.OrdinalIgnoreCase);

foreach (var row in configs)
{
    try
    {
        string groupName =
            Path.GetFileNameWithoutExtension(row.ConfigFile);
        Group group = PnGroupManager.Instance.GetGroup(groupName);
        if (group == null) continue;
        if (!seenGroups.Add(group.GroupName)) continue;

        IPlcInProcess process = Create(
            row.BusinessType, group.GroupName, row.SectionName);
        if (process != null)
        {
            ProcessDics.Add(group.GroupName, process);
            PlcGroups.Add(group);
        }
    }
    catch (Exception ex)
    {
        // 项目在这里记录本行配置对应的错误日志
    }
}
```

</details>

<a name="q6"></a>

### 六、实际项目业务分析 · 15 分

假设下表是完整的练习配置。四个变量组均可加载，业务对象均能成功创建。

| 工站 | 业务类 |
|---|---|
| OP10 | PlcProcessCheckIn |
| OP20 | PlcProcessFirstArticle |
| OP30 | PlcProcessDataCollectForSfcEx |
| OP40 | PlcProcessCheckIn |

1. 初始化后，`PlcGroups` 中有几个 `Group` 对象？
2. `ProcessDics` 中有几条数据？
3. OP10 和 OP40 使用了同一个业务类。两者对应几个业务实例？为什么？
4. OP20 发出有效请求时，下面第一条语句取到哪个类型的实例？
5. 业务执行锁获取成功后，第二条语句最终进入哪个类的 `Execute`？
6. 如果 OP20 要改为产品进站，现有业务类、PLC 变量、接口和参数都满足要求，是否必须修改 C# 源码并重新编译？你会考虑修改什么？

```csharp
// 将查找和调用放在一起，省略中间的检查与加锁代码
IPlcInProcess plcProgress = BusinessDic.ProcessDics["OP20"];
plcProgress.Execute(group);
```

源码可对照 [OnTriggerChange](../MPS.BusinessCore/Business/BusinessCore.cs#L120)、[RunBusinessWithLock](../MPS.BusinessCore/Business/BusinessCore.cs#L173) 和 [接口定义](../MPS.BusinessCore/Business/IPlcInProcess.cs#L10)。

[回到第一题](#q1) · [返回学习首页](../README.md)
