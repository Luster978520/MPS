using System;
using MPS.Common;

namespace MPS.BusinessCore
{
    /// <summary>
    /// MES 涂胶计时倒计时状态（内存单例，不持久化）。
    ///
    /// 数据来源：<see cref="MPS.BusinessCore.Business.PlcProcessGetGlueStartTime"/> 从 MES
    /// 查询到涂胶开始时间后调用 <see cref="Set"/> 写入；界面（MainViewModel）订阅
    /// <see cref="Changed"/> 显示倒计时。
    /// 清除来源：<see cref="MPS.BusinessCore.Business.PlcProcessDataCollectForSfcEx"/>
    /// 执行完毕（出站）后按 SFC 清除。
    ///
    /// 时效来源：**由调用方在 <see cref="Set"/> 时传入**（业务侧读默认 PN 下 DT 变量的上限值）。
    /// 本类不查库，界面每秒 Tick 只读内存属性，不产生数据库压力。
    ///
    /// 线程模型：Set/Clear 在业务线程（PLC 轮询线程池）被调用；
    /// Changed 事件在业务线程上同步触发，订阅方（界面）必须自行切回 UI 线程。
    /// 事件回调用 try/catch 包裹，避免订阅方异常回传到业务线程。
    /// </summary>
    public static class GlueTimerState
    {
        private static readonly object _lock = new object();

        /// <summary>时效无效时的兜底值（分钟）。</summary>
        private const int DefaultTimeoutMinutes = 30;

        /// <summary>当前计时的 Pack 码；null 表示未激活。</summary>
        public static string Sfc { get; private set; }

        /// <summary>MES 返回的涂胶开始时间；未激活时为 <see cref="DateTime.MinValue"/>。</summary>
        public static DateTime GlueStartTime { get; private set; }

        /// <summary>当前 Pack 的时效（分钟），由 <see cref="Set"/> 传入并记录。</summary>
        public static int TimeoutMinutes { get; private set; } = DefaultTimeoutMinutes;

        /// <summary>是否处于计时状态。</summary>
        public static bool IsActive
        {
            get { lock (_lock) { return !string.IsNullOrEmpty(Sfc); } }
        }

        /// <summary>状态变化通知。在业务线程触发，订阅方需自行切回 UI 线程。</summary>
        public static event Action Changed;

        /// <summary>
        /// 写入计时状态（覆盖原有状态，产线约束同一时刻只有一个 Pack 在涂胶）。
        /// 仅当涂胶开始时间为有效值时才写入。
        /// </summary>
        /// <param name="sfc">Pack 码，去首尾空白后为空则不写入</param>
        /// <param name="glueStartTime">MES 返回的涂胶开始时间</param>
        /// <param name="timeoutMinutes">涂胶时效（分钟），≤ 0 视为无效，回落默认 30 分钟并记日志</param>
        /// <param name="groupName">变量组名，仅用于埋点日志</param>
        public static void Set(string sfc, DateTime glueStartTime, int timeoutMinutes, string groupName = null)
        {
            string normalized = (sfc ?? "").Trim();
            if (normalized.Length == 0) return;
            if (glueStartTime == DateTime.MinValue) return;

            int minutes = timeoutMinutes;
            if (minutes <= 0)
            {
                // 配置缺失或未填写：按默认值处理，并记录便于现场发现配置错误
                try
                {
                    DbContext.ErrorK(normalized, "Log_GlueTimerConfigInvalid", 9999, groupName ?? "GlueTimer",
                        normalized, timeoutMinutes, DefaultTimeoutMinutes);
                }
                catch { }
                minutes = DefaultTimeoutMinutes;
            }

            lock (_lock)
            {
                Sfc = normalized;
                GlueStartTime = glueStartTime;
                TimeoutMinutes = minutes;
            }

            // 埋点：涂胶 Pack 总数口径（见 PRD 7.1）
            try
            {
                DbContext.InfoK(normalized, "Log_GlueTimerSet", 0, groupName ?? "GlueTimer",
                    normalized, glueStartTime.ToString("yyyy-MM-dd HH:mm:ss"), minutes, groupName ?? "");
            }
            catch { }

            RaiseChanged();
        }

        /// <summary>
        /// 出站清除。仅在以下条件全部满足时真正清除：
        /// ① 状态已激活 ② 传入 SFC 非空 ③ 传入 SFC 与当前 SFC 一致（Trim + 忽略大小写）。
        /// 其余情况静默返回，不报错、不触发事件。
        /// </summary>
        /// <param name="sfc">本次出站的 Pack 码</param>
        /// <param name="maxOverdueSeconds">计时期间出现过的最大超时秒数，用于埋点</param>
        public static void Clear(string sfc, int maxOverdueSeconds = 0)
        {
            string incoming = (sfc ?? "").Trim();
            if (incoming.Length == 0) return;      // R5

            string current;
            lock (_lock)
            {
                if (string.IsNullOrEmpty(Sfc)) return;                       // R4：未激活静默返回
                if (!string.Equals(Sfc, incoming, StringComparison.OrdinalIgnoreCase))
                    return;                                                   // R6/R7：SFC 不一致不清除
                current = Sfc;
                Sfc = null;
                GlueStartTime = DateTime.MinValue;
            }

            // 埋点：超时出站 Pack 数口径（见 PRD 7.1）
            try
            {
                DbContext.InfoK(current, "Log_GlueTimerCleared", 0, "GlueTimer", current, maxOverdueSeconds);
            }
            catch { }

            RaiseChanged();
        }

        /// <summary>
        /// 首次跨过超时点时的埋点（每次 Set 后仅记一次，由界面侧判断后调用）。
        /// </summary>
        public static void ReportOverdue(string sfc, int timeoutMinutes)
        {
            try
            {
                DbContext.InfoK(sfc ?? "", "Log_GlueTimerOverdue", 0, "GlueTimer", sfc ?? "", timeoutMinutes);
            }
            catch { }
        }

        /// <summary>触发变化通知，订阅方异常不得回传到业务线程（R8）。</summary>
        private static void RaiseChanged()
        {
            var handler = Changed;
            if (handler == null) return;
            try
            {
                handler();
            }
            catch (Exception ex)
            {
                try
                {
                    DbContext.ErrorK("", "Log_GlueTimerNotifyFail", 9999, "GlueTimer", ex.Message);
                }
                catch { }
            }
        }
    }
}
