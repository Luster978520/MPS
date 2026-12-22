using Prism.Commands;
using Prism.Events;
using Prism.Mvvm;
using Prism.Regions;
using Prism.Services.Dialogs;
using MPS.Common.AuthService.Model;
using MPS.Common;
using MPS.Common.AuthService.Services;
using SqlSugar;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using MPS.Common.AuthService;



namespace MPS.Apps.ViewModels
{
    public class UserViewModel : PermissionAwareViewModelBase
    {
        private readonly IDialogService _dialogService;
        private ObservableCollection<User> _users;
        private User _selectedUser;
        private readonly MPS.Common.AuthService.Services.AuthService _authService;

        public ObservableCollection<User> Users
        {
            get => _users;
            set => SetProperty(ref _users, value);
        }

        public User SelectedUser
        {
            get => _selectedUser;
            set => SetProperty(ref _selectedUser, value);
        }

        public ICommand AddUserCommand { get; }
        public DelegateCommand<User> DeleteUserCommand { get; }
        public DelegateCommand ExportUserCommand { get; }
        public DelegateCommand ImportUserCommand { get; }

        public bool CanAddUser => HasPermission(MPS.Common.AuthService.PermissionKeys.AddUser);
        public bool CanDeleteUser => HasPermission(MPS.Common.AuthService.PermissionKeys.DeleteUser);
        public bool CanExportUser => HasPermission(MPS.Common.AuthService.PermissionKeys.ExportUser);
        public bool CanImportUser => HasPermission(MPS.Common.AuthService.PermissionKeys.ImportUser);

        public UserViewModel(IDialogService dialogService, AuthService authService, IEventAggregator eventAggregator)
            : base(eventAggregator)
        {
            _dialogService = dialogService;
            _authService = authService;
            Users = new ObservableCollection<User>();
            AddUserCommand = new DelegateCommand(AddUser);
            DeleteUserCommand = new DelegateCommand<User>(DeleteUser, CanHandleDelete).ObservesProperty(() => SelectedUser);
            ExportUserCommand = new DelegateCommand(ExecuteExport);
            ImportUserCommand = new DelegateCommand(ExecuteImport);
        }

