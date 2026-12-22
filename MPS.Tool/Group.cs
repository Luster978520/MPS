using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MPS.Tool
{
    public class Group
    {
        public List<Tag> Tags { get; private set; }
        private Dictionary<string, Tag> _TagsDictionary { get; set; }
        public Dictionary<string, Tag> TagsDictionary { get { return _TagsDictionary; } }
        private CancellationTokenSource _cancelTask;
        private readonly List<System.Threading.Tasks.Task> _runTasks = new List<System.Threading.Tasks.Task>();
        public string GroupName { get; private set; }
        /// <summary>变量表显示名（即 GroupName）</summary>
        public string DisplayName => GroupName;
        public List<Connection> Connections { get; private set; }
        private Server server;
        public string Pn { get; private set; }

        /// <summary>
        /// 从数据库变量定义构建 Group（不读文件）。
        /// 由 BusinessCore 提供变量定义列表，此处负责按 IP 去重建立 PLC 连接、构建 Tag 字典并启动轮询。
        /// </summary>
        public Group(string groupName, Server server, List<TagDefinition> defs)
        {
            this.server = server;
            this.Pn = null;
            this.GroupName = groupName;
            Tags = new List<Tag>();
            _TagsDictionary = new Dictionary<string, Tag>();
            Connections = new List<Connection>();
            _cancelTask = new CancellationTokenSource();

            Dictionary<Connection, List<Tag>> connectionTags = new Dictionary<Connection, List<Tag>>();
            HashSet<string> tagNameSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (defs != null)
            {
                foreach (var def in defs)
                {
                    if (def == null || string.IsNullOrWhiteSpace(def.TagName)) continue;
                    if (!tagNameSet.Add(def.TagName))
                        throw new ArgumentOutOfRangeException($"Tag {def.TagName} exist");

                    IComProtocol comProtocol = null;
                    int port = 0;
                    string protocol = (def.Protocol ?? "").Trim().ToUpper();

                    // 全局模拟开关开启时，替换为模拟协议（不连真实 PLC）
                    if (PlcSimulation.Enabled)
                    {
                        comProtocol = new SimulationProtocol(def.IP);
                        port = 102;
                    }
                    else
                    {
                        // 协议选择：优先使用系统设置中的全局协议开关（一键切换所有变量的连接方式）；
                        // 未设置时回退到变量表 TagDefinition.Protocol 的单条配置。
                        //   "SIEMENSS7"     -> libnodave（原生 ISO-over-TCP）
                        //   "SIEMENSS7PLUS" -> S7.Net Plus（lib\S7.Net.dll，需 bindingRedirect 配合）
                        string effectiveProtocol = (PlcProtocolMode.Protocol ?? "").Trim().ToUpper();
                        if (string.IsNullOrEmpty(effectiveProtocol))
                            effectiveProtocol = protocol;

                        switch (effectiveProtocol)
                        {
                            case "SIEMENSS7":
                                comProtocol = new SiemensS7(def.IP);
                                port = 102;
                                break;

                            case "SIEMENSS7PLUS":
                                comProtocol = new SiemensS7Plus(def.IP);
                                port = 102;
                                break;
                        }
                    }

                    if (comProtocol == null)
                        throw new ArgumentOutOfRangeException($"In Group ctor, protocol not exist: {def.Protocol}");

                    if (!Enum.TryParse((def.DataType ?? "").Trim().ToUpper(), out DataType dataType))
                        throw new ArgumentOutOfRangeException($"In Group ctor, datatype invalid: {def.DataType}");

                    Connection conn = server.GetConnection(comProtocol, def.IP, port);
                    Tag tag = new Tag(conn, def.TagName, def.DbNumber, def.StartAddress, def.Length, dataType, def.Bit, groupName);
                    tag.Remark = def.Remark;

                    if (!Connections.Contains(conn))
                        Connections.Add(conn);
                    if (!connectionTags.ContainsKey(conn))
                        connectionTags[conn] = new List<Tag>();
                    connectionTags[conn].Add(tag);

                    Tags.Add(tag);
                    _TagsDictionary.Add(tag.TagName, tag);
                }
            }

            foreach (var kvp in connectionTags)
            {
                // 先移除本 Group 在该共享 Connection 上的旧 Tag，避免新 Tag（同 key）被去重跳过导致"插入变量后不加载"
                kvp.Key.RemoveTagsByGroup(groupName);
                kvp.Key.AddTags(kvp.Value);
                var task = Task.Factory.StartNew(() => kvp.Key.Run(_cancelTask), TaskCreationOptions.LongRunning);
                _runTasks.Add(task);
            }

            server.AddGroup(this);
        }

        public Tag GetTag(string tagName)
        {
            if (tagName == null)
            {
                return null;
            }
            return TagsDictionary.ContainsKey(tagName) ? TagsDictionary[tagName] : null;
        }

        /// <summary>停止本 Group 的 PLC 轮询并释放（变量变更重建时调用）。</summary>
        public void Shutdown()
        {
            try { _cancelTask.Cancel(); } catch { }
            // 不阻塞等待：轮询线程可能正卡在阻塞式 socket 读（libnodave timeout 3s），
            // Cancel 无法打断进行中的读，WaitAll 必然空等满超时（实测 2s×N，是重建慢的主因）。
            // 依赖 Connection 的代次机制：新一代 Run 启动后旧线程会自行退出，无需在此同步等待。
            _runTasks.Clear();
        }
    }
}
