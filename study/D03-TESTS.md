# 第三课 · 课堂检验与批改记录

[回到当前进度](PROGRESS.md) · [第三次检验](#test3) · [第四次检验](#test4) · [工站逐行推演](#trace)

本页留存已做过的练习。要在新对话继续学习，请打开 [当前待答题](PROGRESS.md#next)。

| 轮次 | 分数 | 当时最需要巩固的内容 |
|---|---|---|
| 第一次 | 84 | 构造函数、私有构造、静态调用、锁的作用 |
| 第二次 | 82 | 共享引用、可选参数、属性的写权限 |
| 第三次 | 83 | 同一类的多个实例、类型信息、工站初始化 |
| 第四次 | 84 | 改值后重新读输出、按变量组名去重 |

<a name="test3"></a>

## 第三课 · 第三次课堂检验

**已批改 · 83 / 100 分**　｜　每个选项单独判断。

| 题目 | 分数 | 复盘 |
|---|---|---|
| 一　静态方法 | 15/15 | 七项判断全对。静态字段保存的是对象引用。 |
| 二　属性访问 | 18/20 | F 独立执行输出 102。Device 构造函数内部还创建了一个 Plc 对象。 |
| 三　可选参数 | 10/10 | 位置参数和命名参数都已掌握。 |
| 四　项目属性 | 13/15 | GetInstance 可以返回已有对象。private set 限制替换引用，内部对象的公开成员仍按各自权限访问。 |
| 五　业务初始化 | 18/25 | 字典键为类名字符串，值为 Type 对象。类名找不到时 Create 抛 ArgumentException，外层捕获并记录。 |
| 六　四个工站 | 9/15 | 四个有效组对应四个业务实例，涉及三种业务类。修改工站业务要核对 BusinessType 和配套配置。 |

<details>
<summary>展开第三次检验原题与源码节选</summary>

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

</details>

<a name="test4"></a>

## 第三课 · 第四次课堂检验

**已批改 · 84 / 100 分**　｜　独立的 C# 示例复核了输出、异常和工站计数。示例里的 PLC 只保存字符串，没有实际通讯。

| 题目 | 分数 | 得分依据 |
|---|---|---|
| 一　List 索引 | 15/15 | 类型、输出和越界判断全部正确 |
| 二　Student 引用 | 18/20 | 最后一项写成张三，漏读了对第二个对象的改名，扣 2 分 |
| 三　Dictionary | 15/15 | 键和值、重复键、查找缺失键均正确 |
| 四　PLC 对象 | 16/20 | 引用关系正确，OP10 和 OP30 两处输出未更新，各扣 2 分 |
| 五　工站配置 | 20/30 | 行数扣 2 分，业务类种数与列表数量各扣 3 分，重复行处理原因扣 2 分 |

### 一、List 的索引与类型

按顺序向 `List<string>` 添加张三、李四、王五、赵六，输出 `Count`、索引 0、索引 2。判断能否添加整数 100，以及读索引 4 的结果。

**全部答对。** 输出为 `4、张三、王五`。添加整数 100 时编译不通过，可以添加字符串 `"100"`。四项的索引范围是 0 到 3，访问 `names[4]` 会在运行时抛 `ArgumentOutOfRangeException`。

### 二、同一个学生引用被加入两次

```csharp
var s1 = new Student("张三", 18);
var s2 = new Student("李四", 20);
var students = new List<Student> { s1, s2, s1 };
s1.Age = 30;
students[1].Name = "李超";
Console.WriteLine(students.Count);
Console.WriteLine(students[0].Age);
Console.WriteLine(students[2].Age);
Console.WriteLine(s2.Name);
```

作答为 `3、30、30、张三`，实际为 **3、30、30、李超**。判断两个实例、三个列表元素和共享引用都正确。先写出每个位置指向谁，再沿赋值语句更新对象。

| 列表位置 | 指向 | 输出前的状态 |
|---|---|---|
| 0 | s1 | 张三，30 岁 |
| 1 | s2 | 李超，20 岁 |
| 2 | s1 | 张三，30 岁 |

因此最后一行读的是被改名的 s2。若后续执行 `students[2].Name = "重庆大学";`，从 s1 和索引 0 也都能读到「重庆大学」。

### 三、分数字典

`Dictionary<string, int>` 中存入「张三 80、李四 90、王五 100」。判断数量、取值和三次独立操作。

**全部答对。** 数量为 3，按「李四」读取为 90。重复 `Add("张三", 95)` 会抛 `ArgumentException`。新增键「赵六」也可以对应 90。按不存在的键「李超」用索引器取值会抛 `KeyNotFoundException`。

### 四、三个工站名，两个 PLC 实例

```csharp
var plc1 = new PLC("192.168.1.1");
var plc2 = new PLC("192.168.1.2");
var plcDic = new Dictionary<string, PLC>
{
    { "OP10", plc1 },
    { "OP20", plc2 },
    { "OP30", plc1 }
};
PLC plc = plcDic["OP30"];
plc.Ip = "192.168.1.88";
plcDic["OP10"].Connect();
plcDic["OP20"].Connect();
plcDic["OP30"].Connect();
```

能正确指出 OP10 和 OP30 都指向 plc1，并把 OP20 的链式调用拆为两句。输出时两处仍沿用了初始值 `.1`。本题中 `Connect()` 输出对象此刻的 Ip。

```text
连接PLC：192.168.1.88
连接PLC：192.168.1.2
连接PLC：192.168.1.88
```

`plc`、`plc1`、`plcDic["OP10"]` 和 `plcDic["OP30"]` 都指向同一个对象。写入的是对象的 Ip 字段，字典里的引用仍然不变。

<a name="trace"></a>

### 五、七行配置如何进入两个集合

给定本表的七行配置，假设全部完整有效、所有组均可获取且创建都成功。每行先用 `seenGroups.Add(group.GroupName)` 试着登记组名。重复时执行 `continue`，本轮后面的创建和两次添加都被跳过。

| 行 | GroupName | 业务类 | Step | 本行 | 字典 / 列表累计 |
|---|---|---|---|---|---|
| 1 | OP10 | PlcProcessCheckIn | 1 | 创建 | 1 / 1 |
| 2 | OP10 | PlcProcessCheckIn | 2 | 跳过 | 1 / 1 |
| 3 | OP20 | PlcProcessFirstArticle | 1 | 创建 | 2 / 2 |
| 4 | OP30 | PlcProcessDataCollectForSfcEx | 1 | 创建 | 3 / 3 |
| 5 | OP40 | PlcProcessCheckIn | 1 | 创建 | 4 / 4 |
| 6 | OP50 | PlcProcessFirstArticle | 1 | 创建 | 5 / 5 |
| 7 | OP50 | PlcProcessFirstArticle | 2 | 跳过 | 5 / 5 |

| 小题 | 作答 | 批改 |
|---|---|---|
| 1　配置总行数 | 5 | 7，重复组名的配置行也计入原表 |
| 2　不同组名 | 5 | 正确 |
| 3　涉及几种业务类 | 5 | 3，进站、首件和数据采集 |
| 4　成功调用 Create | 5 | 正确 |
| 5　创建业务实例 | 5 | 正确 |
| 6　ProcessDics.Count | 5 | 正确 |
| 7　PlcGroups.Count | 7 | 5，两次 Add 位于同一个分支内 |
| 8、9　同类的两个工站 | 各自引用不同对象 | 结论正确。两组都通过检查，各自调用 Create，构造函数被分别调用 |
| 10　OP40 | PlcProcessCheckIn | 正确，满足触发和加锁条件时进入它的 Execute |
| 11　重复 OP10 | 用两个引用访问同一对象 | 第 2 行在 Create 前就跳过，没有给第 2 行新增条目。判断依据只有组名 |
| 12　集合职责 | 字典找业务，列表供监控 | 正确，列表元素是 Group，每个 Group 里再放多个 Tag |

```csharp
if (!seenGroups.Add(group.GroupName))
    continue;

IPlcInProcess process =
    Create(row.BusinessType, group.GroupName, row.SectionName);
if (process != null)
{
    ProcessDics.Add(group.GroupName, process);
    PlcGroups.Add(group);
}
```

**把第四题与第五题放在一起看。** 第四题给两个键传入同一个 plc1，因此共享对象。第五题每个通过检查的组都会执行一次构造函数，因此 OP10 与 OP40 虽然同属进站业务，却是两个实例。单看键名或类型名无法判断两个值是否引用同一个对象。

对照项目的 [Initialize](../MPS.BusinessCore/Business/BusinessDic.cs#L156)、[Create](../MPS.BusinessCore/Business/BusinessDic.cs#L61) 和 [PLC 变量组遍历](../MPS.BusinessCore/PlcCommunication.cs#L30)。仅据此练习能数出本表的三种类型，程序扫描到的全部业务类型数量需要另查。

[继续变式练习](PROGRESS.md#next) · [复习问答](REVIEW.md#collections)