        public override void OnNavigatedTo(NavigationContext navigationContext)
        {
            base.OnNavigatedTo(navigationContext);
            LoadUsers();
        }
        private void ExecuteExport()
        {
            try
            {
                if (Users == null || Users.Count == 0) return;

                var saveFileDialog = new SaveFileDialog
                {
                    DefaultExt = ".txt",
                    Filter = LanguageManager.Instance["File_TxtExcelFilter"],
                    FileName = LanguageManager.Instance["User_ExportFileName"] + $"_{DateTime.Now:yyyyMMddHHmmssfff}"
                };

                if (saveFileDialog.ShowDialog() == true)
                {
                    var tempUserList = Users.Select(s => new { s.UserName, s.EmployeeId, PasswordHash = "********", s.RoleName, s.IsActive, s.CreatedTime }).ToList();

                    string ext = System.IO.Path.GetExtension(saveFileDialog.FileName)?.ToLower();

                    if (ext == ".txt")
                    {
                        // txt：UTF-8 制表符分隔（密码列以 * 占位）
                        var sb = new System.Text.StringBuilder();
                        sb.Append("UserName\tEmployeeId\tPasswordHash\tRoleName\tIsActive\tCreatedTime\r\n");
                        foreach (var u in tempUserList)
                        {
                            sb.Append(u.UserName).Append('\t')
                              .Append(u.EmployeeId).Append('\t')
                              .Append(u.PasswordHash).Append('\t')
                              .Append(u.RoleName).Append('\t')
                              .Append(u.IsActive).Append('\t')
                              .Append(u.CreatedTime.ToString("yyyy-MM-dd HH:mm:ss"))
                              .Append("\r\n");
                        }
                        System.IO.File.WriteAllText(saveFileDialog.FileName, sb.ToString(), new System.Text.UTF8Encoding(true));
                    }
                    else
                    {
                        ArrayList tempColoumns;
                        var dataTable = ListToDataTableHelper.ConvertListToDataTable(tempUserList, out tempColoumns);
                        if (dataTable == null || dataTable.Rows == null || dataTable.Rows.Count == 0)
                        {
                            _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["User_ExportConvertFail"]);
                            return;
                        }
                        NPOIHelper.ExportExcel(dataTable, tempColoumns, LanguageManager.Instance["User_ExportSheetName"], saveFileDialog.FileName);
                    }

                    _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance.L("User_ExportOk", saveFileDialog.FileName));
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("User_ExportFail", ex.Message));
            }
        }

        private void ExecuteImport()
        {
            try
            {
                var openFileDialog = new OpenFileDialog
                {
                    Filter = LanguageManager.Instance["File_TxtExcelAllFilter"]
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    System.Data.DataTable dt = null;
                    string ext = System.IO.Path.GetExtension(openFileDialog.FileName)?.ToLower();

                    if (ext == ".txt")
                    {
                        dt = ParseUserTxt(openFileDialog.FileName);
                    }
                    else
                    {
                        // 读取Excel文件
                        dt = NPOIHelper.ExcelToDataTable(openFileDialog.FileName, true);
                    }

                    if (dt == null || dt.Rows.Count <= 0)
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance["User_ImportParseFail"]);
                        return;
                    }

                    //实现导入功能具体代码
                    List<User> lstUsers = new List<User>();
                    foreach (DataRow row in dt.Rows)
                    {
                        User user = new User();
                        user.UserName = row[0].ToString();
                        user.EmployeeId = row[1].ToString();
                        user.PasswordHash = row[2].ToString();
                        user.RoleName = row[3].ToString();
                        user.IsActive = ConvertHelper.ParseBool(row[4]);
                        user.CreatedTime = ConvertHelper.GetDateTime(row[5]);
                        user.Salt = "MPS";
                        lstUsers.Add(user);
                    }

                    int addedCount = 0, failedCount = 0;
                    var failedReasons = new List<string>();

                    // 收集本次待导入用户的工号/密码，用于内部去重
                    var existingEmployeeIds = new HashSet<string>
                        (DbContext.GetConfigDb().Queryable<User>().Select(u => u.EmployeeId).ToList()
                         ?? new List<string>(), System.StringComparer.OrdinalIgnoreCase);
                    var existingPasswords = new HashSet<string>(
                        DbContext.GetConfigDb().Queryable<User>().Select(u => u.PasswordHash).ToList()
                        ?? new List<string>(), System.StringComparer.OrdinalIgnoreCase);
                    var batchPasswords = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

                    DbContext.GetConfigDb().UseTran(() =>
                    {
                        foreach (User item in lstUsers)
                        {
                            string empId = item.EmployeeId?.Trim() ?? "";
                            string rawPwd = item.PasswordHash?.Trim() ?? "";

                            // 1) 工号已存在：老用户不可更新，跳过
                            if (!string.IsNullOrEmpty(empId) && existingEmployeeIds.Contains(empId))
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName} / {empId}：工号已存在，导入仅新增不更新");
                                continue;
                            }
                            // 2) 工号为空
                            if (string.IsNullOrEmpty(empId))
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName ?? ""}：工号不能为空");
                                continue;
                            }
                            // 3) 密码无效（空 或 导出的占位符）：无法登录，跳过
                            if (string.IsNullOrEmpty(rawPwd) || rawPwd == "********")
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName} / {empId}：密码为空或为导出占位符，无法登录");
                                continue;
                            }
                            // 4) 将明文密码加密后判重
                            string encrypted = DbContext.HashPassword(rawPwd, "MPS");
                            if (existingPasswords.Contains(encrypted))
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName} / {empId}：密码与已有用户相同");
                                continue;
                            }
                            // 5) 密码与本次导入中其他行相同
                            if (batchPasswords.Contains(encrypted))
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName} / {empId}：密码在本批导入中重复");
                                continue;
                            }

                            // 6) 角色必须存在，否则无法授权
                            var role = DbContext.GetConfigDb()
                                .Queryable<Role>().Where(p => p.RoleName == item.RoleName).First();
                            if (role == null)
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName} / {empId}：角色[{item.RoleName}]不存在");
                                continue;
                            }

                            try
                            {
                                item.Salt = "MPS";
                                item.PasswordHash = encrypted;
                                DbContext.UserDb.Insert(item);
                                _authService.AssignUserRole(
                                    _authService.GetUserByEmployeeId(empId).Id, role.Id);
                                addedCount++;
                                existingEmployeeIds.Add(empId);
                                batchPasswords.Add(encrypted);
                                existingPasswords.Add(encrypted);
                            }
                            catch (Exception ex)
                            {
                                failedCount++;
                                failedReasons.Add($"{item.UserName} / {empId}：{ex.Message}");
                            }
                        }
                    });

                    LoadUsers();

                    // 汇总提示：成功/失败数量 + 失败原因
                    if (failedCount > 0)
                    {
                        string detail = string.Join("\n", failedReasons.Take(10));
                        if (failedReasons.Count > 10) detail += "\n...";
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"],
                            LanguageManager.Instance.L("User_ImportSummary", addedCount, failedCount) + "\n" + detail);
                    }
                    else
                    {
                        _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                            LanguageManager.Instance.L("User_ImportOk", addedCount));
                    }
                }
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("User_ImportFail", ex.Message));
            }
        }

        /// <summary>解析用户 txt 文件（UTF-8，制表符或逗号分隔），列：UserName, EmployeeId, PasswordHash, RoleName, IsActive, CreatedTime。</summary>
        private static System.Data.DataTable ParseUserTxt(string filePath)
        {
            var table = new System.Data.DataTable();
            table.Columns.Add("UserName");
            table.Columns.Add("EmployeeId");
            table.Columns.Add("PasswordHash");
            table.Columns.Add("RoleName");
            table.Columns.Add("IsActive");
            table.Columns.Add("CreatedTime");

            string[] lines = System.IO.File.ReadAllLines(filePath, System.Text.Encoding.UTF8);
            char sep = '\t';
            bool hasHeader = false;

            foreach (var raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string line = raw.Trim();

                // 自动识别分隔符：优先制表符
                sep = line.Contains('\t') ? '\t' : ',';

                var parts = line.Split(sep);
                // 跳过表头行
                if (!hasHeader && parts.Length >= 2 &&
                    (parts[0].Trim().Equals("UserName", StringComparison.OrdinalIgnoreCase) ||
                     parts[0].Trim().Equals("用户名", StringComparison.OrdinalIgnoreCase)))
                {
                    hasHeader = true;
                    continue;
                }

                if (parts.Length < 6)
                {
                    // 列数不足时用默认补齐，避免丢行
                    var padded = new string[6];
                    for (int i = 0; i < 6; i++)
                        padded[i] = i < parts.Length ? parts[i].Trim() : "";
                    parts = padded;
                }

                table.Rows.Add(parts[0].Trim(), parts[1].Trim(), parts[2].Trim(), parts[3].Trim(), parts[4].Trim(), parts[5].Trim());
            }
            return table;
        }

        private async void LoadUsers()
        {
            var appManager = AppManager.GetInstance();
            var currentUser = appManager.UserInfo;

            if (currentUser == null)
            {
                Users = new ObservableCollection<User>();
                return;
            }

            var users = await System.Threading.Tasks.Task.Run(() =>
            {
                // 获取当前用户的角色ID
                var currentRole = DbContext.GetConfigDb()
                    .Queryable<Role>()
                    .Where(r => r.RoleName == currentUser.RoleName)
                    .First();
                if (currentRole == null)
                    return new System.Collections.Generic.List<User>();

                // 获取当前角色管理的所有角色ID
                var managedRoleIds = DbContext.GetConfigDb()
                    .Queryable<RoleManage>()
                    .Where(rm => rm.ManagerRoleId == currentRole.Id)
                    .Select(rm => rm.ManagedRoleId)
                    .ToList();

                // 获取属于被管理角色的所有用户ID
                var managedUserIds = DbContext.GetConfigDb()
                    .Queryable<UserRole>()
                    .Where(ur => managedRoleIds.Contains(ur.RoleId))
                    .Select(ur => ur.UserId)
                    .ToList();

                // 加载这些用户
                return DbContext.GetConfigDb()
                    .Queryable<User>()
                    .Where(u => managedUserIds.Contains(u.Id))
                    .ToList();
            });

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && dispatcher.CheckAccess())
            {
                Users = new ObservableCollection<User>(users);
            }
            else if (dispatcher != null)
            {
                dispatcher.Invoke(() => Users = new ObservableCollection<User>(users));
            }
            else
            {
                Users = new ObservableCollection<User>(users);
            }
        }

        private void AddUser()
        {
            _dialogService.ShowDialog("AddUserDialog", null, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    var newUser = result.Parameters.GetValue<User>("user");
                    var roleId = result.Parameters.GetValue<int?>("roleId");

                    if (newUser != null)
                    {
                        string message;
                        if (_authService.AddUser(newUser, out message))
                        {
                            if (roleId.HasValue)
                            {
                                _authService.AssignUserRole(_authService.GetUserByEmployeeId(newUser.EmployeeId).Id, roleId.Value);
                                OperationService.OperationRecord(MPS.Tool.Operation.Add, LanguageManager.Instance.L("Op_AddUser", newUser.UserName, newUser.EmployeeId));

                            }

                            // 创建第一个管理员(Admin角色)后，注销并删除引导账户 Firstadmin
                            if (newUser.RoleName == "Admin")
                            {
                                DeleteFirstAdmin();
                            }

                            LoadUsers(); // 重新加载用户列表以获取完整信息
                        }
                        else
                        {
                            // TODO: 显示错误消息
                        }
                    }
                }
            });
        }

        /// <summary>
        /// 创建第一个管理员后，先注销当前登录，再删除引导账户 Firstadmin。
        /// </summary>
        private void DeleteFirstAdmin()
        {
            try
            {
                // 1. 先注销当前登录（回到登录界面）
                var appManager = AppManager.GetInstance();
                appManager.UserInfo = null;
                EventAggregator.GetEvent<UserInfoEvent>().Publish(null);
                // 关闭所有已打开的对话框，并触发重新登录
                EventAggregator.GetEvent<MPS.Apps.ViewModels.CloseAllDialogsEvent>().Publish();

                // 2. 再删除引导账户 Firstadmin
                var firstAdmin = DbContext.GetConfigDb()
                    .Queryable<User>()
                    .Where(u => u.UserName == "Firstadmin")
                    .First();
                if (firstAdmin != null)
                {
                    DbContext.GetConfigDb()
                        .Deleteable<User>()
                        .Where(u => u.UserName == "Firstadmin")
                        .ExecuteCommand();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"删除Firstadmin失败: {ex.Message}");
            }
        }

        private void DeleteUser(User user)
        {
            if (user == null) return;

            var parameters = new DialogParameters
            {
                { "title", LanguageManager.Instance["Common_DelConfirm"] },
                { "message", LanguageManager.Instance.L("User_DelUserConfirm", user.UserName) }
            };

            _dialogService.ShowDialog("ConfirmDialog", parameters, result =>
            {
                if (result.Result == ButtonResult.OK)
                {
                    // TODO: 从数据库删除用户
                    Users.Remove(user);
                    _authService.DeleteUser(user.Id);
                    OperationService.OperationRecord(MPS.Tool.Operation.Delete, LanguageManager.Instance.L("Op_DelUser", user.UserName, user.EmployeeId));
                    if (SelectedUser == user)
                    {
                        SelectedUser = null;
                    }
                }
            });
        }

        private bool CanHandleDelete(User user)
        {
            return user != null;
        }

        // 登录/切换用户后刷新用户列表
        protected override void OnUserLoggedIn(UserInfo user)
        {
            LoadUsers();
        }
    }
}
