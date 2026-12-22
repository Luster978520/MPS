using Prism.Commands;
using Prism.Mvvm;
using Prism.Services;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Services;
using MPS.Common.AuthService.Model;
using MPS.Common;


using SqlSugar;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;

namespace MPS.Apps.ViewModels
{
    public class RoleManagerViewModel : PermissionAwareViewModelBase
    {
    
        private readonly IDialogService _dialogService;
        private ObservableCollection<Role> _roles;
        private ObservableCollection<RoleManage> _managedRoles;
        private Role _selectedRole;
        private RoleManage _selectedManagedRole;
        private readonly MPS.Common.AuthService.Services.AuthService _authService;

        public ObservableCollection<Role> Roles
        {
            get => _roles;
            set => SetProperty(ref _roles, value);
        }

        public ObservableCollection<RoleManage> ManagedRoles
        {
            get => _managedRoles;
            set => SetProperty(ref _managedRoles, value);
        }

        public Role SelectedRole
        {
            get => _selectedRole;
            set
            {
                if (SetProperty(ref _selectedRole, value))
                {
                    LoadManagedRoles();
                    AddRoleManageCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public RoleManage SelectedManagedRole
        {
            get => _selectedManagedRole;
            set => SetProperty(ref _selectedManagedRole, value);
        }

        public DelegateCommand AddRoleManageCommand { get; }
        public DelegateCommand DeleteRoleManageCommand { get; }

        public bool CanManageRole => HasPermission(MPS.Common.AuthService.PermissionKeys.ManageRole);

        public RoleManagerViewModel(IDialogService dialogService, MPS.Common.AuthService.Services.AuthService authService, Prism.Events.IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            _dialogService = dialogService;
            Roles = new ObservableCollection<Role>();
            ManagedRoles = new ObservableCollection<RoleManage>();
            _authService = authService;

            AddRoleManageCommand = new DelegateCommand(ShowAddRoleManagerDialog, CanShowAddRoleManagerDialog);
            DeleteRoleManageCommand = new DelegateCommand(DeleteRoleManage, CanDeleteRoleManage)
                .ObservesProperty(() => SelectedManagedRole);

            LoadRoles();
        }

        private bool CanShowAddRoleManagerDialog()
        {
            return SelectedRole != null;
        }

        private void ShowAddRoleManagerDialog()
        {
            var parameters = new DialogParameters
            {
                { "currentRole", SelectedRole },
                { "allRoles", Roles.ToList() },
                { "managedRoleIds", ManagedRoles.Select(m => m.ManagedRoleId).ToList() }
            };

            _dialogService.ShowDialog("AddRoleManagerDialog", parameters, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var selectedRoleIds = result.Parameters.GetValue<List<int>>("selectedRoleIds");
                    UpdateRoleManages(selectedRoleIds);
                }
                LoadRoles();
            });
        }

        private void UpdateRoleManages(List<int> selectedRoleIds)
        {
            var rolesToRemove = ManagedRoles
                .Where(m => !selectedRoleIds.Contains(m.ManagedRoleId))
                .ToList();

            foreach (var roleManage in rolesToRemove)
            {
                ManagedRoles.Remove(roleManage);
                DbContext.GetConfigDb().Deleteable<RoleManage>().Where(x => x.ManagerRoleId == SelectedRole.Id && x.ManagedRoleId == roleManage.ManagedRoleId).ExecuteCommand();
                OperationService.OperationRecord(MPS.Tool.Operation.Delete, LanguageManager.Instance.L("Op_DelRoleRel", Newtonsoft.Json.JsonConvert.SerializeObject(roleManage)));
            }


            var existingRoleIds = ManagedRoles.Select(m => m.ManagedRoleId);
            var newRoleIds = selectedRoleIds.Except(existingRoleIds);

            foreach (var roleId in newRoleIds)
            {
                var managedRole = Roles.First(r => r.Id == roleId);
                var roleManage = new RoleManage
                {
                    ManagerRoleId = SelectedRole.Id,
                    ManagedRoleId = roleId,
                    ManagerRole = managedRole,
                    CreatedTime = DateTime.Now
                };
                DbContext.GetConfigDb().Insertable<RoleManage>(roleManage).ExecuteCommand();
                OperationService.OperationRecord(MPS.Tool.Operation.Add, LanguageManager.Instance.L("Op_AddRoleRel", SelectedRole.RoleName, managedRole.RoleName));
                ManagedRoles.Add(roleManage);
            }
            LoadManagedRoles();
        }

        private void LoadRoles()
        {
            var roleitems = _authService.GetAllRoles();
            Roles.Clear();
            foreach (var item in roleitems)
            {
                Roles.Add(item);

            }
        }

        private void LoadManagedRoles()
        {
            if (SelectedRole == null)
            {
                ManagedRoles.Clear();
                return;
            }

            // TODO: 根据选中的角色加载其管理的角色列表
            ManagedRoles.Clear();

            // 加载数据...
            var managedItems = DbContext.GetConfigDb().Queryable<RoleManage>().
               Where(x => x.ManagerRoleId == SelectedRole.Id).ToList();

            foreach (var item in managedItems)
            {
                item.ManagedRole = DbContext.GetConfigDb().Queryable<Role>().Where(x => x.Id == item.ManagedRoleId).First();
                ManagedRoles.Add(item);
            }

        }

        private void DeleteRoleManage()
        {
            if (SelectedManagedRole == null) return;

            var parameters = new DialogParameters
            {
                { "title", LanguageManager.Instance["Common_DelConfirm"] },
                { "message", LanguageManager.Instance.L("RoleMgr_DelRelConfirm", SelectedRole.RoleName, SelectedManagedRole.ManagedRole.RoleName) }
            };

            _dialogService.ShowDialog("ConfirmDialog", parameters, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    DbContext.GetConfigDb().Deleteable<RoleManage>()
                        .Where(x => x.ManagerRoleId == SelectedRole.Id && x.ManagedRoleId == SelectedManagedRole.ManagedRoleId)
                        .ExecuteCommand();
                    ManagedRoles.Remove(SelectedManagedRole);
                    OperationService.OperationRecord(MPS.Tool.Operation.Delete, LanguageManager.Instance.L("Op_DelRoleRel2", SelectedRole.RoleName, SelectedManagedRole.ManagedRole?.RoleName));
                    LoadManagedRoles();
                }
            });
        }

        private bool CanDeleteRoleManage()
        {
            return SelectedManagedRole != null;
        }
    }
}
