using System;

namespace MPS.Tool
{
    /// <summary>
    /// PLC 全局协议开关。用于在所有变量上统一切换 PLC 通信协议：
    ///   SIEMENSS7     -> libnodave（原生 ISO-over-TCP，默认）
    ///   SIEMENSS7PLUS -> S7.Net Plus（lib\S7.Net.dll）
    /// 该开关优先于变量表(数据库 TagDefinition.Protocol)的单条配置；开启后可一键切换全部变量的连接方式。
    /// 持久化在 SystemConfig.json 的 StationSettings.PlcProtocol，由系统设置界面读写。
    /// </summary>
    public static class PlcProtocolMode
    {
        /// <summary>可选协议：libnodave（默认）。</summary>
        public const string S7 = "SIEMENSS7";

        /// <summary>可选协议：S7.Net Plus。</summary>
        public const string S7Plus = "SIEMENSS7PLUS";

        private static string _protocol = S7;

        /// <summary>当前全局协议。赋值非法或空时回退 SIEMENSS7。</summary>
        public static string Protocol
        {
            get { return _protocol; }
            set
            {
                string normalized = string.Equals((value ?? "").Trim(), S7Plus, StringComparison.OrdinalIgnoreCase)
                    ? S7Plus
                    : S7;
                if (normalized == _protocol) return;
                _protocol = normalized;
                ProtocolChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>协议变更事件（用于提示界面/标题刷新）。</summary>
        public static event EventHandler ProtocolChanged;

        /// <summary>是否为 S7.Net Plus 协议。</summary>
        public static bool IsS7Plus
        {
            get { return string.Equals(_protocol, S7Plus, StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>读取配置初始化开关（应用启动时由上层调用，传入 SystemConfig 中的值）。</summary>
        public static void Initialize(string configuredProtocol)
        {
            _protocol = string.Equals((configuredProtocol ?? "").Trim(), S7Plus, StringComparison.OrdinalIgnoreCase)
                ? S7Plus
                : S7;
        }
    }
}
