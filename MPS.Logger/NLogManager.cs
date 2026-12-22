using MPS.Logger.Interfaces;
using NLog;
using System;
using System.Collections.Concurrent;

namespace MPS.Logger
{
    /// <summary>
    /// NLog管理器
    /// </summary>
    public static class NLogManager
    {
        private static ILoggerHelper _instance;
        private static bool _isConfigured;
        // 按名称缓存日志实例，避免为同一名称反复创建新 NLogHelper
        private static readonly ConcurrentDictionary<string, ILoggerHelper> _namedLoggers =
            new ConcurrentDictionary<string, ILoggerHelper>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 获取日志实例
        /// </summary>
        public static ILoggerHelper GetLogger()
        {
            if (_instance == null)
            {
                _instance = new NLogHelper();
            }
            return _instance;
        }

        /// <summary>
        /// 获取指定名称的日志实例（已缓存）
        /// </summary>
        public static ILoggerHelper GetLogger(string loggerName)
        {
            if (string.IsNullOrEmpty(loggerName))
                return GetLogger();

            return _namedLoggers.GetOrAdd(loggerName, name => new NLogHelper(name));
        }

        /// <summary>
        /// 配置NLog
        /// </summary>
        /// <param name="configPath">配置文件路径，默认为nlog.config</param>
        public static void Configure(string configPath = "nlog.config")
        {
            if (!_isConfigured)
            {
                LogManager.LoadConfiguration(configPath);
                _isConfigured = true;
            }
        }

        /// <summary>
        /// 关闭NLog
        /// </summary>
        public static void Shutdown()
        {
            LogManager.Shutdown();
        }
    }
} 