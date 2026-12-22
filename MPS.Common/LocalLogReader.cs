using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MPS.Common.Models;

namespace MPS.Common
{
    public enum LogType { All, Run, Mes, Error }

    /// <summary>
    /// 日志读取器（增量 + 固定 UTF-8 + 只读最新活跃文件）。
    ///
    /// 针对生产设备磁盘 IO 压力的设计：
    ///  1) 增量读取：每个目录只跟踪“最后写入的 1 个活跃文件”，缓存其已读偏移 offset，
    ///     刷新时仅 Seek 到 offset 读取“新增”字节；文件未变化 => 0 次 I/O。
    ///  2) 稳健偏移：offset 总是停在“最后一个完整行之后”。用字节扫描定位文件内最后的
    ///     '\n'(0x0A)——UTF-8 中 0x0A 恒为单字节、不会出现在多字节字符内部，因此可安全
    ///     定位完整行边界；末尾若出现“半行”（NLog 正在写），该半行不解析、也不计入 offset，
    ///     等它写完整后下一帧再读，避免乱字符/残缺行。
    ///  3) 固定 UTF-8(BOM) 单遍读取：不再调用 EncodingHelper 的 DetectEncoding + ReadAllText
    ///     （那会让无 BOM 文件整读两遍）。日志由本程序写入，恒为 UTF-8(BOM)。
    ///  4) 只读最新文件：不做历史日志查询，跨天只读当天最新文件。
    /// 线程安全：内部用锁保护状态（DispatcherTimer 与语言切换可能并发调用）。
    /// </summary>
    public static class LocalLogReader
    {
        /// <summary>每个目录缓存的最近行数上限。
        /// 需要同时容纳「今天的新日志」和「回填的历史」，故取界面显示条数(200)的 10 倍，
        /// 避免今天日志一多就把历史挤出可见范围、导致反复回填。</summary>
        private const int Cap = 2000;

        /// <summary>单次增量读取上限（防止极端大文件一次性读爆内存），4MB。</summary>
        private const int MaxChunkBytes = 1 << 22;

        /// <summary>历史回填：向过去最多回溯的天数（避免为了凑数把几年的历史都翻一遍）。</summary>
        private const int BackfillMaxDays = 30;

        /// <summary>历史回填：单次回填累计读取的字节上限（8MB），超出即停止，防止日志刷屏时首屏卡顿。</summary>
        private const int BackfillMaxBytes = 1 << 23;

        /// <summary>历史回填：缓存中凑够多少条即可停止向前翻（与界面显示条数一致）。</summary>
        private const int BackfillTarget = 200;

        private static readonly object _lock = new object();

        private sealed class DirState
        {
            public string ActivePath;
            public long Offset;                 // 最后完整行之后的字节偏移
            public List<LogModel> Items = new List<LogModel>();   // 最近行，新在前
            public string LastFilter;           // 上次读取使用的 interfaceName，切换分组时缓存失效重读
            /// <summary>当前过滤条件下是否已执行过历史回填（仅用于诊断/排障，不参与判断）。</summary>
            public bool Backfilled;
        }

        private static readonly Dictionary<string, DirState> _states =
            new Dictionary<string, DirState>(StringComparer.OrdinalIgnoreCase);

        private static string LogBaseDir
        {
            get
            {
                var path = SystemConfigManager.Instance.Config.LogSettings.RunLogPath;
                if (string.IsNullOrWhiteSpace(path))
                    path = @"D:\MPSlog";
                return path;
            }
        }

        private static string GetLogDir(LogType type)
        {
            switch (type)
            {
                case LogType.Run: return Path.Combine(LogBaseDir, "run");
                case LogType.Mes: return Path.Combine(LogBaseDir, "mes");
                case LogType.Error: return Path.Combine(LogBaseDir, "error");
                default: return LogBaseDir;
            }
        }

