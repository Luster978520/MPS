using System;
using System.IO;
using NLog;
using NLog.Targets;
using NLog.Config;

namespace MPS.Common
{
    /// <summary>
    /// NLog 日志路径管理。
    /// 运行时根据配置的 RunLogPath 重建配置，确保所有日志写入指定目录。
    /// </summary>
    public static class LogConfig
    {
        private static readonly object _lock = new object();
        private static string _lastRunBase;

        /// <summary>
        /// 在 App.OnStartup 的 base.OnStartup（Prism 初始化）之前调用。
        /// 先初始化 SystemConfigManager，然后用配置的 RunLogPath 构建 NLog 配置，
        /// 确保 DbContext 等组件使用 logger 时路径已是目标目录，避免初始路径错误。
        /// </summary>
        public static void InitializeBeforeStartup()
        {
            lock (_lock)
            {
                var cfg = SystemConfigManager.Instance.Config;
                string runBase = string.IsNullOrWhiteSpace(cfg.LogSettings.RunLogPath)
                    ? @"D:\MPSlog"
                    : cfg.LogSettings.RunLogPath;
                runBase = runBase.TrimEnd('\\', '/');

                _lastRunBase = runBase;
                BuildAndApplyConfig(runBase);
            }
        }

        /// <summary>
        /// 运行时重新设置日志路径（系统设置界面保存后调用）。
        /// </summary>
        public static void Apply()
        {
            lock (_lock)
            {
                var cfg = SystemConfigManager.Instance.Config;
                string runBase = string.IsNullOrWhiteSpace(cfg.LogSettings.RunLogPath)
                    ? @"D:\MPSlog"
                    : cfg.LogSettings.RunLogPath;
                runBase = runBase.TrimEnd('\\', '/');

                if (string.Equals(runBase, _lastRunBase, StringComparison.OrdinalIgnoreCase))
                    return;

                _lastRunBase = runBase;
                BuildAndApplyConfig(runBase);
            }
        }

        private static void BuildAndApplyConfig(string runBase)
        {
            try
            {
                foreach (var sub in new[] { "run", "mes", "error" })
                {
                    string dir = Path.Combine(runBase, sub);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                }

                string[] suffixes = { "run", "mes", "error" };
                string[] targetNames = { "runlog", "meslog", "errorlog" };
                string layout = "${longdate}|${level:uppercase=true}|${event-properties:item=InterfaceName}|${event-properties:item=ProductID}|${event-properties:item=Code}|${event-properties:item=LogKey}|${message} ${exception:format=tostring}";

                var newConfig = new LoggingConfiguration();

                for (int i = 0; i < targetNames.Length; i++)
                {
                    var target = new FileTarget(targetNames[i])
                    {
                        // 分级目录：MPSlog\{run|mes|error}\yyyy-MM\{yyyy-MM-dd}.log
                        FileName = Path.Combine(runBase, suffixes[i], "${date:format=yyyy-MM}", "${shortdate}.log"),
                        Encoding = System.Text.Encoding.UTF8,
                        WriteBom = true,
                        Layout = layout
                    };
                    newConfig.AddTarget(targetNames[i], target);
                }

                var consoleTarget = new ConsoleTarget("console")
                {
                    Layout = "${date:format=HH\\:mm\\:ss}|${level:uppercase=true}|${event-properties:item=InterfaceName}|${message} ${exception:format=tostring}"
                };
                newConfig.AddTarget("console", consoleTarget);

                // ===== 三条日志通道严格分流（互不交叉）=====
                //   runLogger  ：运行日志，只收 Info；收纳全部流程信息
                //   mesLogger  ：MES 日志，只收 Info；只收纳调用 MES 接口的信息
                //   errorLogger：错误日志，只收 Error/Fatal；只收纳报错信息
                //
                // 注意：NLog 的 "*" 通配规则会匹配具名 logger（runLogger/mesLogger/errorLogger），
                // 导致同一事件被重复写入且破坏分流（原实现 "*" -> runlog 会把报错写进运行日志）。
                // 因此这里不配置任何指向文件的 "*" 规则；所有业务日志必须统一经 DbContext 的
                // Info/MesInfo/Error 三个方法落盘，由其选择正确的通道。
                newConfig.LoggingRules.Add(
                    new LoggingRule("runLogger", LogLevel.Info, LogLevel.Info, newConfig.FindTargetByName<FileTarget>("runlog")));
                newConfig.LoggingRules.Add(
                    new LoggingRule("mesLogger", LogLevel.Info, LogLevel.Info, newConfig.FindTargetByName<FileTarget>("meslog")));
                newConfig.LoggingRules.Add(
                    new LoggingRule("errorLogger", LogLevel.Error, LogLevel.Fatal, newConfig.FindTargetByName<FileTarget>("errorlog")));
                // 控制台仅用于调试输出，不影响文件分流
                newConfig.LoggingRules.Add(
                    new LoggingRule("*", LogLevel.Info, LogLevel.Fatal, newConfig.FindTargetByName<ConsoleTarget>("console")));

                LogManager.Configuration = newConfig;
            }
            catch { }
        }

        /// <summary>
        /// 获取 NLog 运行时日志目录（run 日志所在目录）。
        /// </summary>
        public static string GetRunLogDirectory()
        {
            var target = LogManager.Configuration?.FindTargetByName<FileTarget>("runlog");
            if (target == null) return null;
            var fileName = target.FileName?.Render(new LogEventInfo { TimeStamp = DateTime.Now });
            if (string.IsNullOrEmpty(fileName)) return null;
            return Path.GetDirectoryName(fileName);
        }
    }
}
