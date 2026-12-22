using MPS.Common;
using MPS.Common.Models;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MPS.BusinessCore.Business.Heating
{
    // =====================================================================================
    // 本文件承载加热工位曲线采集的全部实现，共 4 个类（类名保持不变，外部调用方无需改动）：
    //
    //   1. HeatingPlcHelper            —— PLC 标签读取（采集类 + 出站类共用）
    //   2. HeatingRealtimeService      —— 实时曲线内存缓冲 + 数据变更通知（采集类写、界面读）
    //   3. HeatingCurveCsvExporter     —— 采集结束时导出本轮采样为 CSV（MESDATA）
    //   4. PlcProcessHeatingDataCollect—— 采集业务入口（框架按类型名反射创建）
    //
    // 数据流：PLC → 2 秒一轮 ReadRecord → ①CurveProcessRecord 表（全量）
    //                                   → ②HeatingRealtimeService（内存 300 条）→ 界面绘制
    //       DataRequest=false → 停止采集 → ③导出 CSV 到 MESDATA → 写 ResCode
    // =====================================================================================

    /// <summary>
    /// PLC 标签读取辅助。
    ///
    /// 约定：标签缺失直接抛异常（配置错误必须暴露，不能静默给 0）；
    /// 标签存在但值为空时给默认值（PLC 通信瞬断不应中断采集）。
    /// </summary>
    internal static class HeatingPlcHelper
    {
        /// <summary>读取字符串标签。</summary>
        public static string ReadString(Group group, string tagName)
        {
            Tag tag = group.GetTag(tagName);
            if (tag == null)
                throw new InvalidOperationException($"PLC变量[{tagName}]不存在，请检查配置文件");
            return tag.Result?.Value?.ToString()?.Trim() ?? "";
        }

        /// <summary>读取数值标签（FLOAT/SHORT/INT 等），无法解析时返回 0。</summary>
        public static double ReadDouble(Group group, string tagName)
        {
            Tag tag = group.GetTag(tagName);
            if (tag == null)
                throw new InvalidOperationException($"PLC变量[{tagName}]不存在，请检查配置文件");

            object value = tag.Result?.Value;
            if (value == null) return 0;
            if (value is double d) return d;
            if (value is float f) return f;

            if (value is IConvertible)
            {
                try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
                catch { return 0; }
            }

            double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            return d;
        }

        /// <summary>读取整型标签（按四舍五入取整）。</summary>
        public static int ReadInt(Group group, string tagName)
        {
            return (int)Math.Round(ReadDouble(group, tagName));
        }

        /// <summary>读取日期时间标签（DTL 会由 TagHelper 解析为 DateTime）。</summary>
        public static DateTime ReadDateTime(Group group, string tagName)
        {
            Tag tag = group.GetTag(tagName);
            if (tag == null)
                throw new InvalidOperationException($"PLC变量[{tagName}]不存在，请检查配置文件");

            var value = tag.Result?.Value;
            if (value is DateTime dt) return dt;
            DateTime.TryParse(value?.ToString(), out dt);
            return dt;
        }

        /// <summary>读取布尔标签；标签缺失抛异常，值不是布尔时按 false 处理。</summary>
        public static bool ReadBool(Group group, string tagName)
        {
            Tag tag = group.GetTag(tagName);
            if (tag == null)
                throw new InvalidOperationException($"PLC变量[{tagName}]不存在，请检查配置文件");

            return tag.Result?.Value is bool b && b;
        }
    }

    /// <summary>
    /// 加热过程实时数据服务（单例）。
    ///
    /// 采集线程通过 <see cref="PushRecord"/> 推送最新采样记录，
    /// UI 通过订阅 <see cref="DataUpdated"/> 事件被动刷新（推送模式，界面不轮询、不接触 PLC）。
    /// 每个工位保留最近 300 条滑动窗口（约 10 分钟 @2 秒采样间隔）。
    ///
    /// 注意：这里只做「实时显示」的内存缓冲，完整数据由采集类写入 DB 库。
    /// </summary>
    public sealed class HeatingRealtimeService
    {
        private const int MaxRecords = 300;

        private readonly object _lock = new object();
        private readonly Dictionary<string, List<CurveProcessRecord>> _data =
            new Dictionary<string, List<CurveProcessRecord>>();
        private readonly HashSet<string> _activeGroups = new HashSet<string>();

        /// <summary>
        /// 某工位实时数据发生变化（新采样 / 开始采集 / 清空）。
        /// 参数为工位名。由采集线程触发，订阅方需自行切回 UI 线程再更新界面。
        /// </summary>
        public event Action<string> DataUpdated;

        private void RaiseDataUpdated(string groupName)
        {
            // 事件异常不能影响采集线程：逐个调用并吞掉订阅方异常
            var handler = DataUpdated;
            if (handler == null) return;
            foreach (var d in handler.GetInvocationList())
            {
                try { ((Action<string>)d)(groupName); }
                catch { }
            }
        }

        private static readonly Lazy<HeatingRealtimeService> _instance =
            new Lazy<HeatingRealtimeService>(() => new HeatingRealtimeService());

        public static HeatingRealtimeService Instance => _instance.Value;

        private HeatingRealtimeService() { }

        /// <summary>标记指定工位开始采集（清空上一轮，开始新的滑动窗口）。</summary>
        public void StartCollecting(string groupName)
        {
            if (string.IsNullOrEmpty(groupName)) return;
            lock (_lock)
            {
                _activeGroups.Add(groupName);
                _data[groupName] = new List<CurveProcessRecord>(MaxRecords);
            }
            // 通知放到锁外：订阅方回调里若再次访问本服务不会死锁
            RaiseDataUpdated(groupName);
        }

        /// <summary>标记指定工位停止采集（保留数据供 UI 继续查看，仅清除活跃标记）。</summary>
        public void StopCollecting(string groupName)
        {
            if (string.IsNullOrEmpty(groupName)) return;
            lock (_lock)
            {
                _activeGroups.Remove(groupName);
            }
            RaiseDataUpdated(groupName);
        }

        /// <summary>当前是否正在采集。</summary>
        public bool IsCollecting(string groupName)
        {
            if (string.IsNullOrEmpty(groupName)) return false;
            lock (_lock)
            {
                return _activeGroups.Contains(groupName);
            }
        }

        /// <summary>采集线程推送一条新采样记录。</summary>
        public void PushRecord(string groupName, CurveProcessRecord record)
        {
            if (string.IsNullOrEmpty(groupName) || record == null) return;
            lock (_lock)
            {
                if (!_data.TryGetValue(groupName, out var list))
                {
                    list = new List<CurveProcessRecord>(MaxRecords);
                    _data[groupName] = list;
                }
                list.Add(record);
                if (list.Count > MaxRecords)
                {
                    list.RemoveRange(0, list.Count - MaxRecords);
                }
            }
            RaiseDataUpdated(groupName);
        }

        /// <summary>清空指定工位的实时数据（界面「删除曲线」用，不影响数据库与已导出的 CSV）。</summary>
        public void Clear(string groupName)
        {
            if (string.IsNullOrEmpty(groupName)) return;
            lock (_lock)
            {
                if (_data.TryGetValue(groupName, out var list))
                {
                    list.Clear();
                }
            }
            RaiseDataUpdated(groupName);
        }

        /// <summary>UI 线程获取最新数据快照（返回副本，避免与采集线程冲突）。</summary>
        public List<CurveProcessRecord> GetSnapshot(string groupName)
        {
            if (string.IsNullOrEmpty(groupName)) return new List<CurveProcessRecord>();
            lock (_lock)
            {
                return _data.TryGetValue(groupName, out var list)
                    ? new List<CurveProcessRecord>(list)
                    : new List<CurveProcessRecord>();
            }
        }

        /// <summary>获取所有有数据的工位名。</summary>
        public List<string> GetGroupNames()
        {
            lock (_lock)
            {
                return _data.Keys.ToList();
            }
        }
    }

    /// <summary>
    /// 加热曲线 CSV 导出。
    ///
    /// 采集结束（DataRequest 由 true 变 false）时，把本轮全部采样另存一份 CSV 到 MESDATA，
    /// 便于脱离程序用 Excel 直接查看/归档。数据库（CurveProcessRecord）仍是唯一全量数据源，
    /// 本文件只是便于人工查看的副本。
    ///
    /// 目录与文件名沿用既有工序（PlcProcessDataCollectForSfcEx.SaveCsv）的约定：
    ///   MESDATA\{yyyy-MM}\{SFC}_{yyyyMMdd-HHmmssfff}.csv
    /// 编码 UTF-8 带 BOM，Excel 双击不乱码。
    /// </summary>
    public static class HeatingCurveCsvExporter
    {
        /// <summary>CSV 表头，列顺序与每行数据的写入顺序严格一致。</summary>
        private static readonly string[] Headers =
        {
            "采样时间", "SFC", "位置", "阶段", "曲线均值",
            "CurveValue1", "CurveValue2", "CurveValue3", "CurveValue4",
            "CurveValue5", "CurveValue6", "CurveValue7", "CurveValue8",
            "CurveValue9", "CurveValue10", "CurveValue11", "CurveValue12",
            "CurveValue13", "CurveValue14", "CurveValue15", "CurveValue16",
            "CurveValueUpperLimit", "CurveValueLowerLimit", "工位"
        };

        /// <summary>
        /// 导出本轮采样为 CSV。
        /// </summary>
        /// <param name="records">本轮采样（按需自行排序）。</param>
        /// <param name="stationName">工位名，写入「工位」列；传空则不写该列。</param>
        /// <returns>文件全路径；无数据时返回 null。</returns>
        public static string Export(List<CurveProcessRecord> records, string stationName = null)
        {
            if (records == null || records.Count == 0) return null;

            // 取最后一个非空 SFC 作文件名，避免空名产生 "_.csv"
            string sfc = records.LastOrDefault(r => !string.IsNullOrWhiteSpace(r.Sfc))?.Sfc ?? "UnknownSFC";
            string dir = Path.Combine(GetMesDataSavePath(), DateTime.Now.ToString("yyyy-MM"));
            Directory.CreateDirectory(dir);

            string fullPath = Path.Combine(dir,
                SanitizeFileName(sfc) + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".csv");

            var ordered = records.OrderBy(r => r.RecordTime).ToList();
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", Headers));

            foreach (var r in ordered)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    Csv(r.RecordTime.ToString("yyyy-MM-dd HH:mm:ss.fff")),
                    Csv(r.Sfc),
                    Csv(r.Position),
                    r.Stage.ToString(CultureInfo.InvariantCulture),
                    Num(r.CurveAverage),
                    Num(r.CurveValue1), Num(r.CurveValue2), Num(r.CurveValue3), Num(r.CurveValue4),
                    Num(r.CurveValue5), Num(r.CurveValue6), Num(r.CurveValue7), Num(r.CurveValue8),
                    Num(r.CurveValue9), Num(r.CurveValue10), Num(r.CurveValue11), Num(r.CurveValue12),
                    Num(r.CurveValue13), Num(r.CurveValue14), Num(r.CurveValue15), Num(r.CurveValue16),
                    Num(r.CurveValueUpperLimit),
                    Num(r.CurveValueLowerLimit),
                    Csv(stationName)
                }));
            }

            File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(true));
            return fullPath;
        }

        /// <summary>MES 数据目录：读 SystemConfig（可实时生效），缺省回落 D:\MESDATA，与既有工序一致。</summary>
        private static string GetMesDataSavePath()
        {
            try
            {
                var p = SystemConfigManager.Instance.Config.LogSettings.MesDataPath;
                if (!string.IsNullOrWhiteSpace(p))
                    return p.Trim();
            }
            catch
            {
                // 配置读取失败时回落缺省目录
            }
            return @"D:\MESDATA";
        }

        /// <summary>数值按不变区域性输出，避免小数点被本地化成逗号（会破坏 CSV 列）。</summary>
        private static string Num(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>CSV 字段转义：含逗号/引号/换行时用双引号包裹，内部引号翻倍。</summary>
        private static string Csv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>清理文件名中的非法字符。</summary>
        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "UnknownSFC";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name.Trim();
        }
    }

    /// <summary>
    /// 加热过程数据采集。
    ///
    /// 流程：PLC 维持 DataRequest=true 期间，每 2 秒采一轮并全部写入数据库
    /// （SFC/位置/阶段/16 个曲线点位/上下限 → CurveProcessRecord 表 + 推实时曲线）；
    /// 读到 DataRequest=false 即判定本轮结束：停止采集，把本轮采样导出成一份 CSV 到 MESDATA。
    ///
    /// 约定（与既有工序一致）：DataRequest 是 PLC → 程序的请求位，程序只读不写它；
    /// 完成应答写 ResCode（1=OK，2=NG），不写任何 ACK/完成位，避免 PLC 提前复位请求位
    /// 导致定时器首轮就判定结束、采不到数据。
    /// 本类不调用 MES。
    /// </summary>
    public class PlcProcessHeatingDataCollect : PlcInProgressBase
    {
        /// <summary>
        /// 本类只做过程采样（读 PLC → 写 CurveProcessRecord 表 → 推实时曲线 → 结束导出 CSV），
        /// 全程不调用 MES 接口。因此在系统设置的业务配置中，
        /// 「MES接口类库 / 函数名 / 调用顺序」三列可留空，也不会生成 MESCFG.ini 段。
        /// </summary>
        public override bool RequiresMes => false;

        /// <summary>PLC 请求位（只读）：true 表示本轮采集进行中。</summary>
        private const string RequestTag = "DataRequest";

        /// <summary>采集间隔（毫秒）。</summary>
        private const double CollectIntervalMs = 2000;

        /// <summary>
        /// 每个工位的采集会话。框架按配置文件反射创建实例，同一工位可能多次实例化，
        /// 采集状态必须静态化才能保证全局唯一。
        /// </summary>
        private static readonly object _staticLock = new object();
        private static readonly Dictionary<string, CollectContext> _contexts =
            new Dictionary<string, CollectContext>();

        public PlcProcessHeatingDataCollect(string groupName, string mesInterfaceName)
            : base(groupName, mesInterfaceName)
        {
        }

        public override void Execute(Group group)
        {
            string groupName = group.GroupName;

            lock (_staticLock)
            {
                // 上一轮会话未结束：忽略重复触发，不覆盖上下文
                if (_contexts.ContainsKey(groupName)) return;

                base.Execute(group);
                DbContext.Info(groupName, $"加热采集启动：DataRequest [False->True]，间隔 {CollectIntervalMs}ms", 0, groupName);

                var ctx = new CollectContext(this, group);
                _contexts[groupName] = ctx;
                try
                {
                    ctx.Start();
                }
                catch (Exception ex)
                {
                    ctx.Dispose();
                    _contexts.Remove(groupName);
                    DbContext.Error(groupName, $"加热采集启动失败：{ex.Message}", 9999, groupName);
                    throw;
                }
            }
        }

        /// <summary>单个工位的定时采集会话。</summary>
        private sealed class CollectContext : IDisposable
        {
            private readonly PlcProcessHeatingDataCollect _owner;
            private readonly string _groupName;
            private readonly Group _group;
            private readonly object _recordLock = new object();
            private readonly List<CurveProcessRecord> _records = new List<CurveProcessRecord>();
            private int _tickRunning;
            private System.Timers.Timer _timer;
            private volatile bool _disposed;

            public CollectContext(PlcProcessHeatingDataCollect owner, Group group)
            {
                _owner = owner;
                _groupName = group.GroupName;
                _group = group;
            }

            public void Start()
            {
                HeatingRealtimeService.Instance.StartCollecting(_groupName);

                _timer = new System.Timers.Timer(CollectIntervalMs);
                _timer.AutoReset = true;
                _timer.Elapsed += (s, e) => OnTick();
                _timer.Start();

                // 立即采一次，避免等 2 秒才看到首条数据
                Task.Run(() => OnTick());
            }

            private void OnTick()
            {
                if (_disposed || Interlocked.CompareExchange(ref _tickRunning, 1, 0) != 0) return;
                try
                {
                    if (_disposed) return;
                    Group group = _group;
                    if (group == null) return;

                    // 判断是否继续：DataRequest 是 PLC → 程序的请求位。
                    // 只有明确读到 bool false 才判定本轮结束（读取异常/值为空按继续处理，避免误停）。
                    bool isRunning = true;
                    Tag requestTag = group.GetTag(RequestTag);
                    if (requestTag == null)
                    {
                        _owner.OnTagNullError(RequestTag, _groupName);
                        return;
                    }
                    if (requestTag.Result?.Value is bool requestVal)
                        isRunning = requestVal;

                    if (!isRunning)
                    {
                        StopAndFinish();
                        return;
                    }

                    CurveProcessRecord record = ReadRecord(group);
                    lock (_recordLock)
                    {
                        _records.Add(record);
                    }
                    HeatingRealtimeService.Instance.PushRecord(_groupName, record);

                    // 过程采样全量入库（出站时按 SFC 回查库位号）
                    try
                    {
                        DbContext.GetInstance().Insertable(record).AS("CurveProcessRecord").ExecuteCommand();
                    }
                    catch (Exception dbEx)
                    {
                        DbContext.Error(record.Sfc, $"加热采样入库失败：{dbEx.Message}", 9999, _groupName);
                    }
                }
                catch (Exception ex)
                {
                    DbContext.Error("", $"加热定时采集异常[{_groupName}]：{ex.Message}", 9999, _groupName);
                }
                finally
                {
                    Interlocked.Exchange(ref _tickRunning, 0);
                }
            }

            /// <summary>
            /// 读取一轮采样数据。
            /// 16 个曲线点位按 PLC 标签 CurveValue1 ~ CurveValue16 依次读取；
            /// 某点位标签未配置时按 0 落库（不中断采集），配置错误由 HeatingPlcHelper 抛出并在上层记日志。
            /// </summary>
            private CurveProcessRecord ReadRecord(Group group)
            {
                return new CurveProcessRecord
                {
                    Sfc = HeatingPlcHelper.ReadString(group, "SFC"),
                    Position = HeatingPlcHelper.ReadString(group, "Position"),
                    Stage = HeatingPlcHelper.ReadInt(group, "Stage"),
                    CurveAverage = ReadPoint(group, 0),
                    CurveValue1 = ReadPoint(group, 1),
                    CurveValue2 = ReadPoint(group, 2),
                    CurveValue3 = ReadPoint(group, 3),
                    CurveValue4 = ReadPoint(group, 4),
                    CurveValue5 = ReadPoint(group, 5),
                    CurveValue6 = ReadPoint(group, 6),
                    CurveValue7 = ReadPoint(group, 7),
                    CurveValue8 = ReadPoint(group, 8),
                    CurveValue9 = ReadPoint(group, 9),
                    CurveValue10 = ReadPoint(group, 10),
                    CurveValue11 = ReadPoint(group, 11),
                    CurveValue12 = ReadPoint(group, 12),
                    CurveValue13 = ReadPoint(group, 13),
                    CurveValue14 = ReadPoint(group, 14),
                    CurveValue15 = ReadPoint(group, 15),
                    CurveValue16 = ReadPoint(group, 16),
                    CurveValueUpperLimit = HeatingPlcHelper.ReadDouble(group, "CurveValueUpperLimit"),
                    CurveValueLowerLimit = HeatingPlcHelper.ReadDouble(group, "CurveValueLowerLimit"),
                    RecordTime = DateTime.Now
                };
            }

            /// <summary>
            /// 读取第 index 个曲线点位。index = 0 表示均值（标签 CurveAverage），
            /// 1~16 表示 CurveValue1 ~ CurveValue16。标签不存在时返回 0。
            /// </summary>
            private static double ReadPoint(Group group, int index)
            {
                string tagName = index == 0 ? "CurveAverage" : "CurveValue" + index;
                if (group.GetTag(tagName) == null) return 0;
                return HeatingPlcHelper.ReadDouble(group, tagName);
            }

            private void StopAndFinish()
            {
                try
                {
                    FinishSession();
                }
                finally
                {
                    RemoveContext();
                }
            }

            private void FinishSession()
            {
                if (_disposed) return;
                lock (_staticLock)
                {
                    if (_disposed) return;
                    _disposed = true;
                    if (_timer != null)
                    {
                        _timer.Stop();
                        _timer.Dispose();
                        _timer = null;
                    }
                }

                HeatingRealtimeService.Instance.StopCollecting(_groupName);

                // 采集结束：本轮采样另存一份 CSV 到 MESDATA（数据库仍是全量数据源）
                List<CurveProcessRecord> snapshot;
                lock (_recordLock)
                {
                    snapshot = new List<CurveProcessRecord>(_records);
                }
                try
                {
                    string csvPath = HeatingCurveCsvExporter.Export(snapshot, _groupName);
                    DbContext.Info(_groupName, $"加热采集结束：共 {snapshot.Count} 个采样点，曲线CSV：{csvPath ?? "(无数据，未保存)"}", 0, _groupName);
                }
                catch (Exception ex)
                {
                    DbContext.Error(_groupName, $"加热曲线CSV导出失败：{ex.Message}", 9999, _groupName);
                }

                // 完成应答：只写 ResCode，不写任何 ACK/完成位（DataRequest 是 PLC 的请求位，程序只读）
                Group group = _group;
                if (group == null) return;
                try
                {
                    _owner.WriteTag("ResCode", 1);
                }
                catch (Exception ex)
                {
                    DbContext.Error(_groupName, $"加热采集写结果码失败：{ex.Message}", 9999, _groupName);
                }
                DbContext.Info(_groupName, "加热采集结束：DataRequest=false 已停止采集", 1, _groupName);
            }

            private void RemoveContext()
            {
                lock (_staticLock)
                {
                    if (_contexts.TryGetValue(_groupName, out var current) && ReferenceEquals(current, this))
                        _contexts.Remove(_groupName);
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_timer != null)
                {
                    _timer.Stop();
                    _timer.Dispose();
                    _timer = null;
                }
                HeatingRealtimeService.Instance.StopCollecting(_groupName);
            }
        }
    }
}
