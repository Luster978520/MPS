using System;

namespace MPS.Tool
{
    /// <summary>
    /// PLC 全局模拟开关。开启后所有 Group 使用 SimulationProtocol（内存模拟数据），
    /// 不连接真实 PLC，用于测试环境跑通业务全流程。
    /// 运行期可通过界面/代码修改；启动时由 App 强制关闭。
    /// </summary>
    public static class PlcSimulation
    {
        private static bool _enabled;

        public static bool Enabled
        {
            get { return _enabled; }
            set
            {
                _enabled = value;
                EnabledChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        public static event EventHandler EnabledChanged;

        /// <summary>读取配置并初始化开关（应用启动时调用）。</summary>
        public static void InitializeFromConfig()
        {
            _enabled = false;
        }
    }
}