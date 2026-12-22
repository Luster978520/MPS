using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common;
using MPS.Common.Models;
using System;

namespace MPS.Apps.ViewModels
{
    /// <summary>
    /// 物料新增/编辑对话框（两种模式共用一套界面）。
    ///
    /// add  ：新建一条物料，默认启用；
    /// edit ：编辑已有物料，保留 Id / Creator / CreateDate，只更新可改字段。
    ///
    /// 对话框只负责收集输入，落库由 <see cref="MaterialInfoViewModel"/> 统一处理。
    /// </summary>
    public class AddMaterialInfoDialogModel : BindableBase, IDialogAware, IDisposable
    {
        private readonly IEventAggregator _eventAggregator;
        private readonly IDialogService _dialogService;
        private SubscriptionToken _closeToken;

        private bool _isEditMode;

        public AddMaterialInfoDialogModel(IEventAggregator eventAggregator, IDialogService dialogService)
        {
            _eventAggregator = eventAggregator;
            _dialogService = dialogService;
            MaterialParam = new MaterialInfo { IsEnabled = true };

            SaveCommand = new DelegateCommand(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));

            _closeToken = _eventAggregator.GetEvent<CloseAllDialogsEvent>()
                .Subscribe(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
        }

        /// <summary>待新增/编辑的物料对象。</summary>
        public MaterialInfo MaterialParam { get; }

        /// <summary>对话框标题：新增 / 编辑。</summary>
        public string Title => LanguageManager.Instance[_isEditMode ? "Material_EditTitle" : "Material_AddTitle"];

        /// <summary>
        /// 条码规则当前字符数，供界面实时显示「共 N 位」。
        /// 由界面在输入变化时调用 <see cref="NotifyBarCodeRuleChanged"/> 触发刷新。
        /// </summary>
        public string BarCodeRuleLengthText =>
            LanguageManager.Instance.L("Material_BarCodeRuleLength",
                (MaterialParam?.MaterialBarCodeRule ?? "").Length);

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public event Action<IDialogResult> RequestClose;

