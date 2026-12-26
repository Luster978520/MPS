# MPS 上位机 · 项目学习

[**继续上课 → 学习进度与下一组题**](study/PROGRESS.md)　·　[教学方式](study/TEACHING.md)　·　[40 天计划](study/PLAN.md)　·　[复习问答](study/REVIEW.md)　·　[第三课检验记录](study/D03-TESTS.md)

用 C#、WPF 和 Prism 读懂这套 .NET Framework 4.8 上位机。从应用启动跟到工站响应 PLC 请求，最后独立完成一个模拟电压检测工站。

## 在手机或新窗口继续

**先讲解 → 一次给出整组问题 → 集中作答 → 统一批改 → 综合分析薄弱点 → 针对性补讲。** 电脑和手机都采用这个节奏。

把下面这段话发给新对话。已经打开的窗口也可以用这段话切换教学方式。

```text
请读取 GitHub 仓库 Luster978520/MPS 的 main 分支中 study/TEACHING.md 和 study/PROGRESS.md，按记录接着教我。先结合项目讲解，再在同一条回复中给出整组问题。等我集中作答后，统一批改，结合多题找出薄弱点，再针对性补讲。
```

如果已经写好了答案，可以随提示一起发过去。若新对话读不到仓库，复制 [教学方式](study/TEACHING.md) 和 [当前进度](study/PROGRESS.md) 的正文到对话里。只方便复制一份时，进度页开头也有简明教学说明。

## 学习资料

- [教学方式](study/TEACHING.md) 包括讲解顺序、整组出题、批改和综合分析示例。
- [学习进度与下一组题](study/PROGRESS.md) 记录已完成的课、历次分数、薄弱点和下一步。换设备从这里接续。
- [8 周学习计划](study/PLAN.md) 按天列出任务、源码线索和每周验收目标。
- [课堂复习](study/REVIEW.md) 整理前三课的问答、错因和源码位置，建议答完题再看。
- [项目开发文档](MPS开发文档.md) 可按章节查阅架构、配置、PLC、MES 和数据存储。
- [在线交互清单](https://prism-atlas-wpf-92c.branchingspark1.chatgpt.site/#project) 方便日常勾选。浏览器勾选和 GitHub 文档分别保存。

## 每次课后

需要跨设备保存本次学习结果时，可在当前对话发送下面这句话。

```text
请把这次整组批改的成绩、跨题分析、补讲内容、下一组练习安排和必要示例更新到 Luster978520/MPS 的 study/PROGRESS.md。整课完成后再更新 study/PLAN.md 的勾选。只改学习文档，提交后给我链接。
```

实际保存以 GitHub 上的提交为准。学习时可直接查看 [解决方案](MPS.sln) 和 [应用入口](MPS.Apps/App.xaml.cs#L57)。真实程序启动时会关闭 PLC 与 MES 模拟开关，动手练习使用独立的模拟示例。
