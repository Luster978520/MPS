using Prism.Commands;
using Prism.Events;
using Prism.Regions;
using Prism.Services.Dialogs;
using MPS.BusinessCore;
using MPS.Common;
using MPS.Common.AuthService;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService.Services;
using MPS.Common.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 校验条码维护页（单行配置表：整个页面只维护一条校验条码）。
    ///
    /// 「更新条码」= 调 MES 释放一枚新条码并覆盖当前行。优先使用业务配置中引用了
    /// <c>miReleaseSfcWithActivity</c> 类库的配置行，没有时回退 <c>miReleaseSfcByOrder</c>；
    /// 入参按命中的类库自动适配（数量固定 1，后者工单传空）。
    /// 「编辑」= 手动修改当前行的条码文本（不调 MES）。
    ///
    /// 数据存 DB 库 CheckBarcode 表；程序启动时若表为空，会插入一条测试条码。
    /// 本页不获取 PN。
    /// </summary>
    public class CheckBarcodeViewModel : PermissionAwareViewModelBase
    {
        /// <summary>
        /// 释放条码的接口类库候选，按优先级排列。
        /// 两个类库的入参契约不同，调用时按命中的配置行自动适配：
        ///   miReleaseSfcWithActivity  → [数量]
        ///   miReleaseSfcByOrder       → [数量, 工单号]（工单传空）
        /// </summary>
        private static readonly string[] ReleaseLibInterfaces =
        {
            "miReleaseSfcWithActivity",
            "miReleaseSfcByOrder",
        };

        private readonly IDialogService _dialogService;

        /// <summary>是否正在调用 MES（防连点）。</summary>
        private bool _busy;

        public CheckBarcodeViewModel(IEventAggregator eventAggregator, IDialogService dialogService)
            : base(eventAggregator)
        {
            _dialogService = dialogService;

            UpdateBarcodeCommand = new DelegateCommand(UpdateBarcode,
                () => CanUpdate && !_busy);
            EditCommand = new DelegateCommand(EditBarcode, () => CanEdit && CurrentBarcode != null);
            RefreshCommand = new DelegateCommand(() => _ = LoadAsync());

            _ = LoadAsync();
        }

        #region 权限
        public bool CanUpdate => HasPermission(PermissionKeys.CheckBarcodeUpdate);
        public bool CanEdit => HasPermission(PermissionKeys.CheckBarcodeEdit);

        protected override void OnUserLoggedIn(UserInfo user)
        {
            _ = LoadAsync();
        }
        #endregion

        #region 数据
        private ObservableCollection<CheckBarcode> _records = new ObservableCollection<CheckBarcode>();
        /// <summary>表内容（按约定只有一行，仍用集合承载以适配 DataGrid）。</summary>
        public ObservableCollection<CheckBarcode> Records
        {
            get => _records;
            set => SetProperty(ref _records, value);
        }

        private CheckBarcode _currentBarcode;
        public CheckBarcode CurrentBarcode
        {
            get => _currentBarcode;
            set
            {
                if (!SetProperty(ref _currentBarcode, value)) return;
                UpdateBarcodeCommand.RaiseCanExecuteChanged();
                EditCommand.RaiseCanExecuteChanged();
            }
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

        #region 命令
        public DelegateCommand UpdateBarcodeCommand { get; }
        public DelegateCommand EditCommand { get; }
        public DelegateCommand RefreshCommand { get; }
        #endregion

        #region 数据读取
        private async Task LoadAsync()
        {
            List<CheckBarcode> rows = null;
            string error = null;
            await Task.Run(() =>
            {
                try
                {
                    rows = DbContext.GetInstance()
                        .Queryable<CheckBarcode>()
                        .OrderBy(r => r.Id)
                        .ToList();
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            });

            if (error != null)
            {
                ReportError("CheckBarcode_LoadFailed", error);
                return;
            }

            Records = new ObservableCollection<CheckBarcode>(rows ?? new List<CheckBarcode>());
            CurrentBarcode = Records.FirstOrDefault();
            UpdateBarcodeCommand.RaiseCanExecuteChanged();
            EditCommand.RaiseCanExecuteChanged();
        }
        #endregion

        #region 更新条码：按业务配置调用 MES 释放一枚新条码
        /// <summary>
        /// 按钮入口。用 async void 是为了让异常与 busy 复位都在同一处收口；
        /// 命令的 CanExecute 由 <see cref="_busy"/> 与权限共同控制，避免连点重复释放。
        /// </summary>
        private async void UpdateBarcode()
        {
            if (!CanUpdate || _busy) return;
            _busy = true;
            UpdateBarcodeCommand.RaiseCanExecuteChanged();
            SetStatus(LanguageManager.Instance["CheckBarcode_Releasing"], true);

            try
            {
                int retCode = 0;
                string errMsg = "";
                List<string> sfcs = null;
                string interfaceName = null;

                await Task.Run(() =>
                {
                    try
                    {
                        // 按优先级在业务配置里找引用了候选类库的配置行（不在代码里硬写接口名）
                        Common.Models.BusinessConfigRow row = null;
                        foreach (var lib in ReleaseLibInterfaces)
                        {
                            row = MesInterfaceManager.Instance.FindBusinessConfigRowByInterfaceLib(lib);
                            if (row != null) break;
                        }

                        if (row == null || string.IsNullOrWhiteSpace(row.FunctionName))
                        {
                            retCode = 30001;
                            errMsg = LanguageManager.Instance.L("CheckBarcode_NoLibConfig",
                                string.Join(" / ", ReleaseLibInterfaces));
                            return;
                        }
                        interfaceName = row.FunctionName;

                        // 入参按类库契约区分：WithActivity 只要数量；ByOrder 要 [数量, 工单号]
                        var inputs = string.Equals(row.MesInterfaceLib, "miReleaseSfcByOrder", StringComparison.OrdinalIgnoreCase)
                            ? new List<object> { 1, "" }
                            : new List<object> { 1 };

                        var output = MesInterfaceManager.Instance.Invoke(interfaceName, inputs);
                        if (output == null || output.Count < 3)
                        {
                            retCode = 30001;
                            errMsg = LanguageManager.Instance["CheckBarcode_MesEmpty"];
                            return;
                        }
                        retCode = Convert.ToInt32(output[0]);
                        errMsg = output[1]?.ToString() ?? "";
                        sfcs = output[2] as List<string>;
                    }
                    catch (Exception ex)
                    {
                        retCode = 30001;
                        errMsg = ex.Message;
                    }
                });

                if (retCode != 0)
                {
                    SetStatus(LanguageManager.Instance["CheckBarcode_ReleaseFailed"] + " " + retCode + " " + errMsg, false);
                    try { DbContext.Error("", $"校验条码释放失败：接口[{interfaceName}] 代码[{retCode}] {errMsg}", 9999, "CheckBarcode"); } catch { }
                    return;
                }

                string barcode = sfcs?.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
                if (string.IsNullOrWhiteSpace(barcode))
                {
                    ReportError("CheckBarcode_SfcEmpty", "");
                    return;
                }

                barcode = barcode.Trim();
                string saveError = null;
                await Task.Run(() =>
                {
                    try { SaveBarcode(barcode); }
                    catch (Exception ex) { saveError = ex.Message; }
                });

                if (saveError != null)
                {
                    SetStatus(LanguageManager.Instance["CheckBarcode_SaveFailed"] + " " + barcode + " " + saveError, false);
                    try { DbContext.Error("", $"校验条码保存失败：{saveError}", 9999, "CheckBarcode"); } catch { }
                    return;
                }

                SetStatus(LanguageManager.Instance.L("CheckBarcode_UpdateOk", barcode), true);
                try
                {
                    OperationService.OperationRecord(MPS.Tool.Operation.Update,
                        LanguageManager.Instance["CheckBarcode_Title"] + ": " + barcode);
                }
                catch { }

                await LoadAsync();
            }
            catch (Exception ex)
            {
                ReportError("CheckBarcode_ReleaseFailed", ex.Message);
            }
            finally
            {
                _busy = false;
                UpdateBarcodeCommand.RaiseCanExecuteChanged();
            }
        }
        #endregion

        #region 编辑：手动修改当前行的条码
        private void EditBarcode()
        {
            if (!CanEdit || CurrentBarcode == null) return;

            var p = new DialogParameters
            {
                { "barcode", CurrentBarcode.Barcode ?? "" }
            };

            _dialogService.ShowDialog("EditCheckBarcodeDialog", p, result =>
            {
                if (result.Result != ButtonResult.OK) return;

                string newBarcode = result.Parameters.GetValue<string>("barcode");
                if (string.IsNullOrWhiteSpace(newBarcode))
                {
                    SetStatus(LanguageManager.Instance["CheckBarcode_EmptyNotAllowed"], false);
                    return;
                }
                newBarcode = newBarcode.Trim();

                try
                {
                    SaveBarcode(newBarcode);
                    SetStatus(LanguageManager.Instance.L("CheckBarcode_UpdateOk", newBarcode), true);
                    try
                    {
                        OperationService.OperationRecord(MPS.Tool.Operation.Update,
                            LanguageManager.Instance["CheckBarcode_Title"] + ": " + newBarcode);
                    }
                    catch { }
                    _ = LoadAsync();
                }
                catch (Exception ex)
                {
                    ReportError("CheckBarcode_SaveFailed", ex.Message);
                }
            });
        }
        #endregion

        #region 写入（保证单行）
        /// <summary>
        /// 把条码写入表：表为空时插入一行；有数据时覆盖第一行、并清掉多余行，
        /// 保证「整个表只保留一条」。
        /// </summary>
        private static void SaveBarcode(string barcode)
        {
            var db = DbContext.GetInstance();
            var rows = db.Queryable<CheckBarcode>().OrderBy(r => r.Id).ToList();

            if (rows.Count == 0)
            {
                db.Insertable(new CheckBarcode
                {
                    Barcode = barcode,
                    UpdateTime = DateTime.Now
                }).AS("CheckBarcode").ExecuteReturnIdentity();
                return;
            }

            var keep = rows[0];
            keep.Barcode = barcode;
            keep.UpdateTime = DateTime.Now;
            db.Updateable(keep).AS("CheckBarcode").ExecuteCommand();

            // 单行表：清除历史遗留的多余行
            foreach (var extra in rows.Skip(1))
            {
                db.Deleteable<CheckBarcode>().Where(r => r.Id == extra.Id).ExecuteCommand();
            }
        }
        #endregion

        #region 导航
        public override void OnNavigatedTo(NavigationContext navigationContext)
        {
            base.OnNavigatedTo(navigationContext);
            _ = LoadAsync();
        }
        #endregion

        #region 辅助
        private void SetStatus(string msg, bool success)
        {
            StatusMessage = msg;
            IsSuccess = success;
        }

        /// <summary>报告错误：状态栏显示本地化提示，同时写入错误日志。</summary>
        private void ReportError(string langKey, string detail)
        {
            SetStatus(LanguageManager.Instance.L(langKey, detail), false);
            try { DbContext.ErrorK("", langKey, 9999, "CheckBarcode", detail); } catch { }
        }
        #endregion
    }
}
