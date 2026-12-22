using OfficeOpenXml.FormulaParsing.FormulaExpressions;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Model;
using MPS.BusinessCore;
using MPS.Common;
using MPS.Common.AuthService.Services;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace MPS.Apps.ViewModels
{
    public class PlcTagViewModel : PermissionAwareViewModelBase
    {
        // 原有命令
        public DelegateCommand AddTagCommand { get; }
        public DelegateCommand BatchAddTagCommand { get; }
        public DelegateCommand<Tag> EditTagCommand { get; }
        public DelegateCommand<System.Collections.IList> DeleteTagCommand { get; }
        public DelegateCommand<Tag> WriteValueCommand { get; }
        public DelegateCommand RefreshCommand { get; }
        public DelegateCommand SaveTagCommand { get; }

        // 新增变量表
        public DelegateCommand AddGroupCommand { get; }
        public bool CanAddGroup => HasPermission(MPS.Common.AuthService.PermissionKeys.AddGroup);
        public DelegateCommand DeleteGroupCommand { get; }
        public bool CanDeleteGroup => HasPermission(MPS.Common.AuthService.PermissionKeys.DeleteGroup);
        private string _newGroupName;
        public string NewGroupName
        {
            get => _newGroupName;
            set => SetProperty(ref _newGroupName, value);
        }

        // Tab1 变量表：导入/导出
        public DelegateCommand ImportTagCommand { get; }
        public DelegateCommand ExportTagCommand { get; }

        // Tab2 MES表：保存MES、导入/导出
        public DelegateCommand SaveMesConfigCommand { get; }
        public DelegateCommand ImportMesConfigCommand { get; }
        public DelegateCommand ExportMesConfigCommand { get; }
        public DelegateCommand BatchSetMesCommand { get; }

        // 新增PN管理命令
        public DelegateCommand AddPnCommand { get; }
        public DelegateCommand RefreshPnListCommand { get; }
        public DelegateCommand DeletePnCommand { get; }

        private readonly IDialogService _dialogService;

        // 原有属性
        public Tag SelectedTag
        {
            get => _selectedTag;
            set => SetProperty(ref _selectedTag, value);
        }

        private ObservableCollection<Group> _plcGroups;
        public ObservableCollection<Group> PlcGroups
        {
            get => _plcGroups;
            set => SetProperty(ref _plcGroups, value);
        }

        private ObservableCollection<Tag> _tags;
        private Group _selectedGroup;
        public Group SelectedGroup
        {
            get => _selectedGroup;
            set
            {
                if (SetProperty(ref _selectedGroup, value))
                {
                    Converters.TagDetailConverter.CurrentGroup = value;
                    LoadTags();
                    LoadMesTagConfigs();
                }
            }
        }

        private SolidColorBrush _selectedColor;
        public SolidColorBrush SelectedColor
        {
            get => _selectedColor;
            set => SetProperty(ref _selectedColor, value);
        }

        private bool _isEditMode;
        /// <summary>编辑模式开关。false 时表格只读，true 时开放编辑（须同时具备编辑权限）。</summary>
        public bool IsEditMode
        {
            get => _isEditMode;
            set
            {
                if (SetProperty(ref _isEditMode, value))
                {
                    System.Diagnostics.Debug.WriteLine($"[PlcTag] IsEditMode -> {value} called from {new System.Diagnostics.StackTrace(1, false).GetFrame(0)?.GetMethod()?.Name}");
                    RaisePropertyChanged(nameof(IsNotEditMode));
                    RaisePropertyChanged(nameof(IsGridEditable));
                    // 同步批量编辑按钮文字
                    EditButtonText = value ? LanguageManager.Instance["Plc_BatchEditing"] : LanguageManager.Instance["Plc_BatchEdit"];
                }
            }
        }

        /// <summary>
        /// 是否实际允许编辑 MES 单元格。
        /// 必须同时满足：处于批量编辑模式 且 当前用户已登录并具备"批量编辑"权限。
        /// 未登录/无权限时即使开启了编辑模式仍保持只读。
        /// </summary>
        public bool IsGridEditable => IsEditMode && HasPermission(MPS.Common.AuthService.PermissionKeys.EditAllTag);

        /// <summary>单元格只读标志（IsGridEditable 取反），用于 DataGrid 列 IsReadOnly 绑定。</summary>
        public bool IsNotEditMode => !IsGridEditable;

        public DelegateCommand EditAllCommand { get; private set; }

        private Tag _selectedTag;
        public ObservableCollection<Tag> Tags
        {
            get => _tags;
            set => SetProperty(ref _tags, value);
        }

        // 新增PN管理属性
        private ObservableCollection<string> _configuredPnList;
        /// <summary>当前生效的变量值订阅，重新绑定前统一解绑，避免重复注册累积。</summary>
        private readonly List<MesValueBinding> _mesValueBindings = new List<MesValueBinding>();        public ObservableCollection<string> ConfiguredPnList
        {
            get => _configuredPnList;
            set => SetProperty(ref _configuredPnList, value);
        }

        private string _selectedPn;
        public string SelectedPn
        {
            get => _selectedPn;
            set
            {
                if (SetProperty(ref _selectedPn, value))
                {
                    OnPnChanged();
                }
            }
        }

        private string _newPnNumber;
        public string NewPnNumber
        {
            get => _newPnNumber;
            set => SetProperty(ref _newPnNumber, value);
        }

        /// <summary>新增PN时可选的模板PN列表（来自已配置PN，默认PN排首位）。</summary>
        private ObservableCollection<string> _templatePnList;
        public ObservableCollection<string> TemplatePnList
        {
            get => _templatePnList;
            set => SetProperty(ref _templatePnList, value);
        }

        /// <summary>当前选中的模板PN，为空时按「默认」处理。</summary>
        private string _selectedTemplatePn;
        public string SelectedTemplatePn
        {
            get => _selectedTemplatePn;
            set => SetProperty(ref _selectedTemplatePn, value);
        }

        public bool KeepAlive => false;

        string configPath = Path.Combine(Directory.GetCurrentDirectory(), "Config");

        public bool CanAddPn => HasPermission(MPS.Common.AuthService.PermissionKeys.AddPn);
        public bool CanRefreshPn => HasPermission(MPS.Common.AuthService.PermissionKeys.RefreshPn);
        public bool CanDeletePn => HasPermission(MPS.Common.AuthService.PermissionKeys.DeletePn);
        public bool CanAddTag => HasPermission(MPS.Common.AuthService.PermissionKeys.AddTag);
        public bool CanEditTag => HasPermission(MPS.Common.AuthService.PermissionKeys.EditTag);
        public bool CanDeleteTag => HasPermission(MPS.Common.AuthService.PermissionKeys.DeleteTag);
        public bool CanSaveMes => HasPermission(MPS.Common.AuthService.PermissionKeys.SaveMes);
        public bool CanSaveTag => HasPermission(MPS.Common.AuthService.PermissionKeys.SaveTag);
        public bool CanEditAll => HasPermission(MPS.Common.AuthService.PermissionKeys.EditAllTag);
        public bool CanWriteTag => HasPermission(MPS.Common.AuthService.PermissionKeys.WriteTag);
        public bool CanImportTag => HasPermission(MPS.Common.AuthService.PermissionKeys.ImportTag);
        public bool CanExportTag => HasPermission(MPS.Common.AuthService.PermissionKeys.ExportTag);
        public bool CanImportMes => HasPermission(MPS.Common.AuthService.PermissionKeys.ImportMes);
        public bool CanExportMes => HasPermission(MPS.Common.AuthService.PermissionKeys.ExportMes);

        private ObservableCollection<MesTagConfig> _mesTagConfigs;
        public ObservableCollection<MesTagConfig> MesTagConfigs
        {
            get => _mesTagConfigs;
            set => SetProperty(ref _mesTagConfigs, value);
        }

        private MesTagConfig _selectedMesTagConfig;
        public MesTagConfig SelectedMesTagConfig
        {
            get => _selectedMesTagConfig;
            set => SetProperty(ref _selectedMesTagConfig, value);
        }

        /// <summary>MES 页多选行（批量设值用）。</summary>
        public ObservableCollection<MesTagConfig> SelectedMesConfigs { get; } = new ObservableCollection<MesTagConfig>();

        public bool IsDefaultPn => SelectedPn == "默认";
        public bool IsNotDefaultPn => !IsDefaultPn;

        /// <summary>用户登录/注销后刷新"实际可编辑"标志（依赖登录状态与权限）。</summary>
        protected override void OnUserLoggedIn(MPS.Common.AuthService.UserInfo user)
        {
            base.OnUserLoggedIn(user);
            // 未登录时强制回到只读；已登录时按当前编辑模式与权限刷新
            RaisePropertyChanged(nameof(IsGridEditable));
            RaisePropertyChanged(nameof(IsNotEditMode));
        }

        public PlcTagViewModel(IDialogService dialogService, Prism.Events.IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            _dialogService = dialogService;

            // 初始化PN列表（先加载PN列表，会设置默认值）
            LoadPnList();

            SaveTagCommand = new DelegateCommand(SaveTag);
            AddTagCommand = new DelegateCommand(AddTag);
            BatchAddTagCommand = new DelegateCommand(BatchAddTags);
            EditTagCommand = new DelegateCommand<Tag>(EditTag);
            DeleteTagCommand = new DelegateCommand<System.Collections.IList>(DeleteTags);
            WriteValueCommand = new DelegateCommand<Tag>(WriteValue);
            RefreshCommand = new DelegateCommand(LoadGroups);
            EditAllCommand = new DelegateCommand(EditAll);

            // Tab1 变量表导入/导出
            ImportTagCommand = new DelegateCommand(ImportTags);
            ExportTagCommand = new DelegateCommand(ExportTags);

            // 新增变量表
            AddGroupCommand = new DelegateCommand(AddGroup);
            DeleteGroupCommand = new DelegateCommand(DeleteGroup);

            // Tab2 MES表
            SaveMesConfigCommand = new DelegateCommand(SaveMesConfigs);
            ImportMesConfigCommand = new DelegateCommand(ImportMesConfigs);
            ExportMesConfigCommand = new DelegateCommand(ExportMesConfigs);
            BatchSetMesCommand = new DelegateCommand(BatchSetMes);

            // 初始化PN管理命令
            AddPnCommand = new DelegateCommand(AddPn);
            RefreshPnListCommand = new DelegateCommand(LoadPnList);
            DeletePnCommand = new DelegateCommand(DeleteSelectedPn);

            // 异步加载 Groups（避免连接 PLC 阻塞 UI）
            LoadGroups();
        }

        /// <summary>
        /// 导航离开时解除变量订阅并释放大型数据集合，让 GC 快速回收，
        /// 避免每个导航 VM 持留整块 PLC/MES 数据导致工作集爬升。
        /// </summary>
        public override void OnNavigatedFrom(Prism.Regions.NavigationContext navigationContext)
        {
            // 必须先解绑：Tag.Result 由 Group 长期持有，不解绑会让本 VM 被轮询线程永久引用
            UnbindMesConfigValues();
            PlcGroups = null;
            Tags = null;
            ConfiguredPnList = null;
            MesTagConfigs = null;
            base.OnNavigatedFrom(navigationContext);
        }

        #region PN管理方法

        /// <summary>
        /// 加载PN列表
        /// </summary>
        private void LoadPnList()
        {
            var pnList = PnGroupManager.Instance.GetAllConfiguredPnList();
            ConfiguredPnList = new ObservableCollection<string>(pnList);

            if (ConfiguredPnList.Contains("默认"))
            {
                SelectedPn = "默认";
            }
            else if (ConfiguredPnList.Count > 0)
            {
                SelectedPn = ConfiguredPnList[0];
            }

            LoadTemplatePnList();
        }

        /// <summary>
        /// 刷新「模板PN」下拉：默认PN排首位，其余按名称排序。
        /// 已选中的模板PN若仍存在则保留，否则回退到默认PN。
        /// </summary>
        private void LoadTemplatePnList()
        {
            var list = (ConfiguredPnList ?? new ObservableCollection<string>()).ToList();

            var ordered = new List<string>();
            if (list.Contains("默认")) ordered.Add("默认");
            ordered.AddRange(list.Where(x => x != "默认").OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

            string previous = SelectedTemplatePn;
            TemplatePnList = new ObservableCollection<string>(ordered);

            if (!string.IsNullOrEmpty(previous) && ordered.Contains(previous))
                SelectedTemplatePn = previous;
            else
                SelectedTemplatePn = ordered.Contains("默认") ? "默认" : ordered.FirstOrDefault();
        }

        /// <summary>
        /// PN切换时重新加载Groups
        /// </summary>
        private void OnPnChanged()
        {
            if (string.IsNullOrEmpty(SelectedPn))
            {
                MesTagConfigs = new ObservableCollection<MesTagConfig>();
                return;
            }

            RaisePropertyChanged(nameof(IsDefaultPn));
            RaisePropertyChanged(nameof(IsNotDefaultPn));

            if (SelectedGroup != null)
                LoadMesTagConfigs();
        }

        public void LoadMesTagConfigs()
        {
            if (SelectedGroup == null || string.IsNullOrEmpty(SelectedPn))
            {
                MesTagConfigs = new ObservableCollection<MesTagConfig>();
                return;
            }

            var configs = DbContext.GetConfigDb().Queryable<MesTagConfig>()
                .Where(x => x.Pn == SelectedPn && x.GroupName == SelectedGroup.GroupName)
                .OrderBy(x => x.TagName)
                .ToList();

            // 为当前变量表中尚未配置的行补齐默认配置（所有 PN，不限于默认）
            // 补齐时统一使用数值输入类型，避免后续导出/上传为空
            if (IsDefaultPn || SelectedGroup.Tags.Count > 0)
            {
                var existingNames = new HashSet<string>(configs.Select(c => c.TagName ?? ""), StringComparer.OrdinalIgnoreCase);
                foreach (var tag in SelectedGroup.Tags)
                {
                    if (existingNames.Contains(tag.TagName)) continue;
                    var cfg = new MesTagConfig
                    {
                        Pn = SelectedPn,
                        GroupName = SelectedGroup.GroupName,
                        TagName = tag.TagName,
                        MesName = tag.TagName,
                        MesDataType = (int)ParameterDataType.NUMBER,
                        LowerLimit = 0,
                        UpperLimit = 0,
                        IsChecked = false,
                        IsUpload = false,
                        DataGroup = ""
                    };
                    DbContext.GetConfigDb().Insertable(cfg).ExecuteCommand();
                    existingNames.Add(tag.TagName);
                    configs.Add(cfg);
                }
            }

            // 过滤：MES 配置里的 TagName 在变量表中已不存在（对应变量被删/未定义）的行，界面不显示。
            if (SelectedGroup != null)
            {
                var validNames = new HashSet<string>(
                    SelectedGroup.Tags.Select(t => t.TagName ?? ""), StringComparer.OrdinalIgnoreCase);
                configs = configs.Where(c => validNames.Contains(c.TagName ?? "")).ToList();
            }

            MesTagConfigs = new ObservableCollection<MesTagConfig>(configs);
            BindMesConfigValues(MesTagConfigs);
        }

        /// <summary>
        /// 将变量实时值桥接到 MesTagConfig：订阅 Tag.Result.PropertyChanged 更新 CurrentValue，
        /// 并在开启校验时按上下限判断超限（IsOutOfRange）。避免多线程 UI 冲突，用 Dispatcher 同步。
        /// 每次重新绑定前先解除上一轮订阅：Tag 随 Group 长期存活、轮询 30ms 一次，
        /// 若重复叠加闭包，每轮询会触发 N 次 Dispatcher 投递，UI 线程排队的任务越堆越多。
        /// </summary>
        private void BindMesConfigValues(IEnumerable<MesTagConfig> configs)
        {
            // 先解除上一轮订阅（切 PN / 切变量表 / 切页面都会走到这里）
            UnbindMesConfigValues();

            var group = SelectedGroup;
            if (configs == null || group == null) return;

            foreach (var cfg in configs)
            {
                var tag = group.GetTag(cfg.TagName);
                if (tag == null) continue;
                UpdateMesConfigFromTag(cfg, tag);

                // 保存可解绑的具名处理委托：Tag 与 Result 在构造后不变，可长期持有引用
                var result = tag.Result;
                if (result == null) continue;

                var boundCfg = cfg;
                var boundTag = tag;
                System.ComponentModel.PropertyChangedEventHandler handler = (s, e) =>
                {
                    if (e.PropertyName != nameof(MPS.Tool.TagResult.Value)) return;
                    var ui = Application.Current?.Dispatcher;
                    if (ui == null) UpdateMesConfigFromTag(boundCfg, boundTag);
                    else ui.BeginInvoke(new Action(() => UpdateMesConfigFromTag(boundCfg, boundTag)));
                };

                result.PropertyChanged += handler;
                _mesValueBindings.Add(new MesValueBinding { Result = result, Handler = handler });
            }
        }

        /// <summary>解除所有变量值订阅，防止重复绑定造成句柄与闭包泄漏。</summary>
        private void UnbindMesConfigValues()
        {
            foreach (var b in _mesValueBindings)
            {
                try { b.Result.PropertyChanged -= b.Handler; } catch { }
            }
            _mesValueBindings.Clear();
        }

        /// <summary>一条变量值订阅记录，用于精确解绑。</summary>
        private sealed class MesValueBinding
        {
            public MPS.Tool.TagResult Result { get; set; }
            public System.ComponentModel.PropertyChangedEventHandler Handler { get; set; }
        }

        private void UpdateMesConfigFromTag(MesTagConfig cfg, MPS.Tool.Tag tag)
        {
            cfg.CurrentValue = tag?.Result?.Value?.ToString() ?? "";
            cfg.IsOutOfRange = cfg.IsChecked && TryParseValue(tag.Result?.Value, out double val)
                               && (val < cfg.LowerLimit || val > cfg.UpperLimit);
        }

        private static bool TryParseValue(object v, out double result)
        {
            result = 0;
            if (v == null) return false;
            var str = v.ToString();
            return double.TryParse(str, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out result);
        }

        /// <summary>
        /// 添加新的PN配置
        /// </summary>
        private async void AddPn()
        {
            if (string.IsNullOrEmpty(NewPnNumber))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedPnNumber"]);
                return;
            }

            string pn = NewPnNumber.Trim();
            string templatePn = SelectedTemplatePn;
            string message;
            var task = await Task.Run(() =>
            {
                string msg2;
                bool ok2 = PnGroupManager.Instance.AddPnConfig(pn, templatePn, out msg2);
                return new { ok = ok2, err = msg2 };
            });
            message = task.err;

            if (task.ok)
            {
                // 刷新PN列表
                LoadPnList();
                // 选中新添加的PN
                SelectedPn = pn;
                // 清空输入框
                NewPnNumber = string.Empty;

                // 记录操作日志
                OperationService.OperationRecord(Operation.Add, LanguageManager.Instance.L("Plc_OpAddPn", SelectedPn));
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_PnCreated"]);
            }
            else
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], message);
            }
        }

        /// <summary>
        /// 删除当前选中的 PN 配置（默认为基底数据，不允许删除）。
        /// </summary>
        private async void DeleteSelectedPn()
        {
            if (string.IsNullOrEmpty(SelectedPn))
                return;

            if (IsDefaultPn)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["Plc_DefaultPnNotDeletable"]);
                return;
            }

            string pn = SelectedPn;
            string confirm = LanguageManager.Instance.L("Plc_ConfirmDeletePn", pn);
            var result = await ShowConfirm(confirm);
            if (result != true)
                return;

            string message;
            var task = await Task.Run(() =>
            {
                string msg2;
                bool ok2 = PnGroupManager.Instance.DeletePnConfig(pn, out msg2);
                return new { ok = ok2, err = msg2 };
            });
            message = task.err;

            if (task.ok)
            {
                SelectedGroup = null;
                SelPnlRefresh();
                LoadPnList();
                if (ConfiguredPnList.Count > 0)
                    SelectedPn = ConfiguredPnList[0];
                else
                    SelectedPn = "默认";

                OperationService.OperationRecord(Operation.Delete, LanguageManager.Instance.L("Plc_OpDeletePn", pn));
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], message);
            }
            else
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], message);
            }
        }

        private void SelPnlRefresh()
        {
            MesTagConfigs = new ObservableCollection<MPS.Common.AuthService.Model.MesTagConfig>();
        }

        /// <summary>弹出确认对话框（返回 true=用户确认）。</summary>
        private System.Threading.Tasks.Task<bool?> ShowConfirm(string message)
        {
            var tcs = new System.Threading.Tasks.TaskCompletionSource<bool?>();
            _dialogService.ShowDialog("ConfirmDialog", new DialogParameters { { "message", message } },
                r => tcs.SetResult(r.Result == ButtonResult.OK));
            return tcs.Task;
        }

        #endregion

        private async void LoadGroups()
        {
            // 显示数据库中所有变量表分组（含未关联业务配置的，便于新增/编辑/删除）
            var allNames = MPS.BusinessCore.VariableTableService.GetAllGroupNames();
            if (allNames.Count == 0)
            {
                PlcGroups = new ObservableCollection<Group>();
                return;
            }

            var groupList = await Task.Run(() =>
            {
                var list = new List<Group>();
                foreach (var groupName in allNames)
                {
                    try
                    {
                        var group = PnGroupManager.Instance.GetGroup(groupName);
                        if (group != null)
                            list.Add(group);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"加载Group失败: {ex.Message}");
                    }
                }
                return list;
            });

            PlcGroups = new ObservableCollection<Group>(groupList);
        }

        public void LoadTags()
        {
            // 复用同一 ObservableCollection 对象，用 Clear+Add 触发 CollectionChanged，
            // 避免直接替换 Tags 引用后 DataGrid 重绑时序问题导致"新增变量后不刷新/不能改值"。
            if (Tags == null)
                Tags = new ObservableCollection<Tag>();
            else
                Tags.Clear();

            if (SelectedGroup != null)
            {
                foreach (var t in SelectedGroup.Tags)
                    Tags.Add(t);
            }

            // 集合内容已重建，清空旧选中项以免指向已被替换的旧 Tag 对象
            SelectedTag = null;
        }

        /// <summary>
        /// 变量表增/改后，VariableTableService 已通过 PnGroupManager.RefreshGroup 重建了 Group，
        /// 此方法刷新 SelectedGroup（指向新实例）并同步更新 PlcGroups 列表中的旧引用。
        /// 确保界面显示最新变量表。
        /// </summary>
        private void RefreshSelectedGroupAfterChange()
        {
            if (SelectedGroup == null) return;
            var refreshed = PnGroupManager.Instance.GetGroup(SelectedGroup.GroupName);
            if (refreshed != null)
            {
                SelectedGroup = refreshed;
                UpdatePlcGroupsList(refreshed);
            }
        }

        /// <summary>更新 PlcGroups 中同名 Group 的引用，确保列表同步。</summary>
        private void UpdatePlcGroupsList(Group refreshed)
        {
            if (PlcGroups == null) return;
            for (int i = 0; i < PlcGroups.Count; i++)
            {
                if (string.Equals(PlcGroups[i].GroupName, refreshed.GroupName, StringComparison.OrdinalIgnoreCase))
                {
                    PlcGroups[i] = refreshed;
                    break;
                }
            }
        }

        private async void SaveTag()
        {
            if (SelectedGroup == null) return;
            string groupName = SelectedGroup.GroupName;
            // 批量编辑：将界面当前 Tags 整体写回数据库变量表（覆盖该 group）
            var defs = Tags?.Select(t => new TagDefinition
            {
                GroupName = groupName,
                TagName = t.TagName,
                Protocol = "SIEMENSS7",
                IP = t.Connection?.IP ?? "",
                DataType = t.DataType.ToString(),
                DbNumber = t.Dbnr,
                StartAddress = t.StartAddress,
                Length = t.DataLength,
                Bit = t.DataBit,
                Remark = t.Remark
            }).ToList();
            if (defs == null)
            {
                IsEditMode = false;
                return;
            }

            // 无变化则跳过：避免"双击写值/切组/离开页面"等场景下无条件 ReplaceAll + 全量重建连接。
            bool changed = await Task.Run(() => HasTagDefinitionsChanged(groupName, defs));
            if (!changed)
            {
                IsEditMode = false;
                LoadTags();
                LoadMesTagConfigs();
                return;
            }

            bool ok = await Task.Run(() => MPS.BusinessCore.VariableTableService.ReplaceAll(groupName, defs));
            if (!ok)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["Plc_SaveTagFailed"]);
                return;
            }
            IsEditMode = false;

            // 先重建再刷新，确保 VM 拿到重建后真正在轮询的 Group 实例
            await Task.Run(() => MPS.Apps.AppManager.GetInstance().RebuildPlcCommunication());
            RefreshSelectedGroupAfterChange();
            LoadTags();
            LoadMesTagConfigs();
        }

        /// <summary>对比界面 Tags 与数据库现有变量定义，判断是否真有变化（无变化则无需写库/重建）。</summary>
        private static bool HasTagDefinitionsChanged(string groupName, List<TagDefinition> defs)
        {
            try
            {
                var old = MPS.BusinessCore.VariableTableService.GetDefinitions(groupName);
                if (old == null) return true;
                if (old.Count != defs.Count) return true;
                var a = old.OrderBy(x => x.TagName, StringComparer.OrdinalIgnoreCase).ToList();
                var b = defs.OrderBy(x => x.TagName, StringComparer.OrdinalIgnoreCase).ToList();
                for (int i = 0; i < a.Count; i++)
                {
                    var x = a[i]; var y = b[i];
                    if (!string.Equals(x.TagName, y.TagName, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(x.IP ?? "", y.IP ?? "", StringComparison.OrdinalIgnoreCase)
                        || x.DbNumber != y.DbNumber
                        || x.StartAddress != y.StartAddress
                        || x.Length != y.Length
                        || x.Bit != y.Bit
                        || !string.Equals((x.DataType ?? "").Trim(), (y.DataType ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            catch
            {
                return true;   // 读取失败按"有变化"处理，保守走原流程
            }
        }

        private string _editButtonText;
        public string EditButtonText
        {
            get => _editButtonText ?? LanguageManager.Instance["Plc_BatchEdit"];
            set => SetProperty(ref _editButtonText, value);
        }

        private void EditAll()
        {
            // 权限校验：未登录或无"批量编辑"权限时禁止开放编辑（按钮 IsEnabled 已控制，
            // 此处双重校验防止绕过；同时保证"不登录不可编辑"）。
            if (!HasPermission(MPS.Common.AuthService.PermissionKeys.EditAllTag))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], "无权限编辑");
                return;
            }

            // 默认只读：点击后开放 MES 配置列编辑；再次点击退出恢复只读。
            IsEditMode = !IsEditMode;
            if (!IsEditMode)
            {
                // 退出编辑时刷新配置（放弃未保存修改）
                LoadMesTagConfigs();
            }
        }

        private void AddTag()
        {
            if (SelectedGroup == null) return;
            var parameters = new DialogParameters
            {
                { "group", SelectedGroup },
                {"index", Tags.IndexOf(SelectedTag) }
            };

            _dialogService.ShowDialog("AddPlcTagDialog", parameters, async result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var newTag = result.Parameters.GetValue<Tag>("tag");

                    // 写数据库变量表（异步后台执行，不阻塞 UI）
                    string grpName = SelectedGroup.GroupName;
                    string dtVal = newTag.DataType.ToString();
                    string ipVal = newTag.Connection?.IP ?? "";
                    var task = await Task.Run(() =>
                    {
                        string e2;
                        bool ok2 = VariableTableService.Add(grpName, new TagDefinition
                        {
                            GroupName = grpName,
                            TagName = newTag.TagName,
                            Protocol = "SIEMENSS7",
                            IP = ipVal,
                            DataType = dtVal,
                            DbNumber = newTag.Dbnr,
                            StartAddress = newTag.StartAddress,
                            Length = newTag.DataLength,
                            Bit = newTag.DataBit,
                            Remark = newTag.Remark
                        }, out e2);
                        return new { ok = ok2, err = e2 };
                    });

                    if (!task.ok)
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], task.err);
                        return;
                    }

                    OperationService.OperationRecord(MPS.Tool.Operation.Add, LanguageManager.Instance.L("Plc_OpAddTag", newTag.TagName, ipVal, dtVal, newTag.Dbnr, newTag.StartAddress, newTag.DataLength, newTag.DataBit));
                    // 必须先重建再刷新：RebuildPlcCommunication 内部会 RefreshAllGroups+Reload，
                    // 用全新的 Group 实例替换缓存；若先刷新，VM 拿到的是随后被清掉缓存的孤儿 Group（不轮询）。
                    await Task.Run(() => MPS.Apps.AppManager.GetInstance().RebuildPlcCommunication());
                    RefreshSelectedGroupAfterChange();
                    LoadTags();
                    LoadMesTagConfigs();
                }
            });
        }

        private void BatchAddTags()
        {
            if (SelectedGroup == null) return;
            var parameters = new DialogParameters
            {
                { "group", SelectedGroup },
                { "lastTag", Tags?.LastOrDefault() }
            };

            _dialogService.ShowDialog("BatchAddTagDialog", parameters, async result =>
            {
                if (result.Result != ButtonResult.OK) return;
                var newTags = result.Parameters.GetValue<List<Tag>>("tags");
                if (newTags == null || newTags.Count == 0) return;

                string grpName = SelectedGroup.GroupName;
                var task = await Task.Run(() =>
                {
                    string e2;
                    var addedList = new List<Tag>();
                    foreach (var t in newTags)
                    {
                        bool ok = VariableTableService.Add(grpName, new TagDefinition
                        {
                            GroupName = grpName,
                            TagName = t.TagName,
                            Protocol = "SIEMENSS7",
                            IP = t.Connection?.IP ?? "",
                            DataType = t.DataType.ToString(),
                            DbNumber = t.Dbnr,
                            StartAddress = t.StartAddress,
                            Length = t.DataLength,
                            Bit = 0,
                            Remark = ""
                        }, out e2);
                        if (ok) addedList.Add(t);
                    }
                    return new { added = addedList, err = "" };
                });

                var added = task.added;
                if (added.Count > 0)
                {
                    foreach (var t in added)
                        OperationService.OperationRecord(MPS.Tool.Operation.Add,
                            LanguageManager.Instance.L("Plc_OpAddTag", t.TagName, t.Connection?.IP ?? "", t.DataType.ToString(), t.Dbnr, t.StartAddress, t.DataLength, 0));
                    // 先重建再刷新，确保 VM 拿到重建后真正在轮询的 Group 实例
                    await Task.Run(() => MPS.Apps.AppManager.GetInstance().RebuildPlcCommunication());
                    RefreshSelectedGroupAfterChange();
                    LoadTags();
                    LoadMesTagConfigs();
                }
            });
        }

        private void EditTag(Tag tag)
        {
            if (tag == null) return;
            var originalTagName = tag.TagName;

            var parameters = new DialogParameters
            {
                { "tag", tag },
                { "group", SelectedGroup },
                { "index", Tags.IndexOf(tag) }
            };
            _dialogService.ShowDialog("AddPlcTagDialog", parameters, async result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var newTag = result.Parameters.GetValue<Tag>("tag");

                    // 写数据库变量表（异步，不阻塞 UI）
                    string grpName = SelectedGroup.GroupName;
                    string dtVal = newTag.DataType.ToString();
                    string ipVal = newTag.Connection?.IP ?? "";
                    var task = await Task.Run(() =>
                    {
                        string e2;
                        bool ok2 = VariableTableService.Update(grpName, originalTagName, new TagDefinition
                        {
                            GroupName = grpName,
                            TagName = newTag.TagName,
                            Protocol = "SIEMENSS7",
                            IP = ipVal,
                            DataType = dtVal,
                            DbNumber = newTag.Dbnr,
                            StartAddress = newTag.StartAddress,
                            Length = newTag.DataLength,
                            Bit = newTag.DataBit,
                            Remark = newTag.Remark
                        }, out e2);
                        return new { ok = ok2, err = e2 };
                    });

                    if (!task.ok)
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], task.err);
                        return;
                    }

                    List<string> changes = new List<string>();
                    if (tag.TagName != newTag.TagName)
                        changes.Add($"TagName:{tag.TagName}=>{newTag.TagName}");
                    if (tag.Dbnr != newTag.Dbnr)
                        changes.Add($"Dbnr:{tag.Dbnr}=>{newTag.Dbnr}");
                    if (tag.StartAddress != newTag.StartAddress)
                        changes.Add($"StartAddress:{tag.StartAddress}=>{newTag.StartAddress}");
                    if (tag.DataType != newTag.DataType)
                        changes.Add($"DataType:{tag.DataType}=>{newTag.DataType}");
                    if (tag.DataBit != newTag.DataBit)
                        changes.Add($"DataBit:{tag.DataBit}=>{newTag.DataBit}");
                    if (tag.DataLength != newTag.DataLength)
                        changes.Add($"DataLength:{tag.DataLength}=>{newTag.DataLength}");

                    string changeLog = changes.Count > 0
                        ? string.Join(", ", changes)
                        : LanguageManager.Instance["Plc_NoChange"];

                    OperationService.OperationRecord(Operation.Update, LanguageManager.Instance.L("Plc_OpEditTag", newTag.TagName, changeLog));
                    // 先重建再刷新，确保 VM 持有的是重建后真正在轮询的 Group 实例
                    await Task.Run(() => MPS.Apps.AppManager.GetInstance().RebuildPlcCommunication());
                    RefreshSelectedGroupAfterChange();
                    LoadTags();
                    LoadMesTagConfigs();
                }
            });

        }

        private void DeleteTags(System.Collections.IList list)
        {
            var targets = (list == null ? null : list.Cast<Tag>().Where(t => t != null).ToList())
                          ?? new List<Tag>();
            if (targets.Count == 0 || SelectedGroup == null)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NoSelDel"]);
                return;
            }

            string confirmMsg = string.Format(LanguageManager.Instance["Plc_DelTagsConfirm"], targets.Count);
            var confirm = new DialogParameters
            {
                { "title", LanguageManager.Instance["Common_DelConfirm"] },
                { "message", confirmMsg }
            };
            _dialogService.ShowDialog("ConfirmDialog", confirm, async result =>
            {
                if (result.Result != ButtonResult.OK) return;

                string grpName = SelectedGroup.GroupName;
                var task = await Task.Run(() =>
                {
                    string e2;
                    var deleted = new List<string>();
                    foreach (var t in targets)
                    {
                        if (VariableTableService.Delete(grpName, t.TagName, out e2))
                            deleted.Add(t.TagName);
                    }
                    return new { deleted, err = "" };
                });
                var delList = task.deleted;

                // 同步移除内存中 Group 的已删变量
                if (SelectedGroup != null)
                {
                    var g = SelectedGroup;
                    foreach (var name in delList)
                    {
                        var removeTarget = g.Tags.FirstOrDefault(t => string.Equals(t.TagName, name, StringComparison.OrdinalIgnoreCase));
                        if (removeTarget != null) g.Tags.Remove(removeTarget);
                        if (g.TagsDictionary.ContainsKey(name))
                            g.TagsDictionary.Remove(name);
                    }
                }

                foreach (var name in delList)
                    OperationService.OperationRecord(Operation.Delete, LanguageManager.Instance.L("Plc_OpDelTag", name));

                // 先重建再刷新：RebuildPlcCommunication 会用全新 Group 替换缓存，
                // 手动改旧 SelectedGroup 的 Tags 无意义（该实例会被丢弃），统一以重建结果为准。
                await Task.Run(() => MPS.Apps.AppManager.GetInstance().RebuildPlcCommunication());
                RefreshSelectedGroupAfterChange();
                LoadTags();
                LoadMesTagConfigs();
            });
        }

        private void WriteValue(Tag tag)
        {
            if (tag == null) return;

            var parameters = new DialogParameters
            {
                { "tag", tag }
            };

            _dialogService.ShowDialog("WriteValueDialog", parameters, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var value = result.Parameters.GetValue<object>("value");
                    try
                    {
                        tag.WriteValue(value);
                    }
                    catch (Exception ex)
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], ex.Message);
                    }
                    LoadTags();
                }
            });
        }


        public void FlushLogs(string log)
        {
            try
            {
                OperationService.OperationRecord(
                    Operation.Update,
                    string.Join(Environment.NewLine, log)
                );
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"日志写入失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 新增变量表分组（写入数据库）。
        /// </summary>
        private async void AddGroup()
        {
            if (string.IsNullOrWhiteSpace(NewGroupName))
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedGroupName"]);
                return;
            }

            string name = NewGroupName.Trim();
            var task = await Task.Run(() =>
            {
                string e2;
                bool ok2 = MPS.BusinessCore.VariableTableService.CreateGroup(name, out e2);
                return new { ok = ok2, err = e2 };
            });
            if (task.ok)
            {
                NewGroupName = string.Empty;
                LoadGroups();
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_GroupCreated"]);
            }
            else
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], task.err);
            }
        }

        /// <summary>
        /// 删除变量表分组。
        /// </summary>
        private void DeleteGroup()
        {
            if (SelectedGroup == null)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_NeedSelectGroup"]);
                return;
            }
            var confirm = new DialogParameters
            {
                { "title", LanguageManager.Instance["Common_DelConfirm"] },
                { "message", LanguageManager.Instance.L("Plc_DelGroupConfirm", SelectedGroup.GroupName) }
            };
            _dialogService.ShowDialog("ConfirmDialog", confirm, async result =>
            {
                if (result.Result != ButtonResult.OK) return;
                string grpName = SelectedGroup.GroupName;
                string err;
                var task = await Task.Run(() =>
                {
                    string e2;
                    bool ok2 = MPS.BusinessCore.VariableTableService.DeleteGroup(grpName, out e2);
                    return new { ok = ok2, err = e2 };
                });
                err = task.err;
                if (task.ok)
                {
                    SelectedGroup = null;
                    LoadGroups();
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_GroupDeleted"]);
                }
                else
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], err);
                }
            });
        }

        #region 导入导出

        /// <summary>
        /// 导入变量表（从 CSV 文件导入，写入当前 group 的变量表并重载）
        /// </summary>
        private void ImportTags()
        {
            if (SelectedGroup == null) return;
            var dlg = new OpenFileDialog
{
                Filter = LanguageManager.Instance["File_CsvFilter"],
                Title = LanguageManager.Instance["Plc_ImportTagTitle"]
            };
            if (dlg.ShowDialog() == true)
            {
                // 覆盖确认
                var cmsg = new DialogParameters
                {
                    { "title", LanguageManager.Instance["Common_ImportConfirm"] },
                    { "message", LanguageManager.Instance.L("Plc_ImportOverwriteConfirm", SelectedGroup.GroupName) }
                };
                _dialogService.ShowDialog("ConfirmDialog", cmsg, async cresult =>
                {
                    if (cresult.Result != ButtonResult.OK) return;
                    string grpName = SelectedGroup.GroupName;
                    var result = await Task.Run(() =>
                    {
                        var lines = File.ReadAllLines(dlg.FileName, Encoding.UTF8).Skip(1)
                            .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
                        var defs = new List<TagDefinition>();
                        int skipped = 0;
                        foreach (var line in lines)
                        {
                            var cols = SplitCsvLine(line);
                            if (cols.Count < 8) continue;

                            if (!Enum.TryParse(cols[3].Trim().ToUpper(), out MPS.Tool.DataType dt))
                            {
                                skipped++;
                                continue;
                            }
                            if (!int.TryParse(cols[4].Trim(), out int dbnr) ||
                                !int.TryParse(cols[5].Trim(), out int addr) ||
                                !int.TryParse(cols[6].Trim(), out int len) ||
                                !byte.TryParse(cols[7].Trim(), out byte bit))
                            {
                                skipped++;
                                continue;
                            }

                            defs.Add(new TagDefinition
                            {
                                GroupName = grpName,
                                TagName = cols[0].Trim(),
                                Protocol = "SIEMENSS7",
                                IP = cols[2].Trim(),
                                DataType = dt.ToString(),
                                DbNumber = dbnr,
                                StartAddress = addr,
                                Length = len,
                                Bit = bit,
                                Remark = cols.Count > 8 ? cols[8].Trim() : null
                            });
                        }
                        return new { defs, skipped };
                    });

                    if (result.defs.Count > 0)
                    {
                        bool ok = await Task.Run(() => VariableTableService.ReplaceAll(grpName, result.defs));
                        if (ok)
                        {
                            // 先重建再刷新，确保 VM 拿到重建后真正在轮询的 Group 实例
                            await Task.Run(() => MPS.Apps.AppManager.GetInstance().RebuildPlcCommunication());
                            RefreshSelectedGroupAfterChange();
                            LoadTags();
                            LoadMesTagConfigs();
                            int success = result.defs.Count - result.skipped;
                            _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                                LanguageManager.Instance.L("Plc_ImportResult", result.defs.Count, success, result.skipped));
                        }
                        else
                        {
                            _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["Plc_ImportFail"]);
                        }
                    }
                    else
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                            LanguageManager.Instance.L("Plc_ImportSkipAll", result.skipped));
                    }
                });
            }
        }

        /// <summary>
        /// 导出变量表到 CSV 文件
        /// </summary>
        private void ExportTags()
        {
            if (SelectedGroup == null || Tags == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = LanguageManager.Instance["File_CsvOnlyFilter"],
                FileName = SelectedGroup.GroupName + LanguageManager.Instance["Plc_ExportTagSuffix"],
                Title = LanguageManager.Instance["Plc_ExportTagTitle"],
                DefaultExt = ".csv",
                AddExtension = true
            };
            if (dlg.ShowDialog() == true)
            {
                WriteAllTagsToCsv(Tags, dlg.FileName);
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Common_ExportOk"]);
            }
        }

        /// <summary>
        /// 同步 tag 变量表到 MES表（将变量表新增的 tag 同步到当前 PN 的 MesTagConfig）
        /// </summary>