        private void Save()
        {
            // 先 Trim 再校验，避免只输空格也能通过
            MaterialParam.MaterialPN = (MaterialParam.MaterialPN ?? "").Trim();
            MaterialParam.MaterialBatch = (MaterialParam.MaterialBatch ?? "").Trim();
            MaterialParam.MaterialBarCodeRule = (MaterialParam.MaterialBarCodeRule ?? "").Trim();
            MaterialParam.Remark = (MaterialParam.Remark ?? "").Trim();

            // 三项必填：物料PN / 物料批次码 / 条码规则
            if (string.IsNullOrEmpty(MaterialParam.MaterialPN))
            {
                _dialogService.ShowNotification(
                    LanguageManager.Instance["Set_ValidateTitle"],
                    LanguageManager.Instance["Material_PnRequired"]);
                return;
            }

            if (string.IsNullOrEmpty(MaterialParam.MaterialBatch))
            {
                _dialogService.ShowNotification(
                    LanguageManager.Instance["Set_ValidateTitle"],
                    LanguageManager.Instance["Material_BatchRequired"]);
                return;
            }

            if (string.IsNullOrEmpty(MaterialParam.MaterialBarCodeRule))
            {
                _dialogService.ShowNotification(
                    LanguageManager.Instance["Set_ValidateTitle"],
                    LanguageManager.Instance["Material_BarCodeRuleRequired"]);
                return;
            }

            // 校验顺序：条码规则优先，其次批次码，避免批次码提示盖住真正的规则冲突
            try
            {
                // ---- 1. 条码规则：全局唯一 + 同一 PN 只能有一条规则 ----
                // 先查「别的 PN 已占用该规则」
                var ruleOwner = DbContext.GetConfigDb().Queryable<MaterialInfo>()
                    .Where(m => m.MaterialBarCodeRule == MaterialParam.MaterialBarCodeRule
                                && m.MaterialPN != MaterialParam.MaterialPN
                                && m.Id != MaterialParam.Id)
                    .Select(m => m.MaterialPN)
                    .First();
                if (ruleOwner != null)
                {
                    _dialogService.ShowNotification(
                        LanguageManager.Instance["Set_ValidateTitle"],
                        LanguageManager.Instance.L("Material_BarCodeRuleDuplicate",
                            MaterialParam.MaterialBarCodeRule, ruleOwner));
                    return;
                }

                // 再查「本 PN 下已有的规则与本次输入不一致」（同一 PN 必须用同一条规则）
                var pnRule = DbContext.GetConfigDb().Queryable<MaterialInfo>()
                    .Where(m => m.MaterialPN == MaterialParam.MaterialPN
                                && m.MaterialBarCodeRule != MaterialParam.MaterialBarCodeRule
                                && m.MaterialBarCodeRule != ""
                                && m.MaterialBarCodeRule != null
                                && m.Id != MaterialParam.Id)
                    .Select(m => m.MaterialBarCodeRule)
                    .First();
                if (pnRule != null)
                {
                    _dialogService.ShowNotification(
                        LanguageManager.Instance["Set_ValidateTitle"],
                        LanguageManager.Instance.L("Material_PnRuleConflict",
                            MaterialParam.MaterialPN, pnRule));
                    return;
                }

                // ---- 2. 批次码：同一 PN 下不可重复 ----
                var dup = DbContext.GetConfigDb().Queryable<MaterialInfo>()
                    .Where(m => m.MaterialPN == MaterialParam.MaterialPN
                                && m.MaterialBatch == MaterialParam.MaterialBatch
                                && m.Id != MaterialParam.Id)
                    .Any();
                if (dup)
                {
                    _dialogService.ShowNotification(
                        LanguageManager.Instance["Set_ValidateTitle"],
                        LanguageManager.Instance["Material_BatchDuplicate"]);
                    return;
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Set_ValidateTitle"],
                    LanguageManager.Instance.L("Material_SaveFailed", ex.Message));
                return;
            }

            string user = AppManager.GetInstance()?.UserInfo?.Name ?? "System";
            if (_isEditMode)
            {
                MaterialParam.Modifier = user;
                MaterialParam.ModifyDate = DateTime.Now;
            }
            else
            {
                MaterialParam.Creator = user;
                MaterialParam.CreateDate = DateTime.Now;
            }

            RequestClose?.Invoke(new DialogResult(ButtonResult.OK,
                new DialogParameters { { "material", MaterialParam } }));
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed() => Dispose();

        /// <summary>条码规则输入变化时刷新「共 N 位」提示。</summary>
        public void NotifyBarCodeRuleChanged()
        {
            RaisePropertyChanged(nameof(BarCodeRuleLengthText));
        }

        /// <summary>
        /// 查询指定 PN 下已存在且非空的条码规则；查不到或查库失败返回 null。
        /// 用于新增时自动带入，使同一 PN 的规则保持一致。
        /// </summary>
        private string TryGetPnBarCodeRule(string pn)
        {
            if (string.IsNullOrWhiteSpace(pn)) return null;
            try
            {
                return DbContext.GetConfigDb().Queryable<MaterialInfo>()
                    .Where(m => m.MaterialPN == pn
                                && m.MaterialBarCodeRule != ""
                                && m.MaterialBarCodeRule != null)
                    .Select(m => m.MaterialBarCodeRule)
                    .First();
            }
            catch
            {
                // 带入失败不影响用户手填，交由保存时的校验兜底
                return null;
            }
        }

        public void OnDialogOpened(IDialogParameters parameters)
        {
            _isEditMode = string.Equals(
                parameters.ContainsKey("mode") ? parameters.GetValue<string>("mode") : "add",
                "edit", StringComparison.OrdinalIgnoreCase);

            if (_isEditMode)
            {
                var src = parameters.GetValue<MaterialInfo>("material");
                if (src != null)
                {
                    // 复制一份再编辑，用户点「取消」时原对象不被污染
                    MaterialParam.Id = src.Id;
                    MaterialParam.MaterialPN = src.MaterialPN;
                    MaterialParam.MaterialBatch = src.MaterialBatch;
                    MaterialParam.MaterialBarCodeRule = src.MaterialBarCodeRule;
                    MaterialParam.IsEnabled = src.IsEnabled;
                    MaterialParam.Remark = src.Remark;
                    MaterialParam.Creator = src.Creator;
                    MaterialParam.CreateDate = src.CreateDate;
                    MaterialParam.Modifier = src.Modifier;
                    MaterialParam.ModifyDate = src.ModifyDate;
                }
            }
            else
            {
                // 新增：沿用左侧选中的 PN，减少重复输入
                if (parameters.ContainsKey("pn"))
                {
                    string pn = parameters.GetValue<string>("pn");
                    if (!string.IsNullOrWhiteSpace(pn)) MaterialParam.MaterialPN = pn;
                }
                MaterialParam.IsEnabled = true;

                // 同一 PN 只对应一条条码规则：沿用该 PN 已有规则，避免用户手填冲突
                string inherited = TryGetPnBarCodeRule(MaterialParam.MaterialPN);
                if (!string.IsNullOrEmpty(inherited))
                {
                    MaterialParam.MaterialBarCodeRule = inherited;
                    RaisePropertyChanged(nameof(BarCodeRuleLengthText));
                }
            }

            RaisePropertyChanged(nameof(Title));
        }

        public void Dispose()
        {
            if (_closeToken != null)
            {
                _eventAggregator.GetEvent<CloseAllDialogsEvent>().Unsubscribe(_closeToken);
                _closeToken = null;
            }
        }
    }
}
