using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using Prism.Events;
using MPS.Common.AuthService;
using MPS.Common;
using MPS.Common.Models;
using MPS.BusinessCore;

namespace MPS.Apps
{
    public class AppManager
    {
        public IEventAggregator _eventAggregator;
        private static readonly object _lock = new object();
        private static AppManager _instance;
        private DispatcherTimer _maintenanceTimer;
        private DateTime _lastMaintenanceDate = DateTime.MinValue;

        public static AppManager GetInstance(IEventAggregator eventAggregator = null)
        {
            lock (_lock)
            {
                if (_instance == null)
                {
                    _instance = new AppManager(eventAggregator);
                }
                else if (eventAggregator != null && _instance._eventAggregator == null)
                {
                    _instance._eventAggregator = eventAggregator;
                    _instance.SubscribeEvents();
                }
                return _instance;
            }
        }

        /// <summary>
        /// 非阻塞获取：初始化尚未完成（后台预热中）时立即返回 null，绝不等待。
        ///
        /// 背景：首次初始化要读插件、反射扫程序集、连数据库，约 1.6 秒。
        /// 若在 UI 线程（如进入日志页时读工位列表）用阻塞版，界面会卡住这么久。
        /// 这类「只为读一份展示数据」的调用点应改用本方法，拿不到就先显示空/默认值，
        /// 等初始化完成后再补。
        /// </summary>
        public static AppManager TryGetInstance()
        {
            var inst = _instance;   // 引用读取是原子的，无需加锁
            return inst != null && inst._ready ? inst : null;
        }

        /// <summary>首次初始化是否已完成（即 <see cref="TryGetInstance"/> 能否拿到实例）。</summary>
        public static bool IsReady => _instance != null && _instance._ready;

        /// <summary>
        /// 实例就绪通知（在后台初始化线程上触发）。
        /// 订阅方若需更新 UI，请自行切回 UI 线程。
        /// </summary>
        public static event Action Ready;

        private volatile bool _ready;

        private AppManager(IEventAggregator eventAggregator = null)
        {
            _eventAggregator = eventAggregator;
            business = new BusinessCore.BusinessCore();
            SubscribeEvents();
            StartMaintenanceTimer();

            _ready = true;
            try { Ready?.Invoke(); } catch { }
        }

        private void StartMaintenanceTimer()
        {
            _maintenanceTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            _maintenanceTimer.Tick += (s, e) => CheckMaintenance();
            _maintenanceTimer.Start();
        }

        private void CheckMaintenance()
        {
            // 应用关闭过程中不再触发数据库维护（避免退出期启动后台任务与进程结束竞争）
            if (App.IsShuttingDown || App.ConfirmedExit)
            {
                _maintenanceTimer?.Stop();
                return;
            }
            int cleanupMinute = SystemConfigManager.Instance.Config.DatabaseSettings.CleanupMinute;
            DateTime now = DateTime.Now;
            int mNow = now.Hour * 60 + now.Minute;
            if (now.Date != _lastMaintenanceDate.Date && mNow >= cleanupMinute)
            {
                _lastMaintenanceDate = now;
                Task.Run(() =>
                {
                    var settings = SystemConfigManager.Instance.Config.DatabaseSettings;
                    var lease = TimeSpan.FromMinutes(settings.MaintenanceLeaseMinutes > 0 ? settings.MaintenanceLeaseMinutes : 30);
                    var heartbeat = TimeSpan.FromMinutes(settings.MaintenanceHeartbeatMinutes > 0 ? settings.MaintenanceHeartbeatMinutes : 5);
                    // 心跳必须明显小于租约，否则续租来不及，锁会被误判过期
                    if (heartbeat >= lease) heartbeat = TimeSpan.FromTicks(lease.Ticks / 3);

                    // 共享资源（数据库）：租约锁保证整个集群只有一个节点执行
                    MaintenanceCoordinator.RunWithLock(MaintenanceTaskNames.DataLifecycle, lease, heartbeat,
                        token => DatabaseMaintenanceService.PerformDataLifecycle(token));

                    MaintenanceCoordinator.RunWithLock(MaintenanceTaskNames.DatabaseBackup, lease, heartbeat,
                        token => DatabaseMaintenanceService.BackupDatabase(out string _, null, token));

                    // 本地资源（本机日志文件）：各节点各自清理才是正确行为，不加锁
                    DatabaseMaintenanceService.CleanupOldLogFiles();
                });
            }
        }

        private void SubscribeEvents()
        {
            // 数据生命周期维护告警（例如删除前导出失败 → 中止删除）弹窗提示
            DatabaseMaintenanceService.DataLifecycleAlert += (s, msg) =>
            {
                try
                {
                    var app = System.Windows.Application.Current;
                    if (app != null)
                    {
                        app.Dispatcher.BeginInvoke(new Action(() =>
                            System.Windows.MessageBox.Show(msg,
                                "数据维护告警",
                                System.Windows.MessageBoxButton.OK,
                                System.Windows.MessageBoxImage.Warning)));
                    }
                }
                catch { }
            };

            if (_eventAggregator == null) return;

            _eventAggregator.GetEvent<LogMessage>().Subscribe((arg) =>
            {

            });
        }

        public EventHandler OnUserChange;

        public BusinessCore.BusinessCore business { get; private set; }

        public void RebuildPlcCommunication()
        {
            business?.RebuildPlcCommunication();
        }

        /// <summary>
        /// 停止全部 PLC 通信与后台轮询（应用退出前调用）。
        /// 顺序：先停 PlcCommunication 监控线程，再停所有 Group 的 Connection.Run 轮询线程。
        /// 否则退出阶段后台线程仍会通过 TagResult.PropertyChanged 触发 WPF 绑定，
        /// 与 WeakEventTable 关闭清理（需 UI 线程移除 Loaded 处理器）交错，
        /// 抛出 "调用线程无法访问此对象" / Window.VerifyNotClosing 异常。
        /// </summary>
        public void ShutdownPlcCommunication()
        {
            try { business?.PlcComm?.Shutdown(); } catch { }
            try { BusinessCore.PnGroupManager.Instance.RefreshAllGroups(); } catch { }
            try { _maintenanceTimer?.Stop(); } catch { }
        }

        public UserInfo UserInfo { get; set; } = null;
    }
}
