using System;

namespace MPS.BusinessCore
{
    /// <summary>
    /// MES 离线模拟开关。开启后 MES 接口调用返回模拟结果，不连接真实 MES 服务。
    /// 运行期可通过界面/代码修改；启动时由 App 强制关闭。
    /// </summary>
    public static class MesSimulation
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

    }
}