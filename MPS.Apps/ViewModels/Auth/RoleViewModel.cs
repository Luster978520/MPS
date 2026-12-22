using Newtonsoft.Json;
using Prism.Commands;
using Prism.Mvvm;
using Prism.Navigation;
using Prism.Regions;
using Prism.Events;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Services;
using MPS.Common.AuthService.Model;
using MPS.Common;


using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;

namespace MPS.Apps.ViewModels
{
    public class RoleViewModel : PermissionAwareViewModelBase
    {
        private readonly IDialogService _dialogService;
        private Role _selectedRole;
        private ObservableCollection<Menu> _menus;
        private ObservableCollection<Role> _roles;
        private readonly AuthService _authService;

        public Role SelectedRole
        {
            get => _selectedRole;
            set
            {
                if (SetProperty(ref _selectedRole, value))
                {
                    LoadRoleMenus();
                }
            }
        }
        public ObservableCollection<Role> Roles
        {
            get => _roles;
            set => SetProperty(ref _roles, value);

        }

        public ObservableCollection<Menu> Menus
        {
            get => _menus;
            set => SetProperty(ref _menus, value);
        }

        public ICommand AddRoleCommand { get; private set; }
        public DelegateCommand<Role> DeleteRoleCommand { get; private set; }
        public DelegateCommand<Role> EditMenusCommand { get; private set; }

        public bool CanEditMenus => HasPermission(MPS.Common.AuthService.PermissionKeys.EditMenus);
        public bool CanAddRole => HasPermission(MPS.Common.AuthService.PermissionKeys.AddRole);
        public bool CanDeleteRole => HasPermission(MPS.Common.AuthService.PermissionKeys.DeleteRole);

        public RoleViewModel(IDialogService dialogService, AuthService authService, IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            _dialogService = dialogService;
            _authService = authService;

            Roles = new ObservableCollection<Role>();
            Menus = new ObservableCollection<Menu>();

            LoadRoles();

            // 初始化命令
            AddRoleCommand = new DelegateCommand(ShowAddRoleDialog);
            DeleteRoleCommand = new DelegateCommand<Role>(DeleteRole, CanHandleDeleteRole)
                .ObservesProperty(() => SelectedRole);
            EditMenusCommand = new DelegateCommand<Role>(EditMenus, CanHandleEditMenus)
                .ObservesProperty(() => SelectedRole);
        }

