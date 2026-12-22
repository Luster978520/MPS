using Prism.Commands;
using Prism.Events;
using Prism.Regions;
using Prism.Services.Dialogs;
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
    /// 物料信息管理页。
    ///
    /// 界面结构：左侧按「物料 PN」两级分组（PN 为父节点，批次为子节点），
    /// 右侧表格显示当前 PN 下的物料批次；双击行弹出编辑对话框。
    ///
    /// 数据存本地配置库 LocalConfig 的 MaterialInfo 表，不区分数据库类型。
    /// </summary>
    public class MaterialInfoViewModel : PermissionAwareViewModelBase
    {
        private readonly IDialogService _dialogService;

        public MaterialInfoViewModel(IEventAggregator eventAggregator, IDialogService dialogService)
            : base(eventAggregator)
        {
            _dialogService = dialogService;

            AddMaterialCommand = new DelegateCommand(AddMaterial);
            DeleteMaterialCommand = new DelegateCommand(DeleteMaterial);
            EditMaterialCommand = new DelegateCommand<MaterialInfo>(EditMaterial);
            RefreshCommand = new DelegateCommand(() => _ = LoadAsync());

            _ = LoadAsync();
        }

        #region 权限
        public bool CanAdd => HasPermission(PermissionKeys.MaterialAdd);
        public bool CanDelete => HasPermission(PermissionKeys.MaterialDelete);
        public bool CanEdit => HasPermission(PermissionKeys.MaterialEdit);

        protected override void OnUserLoggedIn(UserInfo user)
        {
            _ = LoadAsync();
        }
        #endregion

        #region 左侧 PN 树
        private ObservableCollection<MaterialPnNode> _pnNodes = new ObservableCollection<MaterialPnNode>();

        /// <summary>左侧树：每个物料 PN 为父节点，其下挂该 PN 的所有批次。</summary>
        public ObservableCollection<MaterialPnNode> PnNodes
        {
            get => _pnNodes;
            set => SetProperty(ref _pnNodes, value);
        }

        /// <summary>选中 PN 变化时刷新右侧表格。</summary>
        public void OnPnSelected(MaterialPnNode node)
        {
            if (node == null) return;
            SelectedPn = node.Pn;
            LoadMaterials();
        }
        #endregion

        #region 右侧列表
        private ObservableCollection<MaterialInfo> _materials = new ObservableCollection<MaterialInfo>();
        public ObservableCollection<MaterialInfo> Materials
        {
            get => _materials;
            set => SetProperty(ref _materials, value);
        }

        private MaterialInfo _selectedMaterial;
        public MaterialInfo SelectedMaterial
        {
            get => _selectedMaterial;
            set => SetProperty(ref _selectedMaterial, value);
        }

        private string _selectedPn;
        /// <summary>当前选中的物料 PN。为空表示未选（表格为空）。</summary>
        public string SelectedPn
        {
            get => _selectedPn;
            set => SetProperty(ref _selectedPn, value);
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
        public DelegateCommand AddMaterialCommand { get; }
        public DelegateCommand DeleteMaterialCommand { get; }
        public DelegateCommand<MaterialInfo> EditMaterialCommand { get; }
        public DelegateCommand RefreshCommand { get; }
        #endregion

        #region 数据读取
        private async Task LoadAsync()
        {
            await Task.Run(() =>
            {
                try { LoadPnTree(); }
                catch (Exception ex) { ReportError("Material_LoadFailed", ex); }
            });
            LoadMaterials();
        }

        /// <summary>按 MaterialPN 分组构建左侧树（保持当前选中 PN 的展开状态）。</summary>
        private void LoadPnTree()
        {
            var nodes = new ObservableCollection<MaterialPnNode>();
            string keepPn = SelectedPn;

            try
            {
                var all = DbContext.GetConfigDb()
                    .Queryable<MaterialInfo>()
                    .OrderBy(m => m.MaterialPN)
                    .OrderBy(m => m.Id)
                    .ToList();

                foreach (var grp in all.GroupBy(m => m.MaterialPN ?? ""))
                {
                    nodes.Add(new MaterialPnNode(grp.Key));
                }
            }
            catch (Exception ex)
            {
                ReportError("Material_LoadFailed", ex);
            }

            PnNodes = nodes;

            // 尽量保持原选中项；原 PN 已不存在时选第一个
            var target = nodes.FirstOrDefault(n => string.Equals(n.Pn, keepPn, StringComparison.Ordinal))
                         ?? nodes.FirstOrDefault();
            if (target != null)
            {
                SelectedPn = target.Pn;
            }
            else
            {
                SelectedPn = null;
            }
        }

        /// <summary>按当前选中 PN 读取右侧表格。</summary>
        private void LoadMaterials()
        {
            var list = new ObservableCollection<MaterialInfo>();
            try
            {
                if (!string.IsNullOrEmpty(SelectedPn))
                {
                    var rows = DbContext.GetConfigDb()
                        .Queryable<MaterialInfo>()
                        .Where(m => m.MaterialPN == SelectedPn)
                        .OrderBy(m => m.Id)
                        .ToList();
                    foreach (var r in rows) list.Add(r);
                }
            }
            catch (Exception ex)
            {
                ReportError("Material_LoadFailed", ex);
            }

            Materials = list;
            SelectedMaterial = null;
        }
        #endregion

        #region 增删改
        private void AddMaterial()
        {
            if (!CanAdd) return;

            var p = new DialogParameters
            {
                { "mode", "add" },
                { "pn", SelectedPn }
            };

            _dialogService.ShowDialog("AddMaterialInfoDialog", p, result =>
            {
                if (result.Result != ButtonResult.OK) return;
                var created = result.Parameters.GetValue<MaterialInfo>("material");
                if (created == null) return;

                try
                {
                    DbContext.GetConfigDb().Insertable(created).ExecuteReturnIdentity();
                    // 新增后定位到该 PN
                    SelectedPn = created.MaterialPN;
                    RefreshTreeAndTable(created.MaterialPN);
                    SetStatus(LanguageManager.Instance["Material_AddOk"], true);
                }
                catch (Exception ex) { ReportError("Material_SaveFailed", ex); }
            });
        }

        /// <summary>双击行（或编辑命令）后弹出的编辑对话框。</summary>
        private void EditMaterial(MaterialInfo material)
        {
            if (!CanEdit || material == null) return;

            var p = new DialogParameters
            {
                { "mode", "edit" },
                { "material", material }
            };

            _dialogService.ShowDialog("AddMaterialInfoDialog", p, result =>
            {
                if (result.Result != ButtonResult.OK) return;
                var updated = result.Parameters.GetValue<MaterialInfo>("material");
                if (updated == null) return;

                try
                {
                    DbContext.GetConfigDb().Updateable(updated).ExecuteCommand();
                    RefreshTreeAndTable(updated.MaterialPN);
                    SetStatus(LanguageManager.Instance["Material_SaveOk"], true);
                    OperationService.OperationRecord(MPS.Tool.Operation.Update,
                        LanguageManager.Instance["Op_LogMaterialSave"] + ": " + updated.MaterialPN);
                }
                catch (Exception ex) { ReportError("Material_SaveFailed", ex); }
            });
        }

        private void DeleteMaterial()
        {
            if (!CanDelete) return;
            if (SelectedMaterial == null)
            {
                SetStatus(LanguageManager.Instance["Material_SelectFirst"], false);
                return;
            }

            var confirm = LanguageManager.Instance.L("Material_ConfirmDelete",
                SelectedMaterial.MaterialPN ?? "", SelectedMaterial.MaterialBatch ?? "");
            _dialogService.ShowDialog("ConfirmDialog",
                new DialogParameters
                {
                    { "title", LanguageManager.Instance["Material_ConfirmDeleteTitle"] },
                    { "message", confirm }
                },
                result =>
                {
                    if (result.Result != ButtonResult.OK) return;
                    try
                    {
                        DbContext.GetConfigDb().Deleteable<MaterialInfo>()
                            .Where(m => m.Id == SelectedMaterial.Id).ExecuteCommand();
                        RefreshTreeAndTable(SelectedPn);
                        SetStatus(LanguageManager.Instance["Material_DeleteOk"], true);
                    }
                    catch (Exception ex) { ReportError("Material_DeleteFailed", ex); }
                });
        }

        /// <summary>重建树与表格，并尽量把选中项落在 <paramref name="preferPn"/> 上。</summary>
        private void RefreshTreeAndTable(string preferPn)
        {
            if (!string.IsNullOrEmpty(preferPn)) SelectedPn = preferPn;
            LoadPnTree();
            LoadMaterials();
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

        private void ReportError(string langKey, Exception ex)
        {
            SetStatus(LanguageManager.Instance.L(langKey, ex.Message), false);
            try { DbContext.ErrorK("", langKey, 9999, "Material", ex.Message); } catch { }
        }
        #endregion
    }

    /// <summary>
    /// 左侧列表的物料 PN 节点（单层，不再挂批次子节点；批次在右侧表格查看）。
    /// </summary>
    public class MaterialPnNode : Prism.Mvvm.BindableBase
    {
        public MaterialPnNode(string pn)
        {
            Pn = string.IsNullOrWhiteSpace(pn) ? "" : pn;
        }

        /// <summary>物料 PN（为空时显示「未填PN」）。</summary>
        public string Pn { get; }

        /// <summary>节点显示名：PN 原样显示（为空时显示「未填PN」）。</summary>
        public string DisplayName => string.IsNullOrEmpty(Pn)
            ? LanguageManager.Instance.L("Material_NoPn", 0)
            : LanguageManager.Instance.L("Material_PnNode", Pn);
    }
}
