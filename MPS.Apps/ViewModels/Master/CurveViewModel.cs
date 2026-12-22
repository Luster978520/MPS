using Prism.Commands;
using Prism.Events;
using Prism.Regions;
using MPS.BusinessCore.Business.Heating;
using MPS.Common;
using MPS.Common.AuthService;using MPS.Common.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 曲线记录页：显示加热工位的实时采样曲线。
    ///
    /// 界面不接触 PLC、也不轮询：数据由采集类写入 <see cref="HeatingRealtimeService"/> 后
    /// 通过 <c>DataUpdated</c> 事件主动通知，本页收到通知才刷新（推送模式）。
    /// 每工位保留最近 300 条 ≈ 10 分钟 @2 秒。
    /// 全量数据在 CurveProcessRecord 表；采集结束时另导出一份 CSV 到 MESDATA 供人工查看。
    ///
    /// 工位列表取自 SystemConfig 中 BusinessType == PlcProcessHeatingDataCollect 的配置行，
    /// 取 ConfigFile（去扩展名）作为工位名，与 PLC 变量表中的分组名一致。
    /// </summary>
    public class CurveViewModel : PermissionAwareViewModelBase
    {
        private bool _isLiveMode = true;

        /// <summary>是否已订阅实时数据变更通知（避免重复订阅）。</summary>
        private bool _subscribed;

        public CurveViewModel(IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            RefreshCommand = new DelegateCommand(RefreshNow);
            DeleteRecordsCommand = new DelegateCommand(DeleteRecords, () => _isLiveMode && Records != null && Records.Count > 0);

            // 推送模式：订阅采集侧的数据变更通知，不再使用定时轮询
            SubscribeRealtime();

            LoadGroupNames();
        }

        /// <summary>
        /// 采集线程推送来的数据变更通知。只处理当前选中工位，切回 UI 线程后刷新。
        /// </summary>
        private void OnRealtimeDataUpdated(string groupName)
        {
            if (string.IsNullOrEmpty(groupName)) return;
            if (!string.Equals(groupName, SelectedGroup, StringComparison.OrdinalIgnoreCase)) return;
            if (!_isLiveMode) return;

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            if (dispatcher.CheckAccess()) RefreshNow();
            else dispatcher.BeginInvoke(new Action(RefreshNow));
        }

        #region 工位与模式
        private ObservableCollection<string> _groupNames = new ObservableCollection<string>();
        public ObservableCollection<string> GroupNames
        {
            get => _groupNames;
            set => SetProperty(ref _groupNames, value);
        }

        private string _selectedGroup;
        public string SelectedGroup
        {
            get => _selectedGroup;
            set
            {
                if (!SetProperty(ref _selectedGroup, value)) return;
                UpdateCollectingState();
                RefreshNow();
            }
        }

        private bool _isCollecting;
        /// <summary>当前工位是否正在采集（PLC DataRequest 为 true）。</summary>
        public bool IsCollecting
        {
            get => _isCollecting;
            set => SetProperty(ref _isCollecting, value);
        }

        private string _statusMessage;
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        private bool _isSuccess = true;
        public bool IsSuccess
        {
            get => _isSuccess;
            set => SetProperty(ref _isSuccess, value);
        }
        #endregion

        #region 曲线数据
        private IList<CurveProcessRecord> _records = new List<CurveProcessRecord>();
        /// <summary>当前绘制的曲线数据（实时或导入）。</summary>
        public IList<CurveProcessRecord> Records
        {
            get => _records;
            set
            {
                if (SetProperty(ref _records, value))
                    DeleteRecordsCommand.RaiseCanExecuteChanged();
            }
        }

        /// <summary>删除当前实时曲线（仅清空内存滑动窗口，不改数据库与已导出的 CSV）。</summary>
        public DelegateCommand DeleteRecordsCommand { get; }

        private string _curveTitle = "";
        /// <summary>曲线信息行：SFC / 库位号 / 采样点数 / 时间范围。</summary>
        public string CurveTitle
        {
            get => _curveTitle;
            set => SetProperty(ref _curveTitle, value);
        }

        private string _emptyChartText;
        /// <summary>无数据时曲线区显示的提示文字。</summary>
        public string EmptyChartText
        {
            get => _emptyChartText;
            set => SetProperty(ref _emptyChartText, value);
        }
        #endregion

        #region 命令
        public DelegateCommand RefreshCommand { get; }
        #endregion

        #region 数据加载
        /// <summary>从 SystemConfig 读取曲线采集工位列表。</summary>
        private void LoadGroupNames()
        {
            var names = new ObservableCollection<string>();
            try
            {
                var configs = SystemConfigManager.Instance?.Config?.BusinessConfigs;
                if (configs != null)
                {
                    foreach (var row in configs)
                    {
                        if (!string.Equals(row.BusinessType, "PlcProcessHeatingDataCollect", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string name = Path.GetFileNameWithoutExtension(row.ConfigFile ?? "");
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase))) continue;
                        names.Add(name);
                    }
                }
            }
            catch (Exception ex)
            {
                SetStatus(LanguageManager.Instance["Heating_LoadGroupFailed"] + " " + ex.Message, false);
            }

            GroupNames = names;
            if (SelectedGroup == null && names.Count > 0)
            {
                SelectedGroup = names[0];
            }
            else if (names.Count == 0)
            {
                EmptyChartText = LanguageManager.Instance["Heating_NoGroup"];
            }
        }

        /// <summary>从实时服务取当前工位的最新快照并刷新界面。</summary>
        private void RefreshNow()
        {
            if (!_isLiveMode) return;
            if (string.IsNullOrEmpty(SelectedGroup))
            {
                Records = new List<CurveProcessRecord>();
                CurveTitle = "";
                return;
            }

            UpdateCollectingState();

            try
            {
                var snapshot = HeatingRealtimeService.Instance.GetSnapshot(SelectedGroup);
                Records = snapshot;
                CurveTitle = BuildLiveTitle(snapshot);
            }
            catch (Exception ex)
            {
                SetStatus(LanguageManager.Instance["Heating_ReadFailed"] + " " + ex.Message, false);
            }
        }

        private string BuildLiveTitle(List<CurveProcessRecord> snapshot)
        {
            if (snapshot == null || snapshot.Count == 0)
                return LanguageManager.Instance.L("Heating_LiveNoData", SelectedGroup);

            var first = snapshot[0];
            var last = snapshot[snapshot.Count - 1];
            string sfc = last.Sfc ?? "";
            string position = last.Position ?? "";
            return LanguageManager.Instance.L("Heating_LiveTitle",
                SelectedGroup, sfc, position, snapshot.Count, first.RecordTime.ToString("HH:mm:ss"), last.RecordTime.ToString("HH:mm:ss"));
        }

        private void UpdateCollectingState()
        {
            try
            {
                IsCollecting = !string.IsNullOrEmpty(SelectedGroup) && HeatingRealtimeService.Instance.IsCollecting(SelectedGroup);
            }
            catch
            {
                IsCollecting = false;
            }
        }
        #endregion

        #region 删除实时曲线
        /// <summary>清空当前工位的实时曲线内存数据（不影响数据库与已导出的 CSV）。</summary>
        private void DeleteRecords()
        {
            if (!_isLiveMode || string.IsNullOrEmpty(SelectedGroup)) return;

            HeatingRealtimeService.Instance.Clear(SelectedGroup);
            _isLiveMode = true;
            RefreshNow();
            SetStatus(LanguageManager.Instance["Heating_DeleteOk"], true);
        }
        #endregion

        #region 文件回看（已移除）
        // 原「导入 JSON 回看」已移除：曲线数据全量存在 CurveProcessRecord 表，
        // 采集结束时另导出一份 CSV 到 MESDATA 仅供人工查看，界面不再读取文件。
        #endregion

        #region 导航
        public override void OnNavigatedTo(NavigationContext navigationContext)
        {
            base.OnNavigatedTo(navigationContext);
            SubscribeRealtime();
            LoadGroupNames();
            RefreshNow();
        }

        public override void OnNavigatedFrom(NavigationContext navigationContext)
        {
            base.OnNavigatedFrom(navigationContext);
            // 离开页面即停止接收推送：页面不可见时不再无谓刷新，也避免长期持有订阅
            UnsubscribeRealtime();
        }

        /// <summary>订阅实时数据变更（幂等，重复调用不会重复注册）。</summary>
        private void SubscribeRealtime()
        {
            if (_subscribed) return;
            HeatingRealtimeService.Instance.DataUpdated += OnRealtimeDataUpdated;
            _subscribed = true;
        }

        /// <summary>取消订阅实时数据变更。</summary>
        private void UnsubscribeRealtime()
        {
            if (!_subscribed) return;
            HeatingRealtimeService.Instance.DataUpdated -= OnRealtimeDataUpdated;
            _subscribed = false;
        }

        protected override void OnUserLoggedIn(UserInfo user)
        {
            LoadGroupNames();
        }
        #endregion

        #region 辅助
        private void SetStatus(string msg, bool success)
        {
            StatusMessage = msg;
            IsSuccess = success;
        }
        #endregion
    }
}