        private void EditMenus(Role role)
        {
            if (role == null) return;

            var allMenus = _authService.GetAllMenus();
            var currentRoleMenus = _authService.GetRoleMenus(role.Id).ToList();
            var selectedMenuIds = currentRoleMenus.Select(x => x.Id).ToList();
            //var selectedMenuIds = new List<int>();
            var parameters = new DialogParameters
            {
                { "allMenus", allMenus },
                { "selectedMenuIds", selectedMenuIds }
            };

            _dialogService.ShowDialog("MenuSelectionDialog", parameters, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var newSelectedMenuIds = result.Parameters.GetValue<List<int>>("selectedMenuIds");

                    // 强制保留：Admin 角色的"编辑管理菜单"权限不可被移除
                    int? adminProtectedMenuId = null;
                    if (SelectedRole != null &&
                        string.Equals(SelectedRole.RoleName, "Admin", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            int foundMenuId = DbContext.GetConfigDb()
                                .Queryable<Menu>()
                                .Where(m => m.ElementName == "编辑管理菜单" || m.SubPage == "编辑管理菜单")
                                .Select(m => m.Id)
                                .ToList()
                                .FirstOrDefault();
                            adminProtectedMenuId = foundMenuId > 0 ? foundMenuId : (int?)null;
                        }
                        catch { adminProtectedMenuId = null; }
                    }

                    // 删除已移除的菜单
                    var menuIdsToRemove = selectedMenuIds.Except(newSelectedMenuIds);
                    foreach (var menuId in menuIdsToRemove)
                    {
                        if (adminProtectedMenuId.HasValue && menuId == adminProtectedMenuId.Value)
                            continue; // admin 的编辑管理菜单硬性保留
                        //_authService.RemoveRoleMenu(role.Id, menuId);
                        DbContext.GetConfigDb().Deleteable<RoleMenu>().Where(x => x.RoleId == SelectedRole.Id && x.MenuId == menuId).ExecuteCommand();
                        OperationService.OperationRecord(MPS.Tool.Operation.Delete, LanguageManager.Instance.L("Op_DelPerm", SelectedRole.Id, menuId));
                    }

                    // 添加新选择的菜单
                    var menuIdsToAdd = newSelectedMenuIds.Except(selectedMenuIds);
                    foreach (var menuId in menuIdsToAdd)
                    {
                        RoleMenu rolemenu = new RoleMenu()
                        {
                            RoleId = role.Id,
                            MenuId = menuId
                        };
                        var item = DbContext.GetConfigDb().Queryable<RoleMenu>().Where(x => x.RoleId == rolemenu.RoleId && x.MenuId == rolemenu.MenuId).First();
                        if (item == null)
                        {
                            DbContext.GetConfigDb().Insertable<RoleMenu>(rolemenu).ExecuteCommand();
                            OperationService.OperationRecord(MPS.Tool.Operation.Add, LanguageManager.Instance.L("Op_AddPerm", rolemenu.RoleId, rolemenu.MenuId));
                        }
                    }

                    // 刷新菜单列表
                    // admin 的"编辑管理菜单"权限硬性保留：无论用户是否取消勾选，都确保数据库记录存在
                    if (adminProtectedMenuId.HasValue && SelectedRole != null)
                    {
                        var exists = DbContext.GetConfigDb().Queryable<RoleMenu>()
                            .Any(x => x.RoleId == SelectedRole.Id && x.MenuId == adminProtectedMenuId.Value);
                        if (!exists)
                        {
                            DbContext.GetConfigDb().Insertable(new RoleMenu
                            {
                                RoleId = SelectedRole.Id,
                                MenuId = adminProtectedMenuId.Value
                            }).ExecuteCommand();
                        }
                    }
                    LoadRoleMenus();
                }
            });
        }

        private bool CanHandleEditMenus(Role role)
        {
            return role != null;
        }

        private void LoadRoleMenus()
        {
            if (SelectedRole != null)
            {
                var roleMenus = _authService.GetRoleMenus(SelectedRole.Id);
                Menus.Clear();
                foreach (var item in roleMenus)
                {
                    Menus.Add(item);
                }
            }
            else
            {
                Menus.Clear();
            }
        }

        private void LoadRoles()
        {
            var roles = _authService.GetAllRoles();
            Roles = new ObservableCollection<Role>();
            foreach (var item in roles)
            {
                Roles.Add(item);
            }
        }

        private bool CanHandleDeleteRole(Role role)
        {
            return role != null;
        }

        private void DeleteRole(Role role)
        {
            if (role != null)
            {
                var parameters = new DialogParameters
                {
                    { "title", LanguageManager.Instance["Common_DelConfirm"] },
                    { "message", LanguageManager.Instance.L("Role_DelRoleConfirm", role.RoleName) }
                };

                _dialogService.ShowDialog("ConfirmDialog", parameters, result =>
                {
                    if (result.Result == ButtonResult.OK)
                    {
                        _authService.DeleteRole(role.Id);
                        Roles.Remove(role);
                        if (SelectedRole == role)
                        {
                            SelectedRole = null;
                        }
                        OperationService.OperationRecord(MPS.Tool.Operation.Delete, LanguageManager.Instance.L("Op_DelRole", role.Id, role.RoleName));
                    }
                });
            }
        }

        private void ShowAddRoleDialog()
        {
            _dialogService.ShowDialog("AddRoleView", null, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var role = result.Parameters.GetValue<Role>("role");
                    if (_authService.AddRole(role))
                    {
                        LoadRoles();
                    }
                }
            });
        }
    }
}
