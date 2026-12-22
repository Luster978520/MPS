using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Collections;
using System.Threading;

namespace MPS.Tool
{
    public class Connection
    {
        private readonly int MaxLength = 210;
        private readonly object locker = new object();
        public string IP { get; private set; }
        public int Port { get; private set; }
        public bool Connected { get { return ComProtocol.Connected; } }
        public List<Tag> Tags { get; private set; }
        public int CycleTime { get; private set; }
        private List<Interpreter> TagGroups;
        internal IComProtocol ComProtocol;
        public Connection(IComProtocol comProtocol, string ip, int port)
        {
            ComProtocol = comProtocol;
            this.IP = ip;
            this.Port = port;
            Tags = new List<Tag>();
        }
        public void AddTag(Tag tag)
        {
            lock (locker)
            {
                bool flag = true;
                foreach (var item in Tags)
                {
                    // 跨变量表(Group)的同名同址标签视为不同，避免误丢；GroupName 为 null 时退回 Equals 语义
                    bool sameGroup = (item.GroupName == tag.GroupName);
                    if (sameGroup && tag.Equals(item))
                    {
                        flag = false;
                        break;
                    }
                }
                if (flag)
                {
                    Tags.Add(tag);
                }
                Tags.Sort();
                InterpreterTags(Tags);
            }

        }

        /// <summary>
        /// 批量添加Tag，只在最后排序和解析一次，大幅提升性能。
        /// 去重键含 GroupName：不同变量表(Group)即使 TagName/DbNr/地址相同，也各自纳入轮询，
        /// 避免跨表去重把后加载 Group 的标签丢弃（丢掉的 Group 标签将永不被轮询，Available 恒为 false）。
        /// </summary>
        public void AddTags(IEnumerable<Tag> tagsToAdd)
        {
            lock (locker)
            {

                HashSet<string> existingKeys = new HashSet<string>();
                foreach (var item in Tags)
                {
                    existingKeys.Add($"{item.GroupName}|{item.Dbnr}_{item.StartAddress}_{item.DataBit}_{item.TagName}");
                }

                foreach (var tag in tagsToAdd)
                {
                    string key = $"{tag.GroupName}|{tag.Dbnr}_{tag.StartAddress}_{tag.DataBit}_{tag.TagName}";
                    if (!existingKeys.Contains(key))
                    {
                        Tags.Add(tag);
                        existingKeys.Add(key);
                    }
                }

                Tags.Sort();
                InterpreterTags(Tags);
            }
        }
        public void WriteTagValue(Tag tag, object value)
        {
            if (value == null) return;
            int index = 0;
            do
            {
                index++;
                byte[] buffer = DataConvert.GetTagBytes(tag, value);

                bool flag = false;
                if (tag.DataType == DataType.BIT)
                {
                    ComProtocol.WriteBit(tag.Dbnr, tag.StartAddress, buffer, tag.DataBit, out flag);
                }
                else
                {
                    ComProtocol.WriteBytes(tag.Dbnr, tag.StartAddress, buffer, out flag);
                }
                if (!flag) continue;

                TagResult obj = ReadTag(tag);
                string currentValue = obj?.Value?.ToString();
                string targetValue = value?.ToString();

                if (currentValue == targetValue)
                    break;
            } while (index < retryTimes);
        }
        #region 获取buffer

        #endregion

        private void Connect()
        {
            ComProtocol.Connect();
        }
        //将要写入的tag转成byte[] 

        public TagResult ReadTag(Tag tag)
        {
            TagResult result = new TagResult();
            bool flag = false;
            byte[] tempBytes = ComProtocol.ReadBytes(tag.Dbnr, tag.StartAddress, tag.DataLength, out flag);

            object obj = DataConvert.GetTagValue(tag, tempBytes);
            result.SetValue(obj);
            result.SetAvailable(flag);
            return result;

        }
public void ReadTags()
        {
            if (Connected)
            {
                // 在锁内获取TagGroups的快照，避免并发修改问题
                List<Interpreter> tagGroupsSnapshot;
                lock (locker)
                {
                    if (TagGroups == null || TagGroups.Count == 0)
                        return;
                    tagGroupsSnapshot = new List<Interpreter>(TagGroups);
                }

                // 同步读取（PLC 轮询本就在后台线程，无需再开 Task 造成线程/内存压力）
                for (int i = tagGroupsSnapshot.Count - 1; i >= 0; i--)
                {
                    bool flag = true;
                    Interpreter currentGroup = tagGroupsSnapshot[i];

                    int expectedLength = currentGroup.Length;
                    byte[] buffer = ComProtocol.ReadBytes(currentGroup.DbNr, currentGroup.Start, expectedLength, out flag);

                    // 验证返回的数据长度是否正确
                    if (buffer == null || buffer.Length != expectedLength)
                    {
                        flag = false;
                    }

                    currentGroup.GetResult(buffer, flag);
                }
            }
            else
            {
                Connect();
            }
        }

        // 轮询代次：每次 Run 启动都递增。只有最新代次有权轮询，
        // 旧代次线程（其 Group 已 Shutdown）发现自己是旧代后立即退出，
        // 不再与新 Group 争夺轮询权，也不会阻塞重建流程。
        private long _runGeneration = 0;

        public void Run(CancellationTokenSource _cancelToken)
        {
            long myGeneration;
            lock (locker)
            {
                // 作为本次接管者：提升代次，任何更早的线程都会被判定为旧代并退出
                myGeneration = ++_runGeneration;
            }

            while (!_cancelToken.IsCancellationRequested)
            {
                // 若已有更新代次的线程接管（新一代 Group 已启动），本线程立即退出
                lock (locker)
                {
                    if (myGeneration != _runGeneration)
                        return;
                }

                try
                {
                    ReadTags();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Connection.Run ReadTags failed: {ex.Message}");
                }
                System.Threading.Thread.Sleep(30);
            }

            // 退出时不再清空共享 Tags；此处保持 lock 作为内存屏障，
            // 确保代次判断对其它线程可见。
            lock (locker)
            {
                // 无需额外操作：仅靠代次比对决定是否退出
            }
        }