        public static List<LogModel> ReadLogs(LogType type = LogType.All, string interfaceName = null, int take = 200)
        {
            lock (_lock)
            {
                var dirs = type == LogType.All
                    ? new[] { GetLogDir(LogType.Run), GetLogDir(LogType.Mes), GetLogDir(LogType.Error) }
                    : new[] { GetLogDir(type) };

                foreach (var dir in dirs)
                {
                    if (!Directory.Exists(dir)) continue;
                    string source = GetSourceType(dir);
                    DirState st = GetState(dir);
                    RefreshActive(st, dir, source, interfaceName);
                }

                // 只汇总本次请求涉及的目录：缓存是全局共享的，若遍历全部 _states
                // 会把其它类型（mes/error）的旧数据混进来（例如选 Run 时出现 MES 记录）。
                // 历史回填会把多个文件的行合并进缓存，跨文件边界可能出现重复行，故按
                // (时间 + 来源 + 级别 + 原始内容) 去重，避免界面出现重复条目。
                var result = new List<LogModel>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var dir in dirs)
                {
                    if (!_states.TryGetValue(dir, out var st) || st.Items == null || st.Items.Count == 0)
                        continue;
                    foreach (var item in st.Items)
                    {
                        string key = item.RecordTime.Ticks.ToString() + "|" + item.LogType + "|"
                                   + item.Level + "|" + item.RawMessage;
                        if (seen.Add(key)) result.Add(item);
                    }
                }
                return result.OrderByDescending(l => l.RecordTime).Take(take).ToList();
            }
        }

        public static List<LogModel> ReadLogsByDateRange(DateTime start, DateTime end, LogType type = LogType.All, string interfaceName = null, int take = 200)
        {
            // 实时场景只看最新日志；日期过滤基于增量读数对当天日志二次过滤。
            var all = ReadLogs(type, interfaceName, take * 3);
            return all.Where(l => l.RecordTime >= start && l.RecordTime <= end)
                      .OrderByDescending(l => l.RecordTime)
                      .Take(take)
                      .ToList();
        }

        /// <summary>
        /// 历史日志查询：按日期范围读取任意日期的 .log 文件，返回该时间区间内的最新 take 条。
        /// 不写入增量缓存，不影响主界面实时刷新。日志存储为 MPSlog\{run|mes|error}\yyyy-MM\{yyyy-MM-dd}.log，
        /// 因此按“文件名日期”定位，只读取与查询范围有交叠的文件，固定 UTF-8(BOM) 单遍读取。
        /// </summary>
        public static List<LogModel> ReadLogsByDateRangeFull(DateTime start, DateTime end, LogType type = LogType.All, string interfaceName = null, int take = 200, string productId = null)
        {
            var dirs = type == LogType.All
                ? new[] { GetLogDir(LogType.Run), GetLogDir(LogType.Mes), GetLogDir(LogType.Error) }
                : new[] { GetLogDir(type) };

            DateTime startDay = start.Date;
            DateTime endDay = end.Date;
            var result = new List<LogModel>();

            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                string source = GetSourceType(dir);

                var files = Directory.GetFiles(dir, "*.log", SearchOption.AllDirectories);
                foreach (var file in files)
                {
                    if (!TryGetFileDay(file, out DateTime fileDay)) continue;
                    if (fileDay < startDay || fileDay > endDay) continue;   // 只读与范围有交叠的文件
                    ReadWholeFile(file, source, interfaceName, productId, start, end, result);
                }
            }