private async void SaveMesConfigs()
        {
            var configs = MesTagConfigs;
            if (configs == null || configs.Count == 0) return;

            bool success = await Task.Run(() =>
            {
                var db = DbContext.GetConfigDb();
                foreach (var cfg in configs)
                {
                    try
                    {
                        db.Updateable(cfg).ExecuteCommand();
                    }
                    catch
                    {
                        return false;
                    }
                }
                return true;
            });

            if (success)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_MesSaveOk"]);
                IsEditMode = false;
            }
            else
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["Plc_MesSaveFail"]);
            }
        }

        /// <summary>
        /// 导入 MES 表（覆盖当前 PN 的 MesTagConfig）
        /// </summary>
        private async void ImportMesConfigs()
        {
            if (SelectedGroup == null || string.IsNullOrEmpty(SelectedPn)) return;
            var dlg = new OpenFileDialog
            {
                Filter = LanguageManager.Instance["File_CsvFilter"],
                Title = LanguageManager.Instance["Plc_ImportMesTitle"]
            };
            if (dlg.ShowDialog() != true) return;

            string grpName = SelectedGroup.GroupName;
            string pn = SelectedPn;

            try
            {
                // 后台执行文件解析 + 数据库删除/插入，避免阻塞 UI
                var result = await Task.Run(() =>
                {
                    var lines = File.ReadAllLines(dlg.FileName, Encoding.UTF8).Skip(1)
                        .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();

                    // 当前变量表（TagDefinition）中有效的 TagName 集合，用于匹配
                    var validTagNames = new System.Collections.Generic.HashSet<string>(
                        MPS.BusinessCore.VariableTableService.GetDefinitions(grpName)
                            .Select(d => d.TagName)
                            .Where(n => !string.IsNullOrWhiteSpace(n)),
                        StringComparer.OrdinalIgnoreCase);

                    int matched = 0, skippedNotExist = 0;

                    // 先清空当前 PN + 变量表的旧 MES 配置（覆盖导入）
                    DbContext.GetConfigDb().Deleteable<MesTagConfig>()
                        .Where(x => x.Pn == pn && x.GroupName == grpName)
                        .ExecuteCommand();

                    foreach (var line in lines)
                    {
                        var cols = SplitCsvLine(line);
                        if (cols.Count < 2) continue;
                        string tagName = cols[0].Trim();

                        // 匹配变量表：该 TagName 必须存在于当前变量表(TagDefinition)，不存在则不导入
                        if (!validTagNames.Contains(tagName))
                        {
                            skippedNotExist++;
                            continue;
                        }

                        var cfg = new MesTagConfig
                        {
                            Pn = pn,
                            GroupName = grpName,
                            TagName = tagName,
                            MesName = cols[1]?.Trim(),
                            CreatedTime = DateTime.Now
                        };
                        if (cols.Count > 2) { int.TryParse(cols[2].Trim(), out int v); cfg.MesDataType = v; }
                        if (cols.Count > 3) { double.TryParse(cols[3].Trim(), out double l); cfg.LowerLimit = l; }
                        if (cols.Count > 4) { double.TryParse(cols[4].Trim(), out double u); cfg.UpperLimit = u; }
                        if (cols.Count > 5) { bool.TryParse(cols[5].Trim(), out bool c); cfg.IsChecked = c; }
                        if (cols.Count > 6) { bool.TryParse(cols[6].Trim(), out bool up); cfg.IsUpload = up; }
                        if (cols.Count > 7) cfg.DataGroup = cols[7]?.Trim();
                        DbContext.GetConfigDb().Insertable(cfg).ExecuteCommand();
                        matched++;
                    }

                    return new { matched, skippedNotExist };
                });

                LoadMesTagConfigs();
                if (result.skippedNotExist > 0)
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Warning"], LanguageManager.Instance.L("Plc_MesImportSkip", result.matched, result.skippedNotExist));
                }
                else
                {
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance.L("Plc_MesImportOk", result.matched));
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("Plc_ImportFailEx", ex.Message));
            }
        }

        /// <summary>
        /// 导出当前 PN 的 MES 表到 CSV
        /// </summary>
        private void ExportMesConfigs()
        {
            if (MesTagConfigs == null || MesTagConfigs.Count == 0 || SelectedGroup == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = LanguageManager.Instance["File_CsvOnlyFilter"],
                FileName = $"{SelectedPn}_{SelectedGroup.GroupName}_MES.csv",
                Title = LanguageManager.Instance["Plc_ExportMesTitle"],
                DefaultExt = ".csv",
                AddExtension = true
            };
            if (dlg.ShowDialog() == true)
            {
                var sb = new StringBuilder();
                // 表头：变量详情列（界面展示的）+ MES 字段
                sb.AppendLine("TagName,IP地址,DB地址,地址,类型,MES参数名称,MES参数类型,本地校验下限,本地校验上限,是否本地校验,是否上传MES,数据组");
                foreach (var c in MesTagConfigs)
                {
                    Tag tag = SelectedGroup.GetTag(c.TagName);
                    string ip = tag?.Connection?.IP ?? "";
                    string db = tag?.Dbnr.ToString() ?? "";
                    string addr = tag?.StartAddress.ToString() ?? "";
                    string type = tag?.DataType.ToString() ?? "";

                    sb.AppendLine($"{c.TagName},{Escape(ip)},{Escape(db)},{Escape(addr)},{Escape(type)},{Escape(c.MesName)},{MesDataTypeText(c.MesDataType)},{c.LowerLimit},{c.UpperLimit},{c.IsChecked},{c.IsUpload},{Escape(c.DataGroup)}");
                }
                File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Common_ExportOk"]);
            }
        }

        private static string Escape(string val)
        {
            if (string.IsNullOrEmpty(val)) return "";
            return val.Contains(",") ? "\"" + val.Replace("\"", "\"\"") + "\"" : val;
        }

        /// <summary>将 MES 参数类型的 int 值转为可读枚举文本（兼容 'NUMBER','STRING','DTL','BIT' 等）。</summary>
        private static string MesDataTypeText(int mesDataType)
        {
            try
            {
                return ((ParameterDataType)mesDataType).ToString();
            }
            catch
            {
                return mesDataType.ToString();
            }
        }

        /// <summary>
        /// MES 批量设值：对选中行（无选中则全部行）统一设置某字段。
        /// 需在批量编辑状态下使用。
        /// </summary>
        private void BatchSetMes()
        {
            if (MesTagConfigs == null || MesTagConfigs.Count == 0) return;

            List<MesTagConfig> targets = SelectedMesConfigs.Count > 0
                ? new List<MesTagConfig>(SelectedMesConfigs)
                : new List<MesTagConfig>(MesTagConfigs);

            var parameters = new DialogParameters { { "targets", targets } };
            _dialogService.ShowDialog("BatchSetMesDialog", parameters, async result =>
            {
                if (result.Result != ButtonResult.OK) return;

                // 写回数据库（List<MesTagConfig> 作为参数传递的是同一批对象引用，
                // 对话框内已原地修改其字段值）
                bool saved = await Task.Run(() =>
                {
                    var db = DbContext.GetConfigDb();
                    foreach (var t in targets)
                    {
                        try { db.Updateable(t).ExecuteCommand(); }
                        catch { return false; }
                    }
                    return true;
                });

                // 重建集合触发 DataGrid 刷新（MesTagConfig 未实现 INotifyPropertyChanged）
                var refreshed = new ObservableCollection<MesTagConfig>(MesTagConfigs);
                MesTagConfigs = null;
                MesTagConfigs = refreshed;
                SelectedMesConfigs.Clear();

                if (saved)
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["Plc_MesSaveOk"]);
                else
                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["Plc_MesSaveFail"]);
            });
        }

        #endregion

        #region CSV文件操作

        private void EnsureConfigPath()
        {
            if (!Directory.Exists(configPath))
            {
                Directory.CreateDirectory(configPath);
            }
        }

        private readonly string[] _headerColumns = new[]
        {
        "TagName","Protocol","IP","DataType","DbNumber","StartAddress","Length","Bit","Remark"
        };

        private void EnsureCsvFileWithHeader(string path)
        {
            EnsureConfigPath();
            if (!File.Exists(path))
            {
                File.WriteAllLines(path, new[] { string.Join(",", _headerColumns) }, Encoding.UTF8);
            }
            else
            {
                var fi = new FileInfo(path);
                if (fi.Length == 0)
                {
                    File.WriteAllLines(path, new[] { string.Join(",", _headerColumns) }, Encoding.UTF8);
                }
            }
        }

        private string EscapeCsv(string s)
        {
            if (s == null) return "";
            if (s.Contains("\""))
                s = s.Replace("\"", "\"\"");
            if (s.Contains(",") || s.Contains("\"") || s.Contains("\n") || s.Contains("\r"))
                return $"\"{s}\"";
            return s;
        }

        private string SerializeTagToCsvLine(Tag item)
        {
            var parts = new List<string>
            {
                EscapeCsv(item.TagName),
                EscapeCsv("SIEMENSS7"),
                EscapeCsv(item.Connection?.IP ?? ""),
                EscapeCsv(item.DataType.ToString()),
                EscapeCsv(item.Dbnr.ToString()),
                EscapeCsv(item.StartAddress.ToString()),
                EscapeCsv(item.DataLength.ToString()),
                EscapeCsv(item.DataBit.ToString()),
                EscapeCsv(item.Remark)
            };
            return string.Join(",", parts);
        }

        // 支持双引号内含逗号的 CSV 分割
        private List<string> SplitCsvLine(string line)
        {
            var matches = System.Text.RegularExpressions.Regex.Matches(line,
                "(?:^|,)(?:\"(?<val>(?:[^\"]|\"\")*)\"|(?<val>[^,]*))",
                 System.Text.RegularExpressions.RegexOptions.Compiled);
            var result = new List<string>(matches.Count);
            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                var val = m.Groups["val"].Value;
                if (val != null && val.Contains("\"\""))
                    val = val.Replace("\"\"", "\"");
                result.Add(val);
            }
            return result;
        }

        private void WriteAllTagsToCsv(IEnumerable<Tag> tags, string path)
        {
            try
            {
                EnsureCsvFileWithHeader(path);
                var lines = new List<string> { string.Join(",", _headerColumns) };
                foreach (var t in tags)
                {
                    lines.Add(SerializeTagToCsvLine(t));
                }
                File.WriteAllLines(path, lines, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WriteAllTagsToCsv failed: {ex}");
            }
        }

        #endregion
    }
}