        /// <summary>
        /// 移除指定 Group 在共享 Connection 上的旧 Tag 并重建解析分组。
        /// 用于重建/重新加载变量时，先剔除该 Group 的旧 Tag 对象，使新 Tag（同 key）能正常加入而不被去重跳过。
        /// 只影响指定 Group，不影响同一 Connection 上其它 Group 的 Tag。
        /// </summary>
        public void RemoveTagsByGroup(string groupName)
        {
            lock (locker)
            {
                Tags.RemoveAll(t => string.Equals(t.GroupName, groupName, StringComparison.OrdinalIgnoreCase));
                Tags.Sort();
                InterpreterTags(Tags);
            }
        }

        internal class Interpreter
        {
            public Interpreter(List<Tag> tags)
            {
                results = new List<TagResult>();
                this.tags = tags;
                this.Start = tags[0].StartAddress;
                // 防御：长度不为负（防止地址乱序/重叠导致整段读取异常）
                int span = tags[tags.Count - 1].StartAddress - tags[0].StartAddress + tags[tags.Count - 1].DataLength;
                this.Length = span > 0 ? span : 0;
                this.DbNr = tags[0].Dbnr;
            }
            public List<Tag> tags { get; private set; }
            public List<TagResult> results { get; private set; }
            public int Start { get; private set; }
            public int Length { get; private set; }
            public int DbNr { get; private set; }
            //将结果解析写入到tags中
            public void GetResult(byte[] bytes, bool valid)
            {
                // 如果数据无效或为空，将所有tag标记为不可用
                if (bytes == null || !valid)
                {
                    foreach (var tag in tags)
                    {
                        tag.Result.SetAvailable(false);
                        tag.Result.SetValue(null);
                    }
                    return;
                }

                int expectedLength = tags[tags.Count - 1].StartAddress + tags[tags.Count - 1].DataLength - tags[0].StartAddress;
                // 如果长度不匹配，将所有tag标记为不可用，而不是抛出异常
                if (bytes.Length != expectedLength)
                {
                    foreach (var tag in tags)
                    {
                        tag.Result.SetAvailable(false);
                        tag.Result.SetValue(null);
                    }
                    return;
                }

                int offset = tags[0].StartAddress;
                //解析数据并写入到tags中
                foreach (var tag in tags)
                {
                    int srcIdx = tag.StartAddress - offset;
                    // 防御：越界(负索引或超长)时不抛异常打断整组，仅将该tag标为不可用后跳过
                    if (srcIdx < 0 || srcIdx + tag.DataLength > bytes.Length)
                    {
                        tag.Result.SetAvailable(false);
                        tag.Result.SetValue(null);
                        continue;
                    }
                    byte[] tempBytes = new byte[tag.DataLength];
                    Array.Copy(bytes, srcIdx, tempBytes, 0, tag.DataLength);
                    object obj = DataConvert.GetTagValue(tag, tempBytes);
                    tag.Result.SetValue(obj);
                    tag.Result.SetAvailable(true);
                }
            }

        }
        public override bool Equals(object obj)
        {
            if (obj is Connection)
            {
                Connection conn = (Connection)obj;
                return conn.IP == IP && conn.ComProtocol.Equals(ComProtocol);
            }
            else
            {
                return false;
            }
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = 17;
                hash = hash * 23 + (IP?.GetHashCode() ?? 0);
                hash = hash * 23 + (ComProtocol?.GetHashCode() ?? 0);
                return hash;
            }
        }
        private void InterpreterTags(List<Tag> tags)
        {
            TagGroups = new List<Interpreter>();
            if (tags == null || tags.Count == 0)
            {
                return;   // 空列表：无 Tag 可解析，TagGroups 保持空
            }
            Tag tempTag = tags[0];
            int tagIndex = 0;
            List<Tag> tagList = new List<Tag>();
            tagList.Add(tempTag);
            if (tags.Count == 1)
            {
                Interpreter tempInterpreter = new Interpreter(tagList);
                TagGroups.Add(tempInterpreter);
                return;
            }
            for (int i = 1; i < tags.Count; i++)
            {
                if (tempTag.Dbnr != tags[i].Dbnr)
                {
                    //创建taggroup，
                    Interpreter tempInterpreter = new Interpreter(tagList);
                    TagGroups.Add(tempInterpreter);
                    //重置tempTag
                    tempTag = tags[i];
                    tagIndex = i;
                    tagList = new List<Tag>();
                    tagList.Add(tempTag);
                }
                else
                {
                    if (tags[i].StartAddress - tempTag.StartAddress + tags[i].DataLength <= MaxLength)
                    {
                        tagList.Add(tags[i]);
                    }
                    else
                    {
                        Interpreter tempInterpreter = new Interpreter(tagList);
                        TagGroups.Add(tempInterpreter);
                        //重置tempTag
                        tempTag = tags[i];
                        tagIndex = i;
                        tagList = new List<Tag>();
                        tagList.Add(tags[i]);
                    }
                }
                if (i == tags.Count - 1)
                {
                    Interpreter tempInterpreter = new Interpreter(tagList);
                    TagGroups.Add(tempInterpreter);
                }
            }
        }
        #region 读取方法
        #endregion
        private readonly int retryTimes = 3;
    }
}