            return result.OrderByDescending(l => l.RecordTime).Take(take).ToList();
        }

        /// <summary>从文件名（yyyy-MM-dd.log）解析所属日期。</summary>
        private static bool TryGetFileDay(string file, out DateTime day)
        {
            string name = Path.GetFileNameWithoutExtension(file);   // yyyy-MM-dd
            day = DateTime.MinValue;
            return DateTime.TryParseExact(name, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out day);
        }

        /// <summary>读单个历史文件的全部行，把落在 [start, end]、匹配工位且匹配产品ID(模糊)的行收集到 result。</summary>
        private static void ReadWholeFile(string file, string source, string interfaceName, string productId,
            DateTime start, DateTime end, List<LogModel> result)
        {
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read,
                            FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, new UTF8Encoding(false, false)))   // 自动跳过 BOM
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        var log = ParseLine(line, source);
                        if (log == null) continue;
                        if (log.RecordTime < start || log.RecordTime > end) continue;
                        if (interfaceName != null && interfaceName != "全部日志" && log.InterfaceName != interfaceName) continue;
                        if (!string.IsNullOrWhiteSpace(productId) && (log.ProductID?.IndexOf(productId, StringComparison.OrdinalIgnoreCase) ?? -1) < 0) continue;
                        result.Add(log);
                    }
                }
            }
            catch
            {
                // 读取失败跳过该文件（并发/占用不致命）
            }
        }

        /// <summary>主动清空所有缓存（切换工位/强制重读/排障时调用）。</summary>
        public static void ResetCache()
        {
            lock (_lock)
            {
                _states.Clear();
            }
        }

        private static DirState GetState(string dir)
        {
            if (!_states.TryGetValue(dir, out var st))
            {
                st = new DirState();
                _states[dir] = st;
            }
            return st;
        }

        /// <summary>定位目录当前活跃文件（最后写入的最新 .log），若变化则重置状态后增量读取。</summary>
        private static void RefreshActive(DirState st, string dir, string source, string interfaceName)
        {
            // 分组过滤条件变化：缓存按旧条件过滤，直接失效重读（重置偏移全量读取）
            if (st.LastFilter != (interfaceName ?? ""))
            {
                st.LastFilter = interfaceName ?? "";
                st.Offset = 0;
                st.Items = new List<LogModel>();
                st.Backfilled = false;
                st.ActivePath = null;
            }

            string active = FindActiveLogFile(dir);
            if (string.IsNullOrEmpty(active)) return;

            if (st.ActivePath != active)
            {
                // 跨天/切文件：偏移归零，只重读新活跃文件。
                // 注意：不清空 Items —— 旧文件的行仍属于“最近日志”，保留下来供界面继续显示；
                // 只有同一时间戳区间内才有必要去重，见下方 MergeSort 阶段。
                st.ActivePath = active;
                st.Offset = 0;
            }
            AppendNewLines(st, active, source, interfaceName);

            // 保证界面可见区（前 BackfillTarget 条）填满，且其中包含今天之前的日志。
            //
            // 为什么不只做一次回填：新日志不断插到头部，会把历史行一路挤出可见区，
            // 回填只做一次就会出现「界面永远只剩今天的日志」（历史看似丢失）。
            // 为什么缺口要按「可见区」算，而不是按 Items.Count：缓存可能堆了几千条今天的行，
            // Items.Count 早已超过 BackfillTarget，按条数算缺口会得到 0，历史永远补不上。
            DateTime todayDate = DateTime.Today;
            var view = st.Items.Take(BackfillTarget).ToList();
            int histInView = view.Count(x => x.RecordTime.Date < todayDate);

            // 只做一次回填的代价：可见区已满 且 历史占比达标（至少 1/8）→ 够用，不读盘。
            // 这两个条件必须同时满足，否则「历史够了但只有 28 条」就不会继续填满可见区。
            if (view.Count >= BackfillTarget && histInView * 8 >= BackfillTarget) return;

            // 先给历史腾位置（今天的行占满可见区时，裁掉过量的今天日志），
            // 再补两样东西：① 补满可见区；② 保证历史至少有 1/8 可见区。
            int needMore = Math.Max(BackfillTarget - view.Count,                   // ① 填满可见区
                                    Math.Max(BackfillTarget / 8 - histInView, 0)); // ② 历史配额
            if (needMore <= 0) return;

            TrimTodayOverflow(st, todayDate, Math.Max(BackfillTarget / 8 - histInView, 1));

            BackfillHistory(st, dir, source, interfaceName, active, needMore);
            st.Backfilled = true;
        }

        /// <summary>
        /// 让历史行有机会进入可见区：如果「今天的行」在可见区里把位置占满，
        /// 只保留最近的 BackfillTarget - reserveRecent 条今天日志，其余从缓存删掉。
        /// 视觉上仍是「最近 N 条」，只是保证其中留出 historyReserve 个位置给历史，避免历史永不显示。
        /// </summary>
        private static void TrimTodayOverflow(DirState st, DateTime today, int historyReserve)
        {
            // 缓存里今天的行只保留 BackfillTarget - historyReserve 条（新的留着，旧的丢掉）
            int keepToday = Math.Max(1, BackfillTarget - historyReserve);
            int seenToday = 0;
            int removeFrom = -1;

            for (int i = 0; i < st.Items.Count; i++)
            {
                if (st.Items[i].RecordTime.Date >= today)
                {
                    seenToday++;
                    if (seenToday > keepToday) { removeFrom = i; break; }
                }
            }
            // 今天的行超过保留量：把它们之后（更旧）的行全部清掉，
            // 否则旧的历史行会夹在中间，导致「时间不连续」且新回填的行排到最后。
            if (removeFrom >= 0 && removeFrom < st.Items.Count)
                st.Items.RemoveRange(removeFrom, st.Items.Count - removeFrom);
        }

        /// <summary>
        /// 历史回填：从今天往前逐日读取，把历史行追加到缓存末尾（Items 约定新在前），
        /// 直到补够 <paramref name="needMore"/> 条历史，或触达 BackfillMaxDays / BackfillMaxBytes 上限。
        ///
        /// 只负责“把历史补进缓存”，已存在的行不动；补够即 return，重复调用无副作用。
        /// </summary>
        private static void BackfillHistory(DirState st, string dir, string source, string interfaceName,
                                            string activeFile, int needMore)
        {
            if (needMore <= 0) return;

            DateTime today = DateTime.Today;
            int bytesRead = 0;
            int added = 0;

            for (int i = 1; i <= BackfillMaxDays; i++)
            {
                if (bytesRead >= BackfillMaxBytes) break;
                if (added >= needMore) break;

                DateTime d = today.AddDays(-i);
                string file = Path.Combine(dir, d.ToString("yyyy-MM"), d.ToString("yyyy-MM-dd") + ".log");
                if (!File.Exists(file)) continue;

                long len;
                try { len = new FileInfo(file).Length; } catch { continue; }
                if (len <= 0) continue;
                if (bytesRead + len > BackfillMaxBytes) break;   // 该文件过大，停止（不读半截）

                var lines = ReadTailLines(file, source, interfaceName, needMore - added);
                bytesRead += (int)len;

                // 旧文件的行更新更早，插到列表末尾（Items 约定新在前）
                if (lines.Count > 0)
                {
                    for (int k = lines.Count - 1; k >= 0; k--)
                        st.Items.Add(lines[k]);
                    added += lines.Count;

                    // 追加后按 Cap 裁剪尾部，避免缓存无限增长
                    if (st.Items.Count > Cap)
                        st.Items.RemoveRange(Cap, st.Items.Count - Cap);
                }
            }
        }

        /// <summary>
        /// 读取单个历史文件的末尾若干行（凑够 take 条即止）。
        /// 文件按时间顺序追加，因此取文件尾部就是“最新的 take 条”。
        /// 从文件尾部按块反向读取：先读末 64KB，不够再往前扩一块，避免整读大文件
        /// （原实现 ReadLine 把整个文件读进内存再取尾，文件越大越慢）。
        /// </summary>
        private static List<LogModel> ReadTailLines(string file, string source, string interfaceName, int take)
        {
            var result = new List<LogModel>();
            if (take <= 0) return result;

            const int BlockSize = 64 * 1024;
            const int MaxReadSize = 4 * 1024 * 1024;   // 最多回读 4MB，防极端大文件
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read,
                            FileShare.ReadWrite | FileShare.Delete))
                {
                    long fileLen = fs.Length;
                    if (fileLen <= 0) return result;

                    int readSize = (int)Math.Min(BlockSize, fileLen);
                    while (true)
                    {
                        long start = fileLen - readSize;
                        fs.Seek(start, SeekOrigin.Begin);

                        byte[] buf = new byte[readSize];
                        int got = 0;
                        while (got < readSize)
                        {
                            int r = fs.Read(buf, got, readSize - got);
                            if (r <= 0) break;
                            got += r;
                        }

                        // 从尾部往前取行（新 → 旧）
                        result.Clear();
                        var utf8 = new UTF8Encoding(false, false);
                        int lineEnd = got;          // 当前行结束位置（不含）
                        int idx = got - 1;

                        while (idx >= 0 && result.Count < take)
                        {
                            if (buf[idx] == 0x0A)
                            {
                                int lineStart = idx + 1;
                                int lineStop = lineEnd;
                                lineEnd = idx;   // 下一行的结束位置
                                // 去掉行尾 \r
                                if (lineStop > lineStart && buf[lineStop - 1] == 0x0D) lineStop--;

                                if (lineStop > lineStart)
                                {
                                    string line = utf8.GetString(buf, lineStart, lineStop - lineStart).TrimStart('\uFEFF');
                                    var log = ParseLine(line, source);
                                    if (log != null &&
                                        (interfaceName == null || interfaceName == "全部日志" || log.InterfaceName == interfaceName))
                                    {
                                        result.Add(log);
                                    }
                                }
                            }
                            idx--;
                        }

                        // 够数了，或者已读到文件开头，就结束
                        if (result.Count >= take) break;
                        if (start == 0) break;

                        // 不够则再往前扩一块
                        if (readSize >= MaxReadSize) break;
                        readSize = (int)Math.Min(readSize * 4L, Math.Min(MaxReadSize, fileLen));

                        // 如果已扩到全文件大小，下一轮 start 会是 0
                        if (readSize >= fileLen) readSize = (int)fileLen;
                    }
                }
            }
            catch
            {
                // 读取失败跳过该文件（并发/占用不致命）
            }
            return result;
        }

        /// <summary>
        /// 定位当前“活跃”日志文件（正在进行写入的文件）。
        /// 由于日志按 MPSlog\{run|mes|error}\yyyy-MM\{yyyy-MM-dd}.log 组织且持续追加，
        /// 活跃文件必然是“今天”或“昨天/更近几天”的文件，故按日期直接构造候选路径并检测存在性，
        /// 避免每次刷新枚举整个目录内全部历史文件并逐一 GetLastWriteTimeUtc（按年月累积文件多时元数据 IO 大）。
        /// 极端情况下（停机数天后开机）日期候选都查不到时再回退一次单次枚举按最后写入定位。
        /// </summary>
        private static string FindActiveLogFile(string dir)
        {
            DateTime today = DateTime.Today;
            // 快速路径：最近 3 天（当天、昨天、前天）按约定文件名直接探活，零目录枚举。
            for (int i = 0; i < 3; i++)
            {
                DateTime d = today.AddDays(-i);
                string candidate = Path.Combine(dir, d.ToString("yyyy-MM"), d.ToString("yyyy-MM-dd") + ".log");
                if (File.Exists(candidate))
                    return candidate;
            }

            // 兜底：日期规律不匹配时，回退到“整个目录最后写入的 .log”（一次枚举）。
            try
            {
                return Directory.GetFiles(dir, "*.log", SearchOption.AllDirectories)
                                .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
                                .FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 对活跃文件做增量读取：只读 [Offset, 当前长度) 的新增字节，
        /// 解析其中的“完整行”，Offset 推进到最后一个完整行之后。
        /// </summary>
        private static void AppendNewLines(DirState st, string file, string source, string interfaceName)
        {
            long curLen;
            try
            {
                curLen = new FileInfo(file).Length;
            }
            catch
            {
                return;
            }

            // 文件被轮转/截断：从头重读
            if (curLen < st.Offset)
            {
                st.Offset = 0;
                st.Items = new List<LogModel>();
            }
            if (curLen <= st.Offset) return;   // 文件未变化：0 次读取

            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = st.Offset;
                    // 首次读跳过 UTF-8 BOM
                    if (start == 0 && curLen >= 3)
                    {
                        fs.Seek(0, SeekOrigin.Begin);
                        int b0 = fs.ReadByte(), b1 = fs.ReadByte(), b2 = fs.ReadByte();
                        if (b0 == 0xEF && b1 == 0xBB && b2 == 0xBF)
                        {
                            start = 3;
                            st.Offset = 3;
                        }
                        if (curLen <= start) return;
                    }

                    fs.Seek(start, SeekOrigin.Begin);
                    long remain = curLen - start;
                    int toRead = (int)Math.Min(remain, (long)MaxChunkBytes);
                    byte[] buf = new byte[toRead];
                    int got = 0;
                    while (got < toRead)
                    {
                        int r = fs.Read(buf, got, toRead - got);
                        if (r <= 0) break;
                        got += r;
                    }
                    if (got <= 0) return;

                    // 查找最后一个完整行的结束位置（字节级）：最后一个 '\n'(0x0A)。
                    // UTF-8 中 0x0A 恒为单字节且不会出现在多字节字符内部，字节扫描安全。
                    int lastNl = -1;
                    for (int i = got - 1; i >= 0; i--)
                    {
                        if (buf[i] == 0x0A)
                        {
                            lastNl = i;
                            break;
                        }
                    }

                    long newOffset;
                    if (lastNl >= 0)
                    {
                        var utf8 = new UTF8Encoding(false, false);   // 宽松解码，容忍极端半字符
                        int lineStart = 0;
                        for (int i = 0; i <= lastNl; i++)
                        {
                            if (buf[i] == 0x0A)
                            {
                                int end = i;
                                if (end > lineStart && buf[end - 1] == 0x0D) end--;   // 去行尾 \r
                                if (end > lineStart)
                                {
                                    string line = utf8.GetString(buf, lineStart, end - lineStart);
                                    var log = ParseLine(line, source);
                                    if (log != null &&
                                        (interfaceName == null || interfaceName == "全部日志" || log.InterfaceName == interfaceName))
                                    {
                                        st.Items.Insert(0, log);   // 新行在前
                                    }
                                }
                                lineStart = i + 1;
                            }
                        }
                        newOffset = start + lastNl + 1;   // 停在最后完整行之后；末尾半行忽略
                    }
                    else
                    {
                        // 整段都是半行（正在写）：推进 offset 但不解析，等写完整后下一帧再读
                        newOffset = start + got;
                    }

                    if (st.Items.Count > Cap)
                        st.Items.RemoveRange(Cap, st.Items.Count - Cap);
                    st.Offset = newOffset;
                }
            }
            catch
            {
                // 并发读写/文件占用不致命，下帧重试
            }
        }

        private static LogModel ParseLine(string line, string sourceType)
        {
            var parts = line.Split('|');
            if (parts.Length < 6) return null;

            if (!DateTime.TryParse(parts[0].TrimStart('\uFEFF', ' '), out DateTime time)) return null;

            // 新布局含 LogKey 列（下标5）；旧 6 列布局无 LogKey。
            bool hasKey = parts.Length >= 7;
            string logKey = hasKey ? parts[5] : "";
            int msgStart = hasKey ? 6 : 5;
            string rawMessage = string.Join("|", parts, msgStart, parts.Length - msgStart).Trim();

            return new LogModel
            {
                RecordTime = time,
                LogType = sourceType,
                Level = parts[1],
                InterfaceName = parts[2],
                ProductID = parts[3],
                Result = parts[4],
                LogKey = logKey,
                RawMessage = rawMessage,
                // 混合展示：无参日志按界面语言重建，带参/旧日志回退落盘文本并做反向翻译
                Message = LogLocalizer.DisplayText(logKey, rawMessage)
            };
        }

        private static string GetSourceType(string dir)
        {
            string name = Path.GetFileName(dir?.TrimEnd('\\', '/')) ?? "";
            if (name.Equals("mes", StringComparison.OrdinalIgnoreCase)) return "MES";
            if (name.Equals("error", StringComparison.OrdinalIgnoreCase)) return "Error";
            return "Info";
        }
    }
}