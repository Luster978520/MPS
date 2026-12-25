# MPS 上位机 · 项目学习

[**继续上课 → 学习进度与待答题**](study/PROGRESS.md)　·　[40 天计划](study/PLAN.md)　·　[复习问答](study/REVIEW.md)　·　[第三课检验记录](study/D03-TESTS.md)

用 C#、WPF 和 Prism 读懂这套 .NET Framework 4.8 上位机。从应用启动跟到工站响应 PLC 请求，最后独立完成一个模拟电压检测工站。

## 在手机上继续

在能访问此私有仓库的新对话中，复制下面这句话即可。

```text
请用 GitHub 读取私有仓库 Luster978520/MPS 的 main 分支 study/PROGRESS.md，按里面的进度继续教我。有待答题时先出一题，等我回答再批改。进入新知识时请先结合项目讲解。
```

如果已经写好答案，把答案一起发过去，末尾加一句「先批改我已提交的题」。如果新对话读不到私有仓库，在登录 GitHub 后打开 [PROGRESS.md](study/PROGRESS.md)，复制正文或把这个文件发到对话里。它包含当前题目和读题所需的代码。

## 学习资料

- [学习进度与待答题](study/PROGRESS.md) 记录已完成的课、历次分数、薄弱点和下一步。换设备从这里接续。
- [8 周学习计划](study/PLAN.md) 按天列出任务、源码线索和每周验收目标。
- [课堂复习](study/REVIEW.md) 整理前三课的问答、错因和源码位置，建议答完题再看。
- [项目开发文档](MPS开发文档.md) 可按章节查阅架构、配置、PLC、MES 和数据存储。
- [在线交互清单](https://prism-atlas-wpf-92c.branchingspark1.chatgpt.site/#project) 方便日常勾选。浏览器勾选和 GitHub 文档分别保存。

## 每次课后

需要跨设备保存本次学习结果时，可在当前对话发送下面这句话。

```text
请把这次已批改的成绩、错因、下一道待答题和必要示例更新到 Luster978520/MPS 的 study/PROGRESS.md。整课完成后再更新 study/PLAN.md 的勾选。只改学习文档，提交后给我链接。
```

实际保存以 GitHub 上的提交为准。学习时可直接查看 [解决方案](MPS.sln) 和 [应用入口](MPS.Apps/App.xaml.cs#L57)。真实程序启动时会关闭 PLC 与 MES 模拟开关，动手练习使用独立的模拟示例。
