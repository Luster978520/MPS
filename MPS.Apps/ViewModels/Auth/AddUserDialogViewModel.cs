using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Model;

using MPS.Common;


namespace MPS.Apps.ViewModels
{
    public class AddUserDialogViewModel : BindableBase, IDialogAware
    {
        private readonly MPS.Common.AuthService.Services.AuthService _authService;
        private string _userName;
        private string _employeeId;
        private ObservableCollection<Role> _roles;
        private Role _selectedRole;
        private readonly IEventAggregator _eventAggregator;
        private SubscriptionToken _closeToken;
        public void Dispose()
        {
            // 取消订阅
            if (_closeToken != null)
            {
                _eventAggregator.GetEvent<CloseAllDialogsEvent>().Unsubscribe(_closeToken);
                _closeToken = null;
            }
        }

        public string UserName
        {
            get => _userName;
            set => SetProperty(ref _userName, value);
        }

        public string EmployeeId
        {
            get => _employeeId;
            set => SetProperty(ref _employeeId, value);
        }

        public ObservableCollection<Role> Roles
        {
            get => _roles;
            set => SetProperty(ref _roles, value);
        }

        public Role SelectedRole
        {
            get => _selectedRole;
            set => SetProperty(ref _selectedRole, value);
        }

        public string Title => LanguageManager.Instance["User_AddTitle"];

        public event Action<IDialogResult> RequestClose;

        public DelegateCommand<PasswordBox> SaveCommand { get; }
        public DelegateCommand CancelCommand { get; }

        public AddUserDialogViewModel(MPS.Common.AuthService.Services.AuthService authService,IEventAggregator eventAggregator)   
        {
            _eventAggregator = eventAggregator;
            _closeToken = _eventAggregator.GetEvent<CloseAllDialogsEvent>().Subscribe(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));
         
            _authService = authService;
            SaveCommand = new DelegateCommand<PasswordBox>(Save);
            CancelCommand = new DelegateCommand(() => RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel)));

            LoadRoles();
        }

        private void LoadRoles()
        {
            //var roleList = _authService.GetAllRoles();
            //Roles = new ObservableCollection<Role>(roleList);
            var appManager = AppManager.GetInstance();
            var currentUser = appManager.UserInfo;
            if (currentUser == null)
            {
                Roles = new ObservableCollection<Role>();
                return;
            }
            if (currentUser.Name == "Firstadmin")
            {
                Roles = new ObservableCollection<Role>(_authService.GetAllRoles());
                return;
            }

            // 获取当前用户的角色
            var currentRole = DbContext.GetInstance()
                .Queryable<Role>()
                .Where(r => r.RoleName == currentUser.RoleName)
                .First();

            if (currentRole == null)
            {
                Roles = new ObservableCollection<Role>();
                return;
            }

            // 获取被管理的角色ID列表（包括自己）
            var managedRoleIds = DbContext.GetInstance()
                .Queryable<RoleManage>()
                .Where(rm => rm.ManagerRoleId == currentRole.Id)
                .Select(rm => rm.ManagedRoleId)
                .ToList();

            // 加上自己的角色ID
            managedRoleIds.Add(currentRole.Id);

            // 只加载被管理的角色
            var roles = DbContext.GetInstance()
                .Queryable<Role>()
                .Where(r => managedRoleIds.Contains(r.Id))
                .ToList();

            Roles = new ObservableCollection<Role>(roles);
           

        }

        private void Save(PasswordBox passwordBox)
        {
            if (string.IsNullOrWhiteSpace(UserName) ||
                string.IsNullOrWhiteSpace(EmployeeId) ||
                string.IsNullOrWhiteSpace(passwordBox?.Password))
            {
                // TODO: 显示错误提示
                return;
            }
            if (SelectedRole == null)
            {
                return;
            }

            // 禁止新增密码相同的用户（以加密后的密码哈希判重）
            string newHash = DbContext.HashPassword(passwordBox.Password, "MPS");
            bool pwdExists = DbContext.GetInstance()
                .Queryable<User>()
                .Any(u => u.PasswordHash == newHash);
            if (pwdExists)
            {
                System.Windows.MessageBox.Show(
                    LanguageManager.Instance["User_PwdDuplicate"],
                    LanguageManager.Instance["User_AddTitle"],
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            var user = new User
            {
                UserName = UserName,
                EmployeeId = EmployeeId,
                Salt = "MPS",
                PasswordHash = newHash,
                CreatedTime = DateTime.Now,
                RoleName = SelectedRole.RoleName,
                IsActive = true
            };

            var parameters = new DialogParameters
            {
                { "user", user },
                { "roleId", SelectedRole?.Id }
            };

            RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed()
        {
            Dispose();
        }

        public void OnDialogOpened(IDialogParameters parameters)
        {
        }
    }
}
