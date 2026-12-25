# MPS 学习进度

**第 1 周 · 第 3 课进行中**　｜　已完成 2 / 40 天（5%）

**[继续答题 → 第 7 行换一个组名](#next)**

第三课前四次检验都已批改。当前只留一道巩固题，答完后讲 `IPlcInProcess` 接口与多态。第三课结束后回到第 4 天的 Prism 依赖注入。

[40 天清单](PLAN.md) · [检验与批改记录](D03-TESTS.md) · [本轮错题](REVIEW.md#collections) · [手机使用说明](../README.md)

## 课堂记录

| 课程 | 各次成绩（满分 100） | 进度 |
|---|---|---|
| 1　解决方案、引用和分层 | 86 → 81 | 已完成 |
| 2　WPF 启动和 Prism | 76 → 95 → 100 → 90 | 已完成 |
| 3　单例、业务对象和集合 | 84 → 82 → 83 → 84 | 四次检验已批改 |

- **第 1 课**　能区分项目引用、命名空间与部署依赖，练过把条码校验从界面里分离出来。
- **第 2 课**　跟读过生成的 `Main()`、`App.OnStartup`、`StartupGuard` 和主窗口创建。第 4 天再看容器如何提供构造参数。
- **第 3 课**　能解释单例、锁、预热、非阻塞读取，已学过 `BusinessDic` 的类型扫描、按工站创建业务对象和集合的基本用法。静态调用和可选参数在第三次检验中已全对。
- **后续计划**　第 5 周的工站匹配、接口和业务执行已经预览，第 21–23 天仍保留完整练习。反射目前只需理解用途。

## 最近一次批改

第四次检验共 **84 / 100 分**。第一题 15/15，第二题 18/20，第三题 15/15，第四题 16/20，第五题 20/30。

已经能说清 `ProcessDics` 用组名找业务对象，`PlcGroups` 供通讯层遍历变量组。接下来读代码时做两件事。

1. **先执行赋值，再写输出。** `students[1]` 和 `s2` 指向同一个对象，改名后读到「李超」。练习中 OP10 和 OP30 都保存了 `plc1` 的引用，改完 IP 后两处都读到 `.88`。
2. **分开数配置行、组名和业务类。** 原题有 7 行、5 个不同组名、3 种业务类。第 2、7 行遇到重复组名时直接跳过。创建成功 5 次，两个集合各有 5 项。即使业务类相同，不同组也分别调用构造函数。

<a name="next"></a>

## 下一题 · 只改第 7 行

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

手机作答格式可用「跳过第 __ 行，创建 __ 次，字典 __ 项，列表 __ 项，类型 __，引用比较 __，因为……」。

## 新对话教学说明

我用简体中文学习自己的 MPS 工程。请从上面的变式题接续，已提交答案时先批改。第三、第四次原卷已经做完，无需重新出卷。一次只问一道，等我答完再给结论。批改时先说对错，再指出具体代码和可观察的结果。

下一段用 `IPlcInProcess` 讲接口和多态。先回顾第三课的两个问题，再对照真实源码讲解，最后给一小题。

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

本轮分数依据课堂作答。OP 编号均为练习配置，输出用独立 C# 示例核对，未连接 PLC、MES 或数据库。需要保存时，按我的要求更新 GitHub 学习文档。
