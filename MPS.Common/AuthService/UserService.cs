using MPS.Common.AuthService.Model;
using MPS.Common.AuthService.Services;
using MPS.Common;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MPS.Common.Models;

namespace MPS.Common.AuthService
{
    /// <summary>
    /// 使用userservice管理用户信息，以及用户注册
    /// </summary>
    public class UserService
    {

        public UserInfo UserInfo { get; set; } = null;

        //用户名密码登录

        //用密码登录
        public UserInfo Login( string password)
        {
            UserInfo result = null;
            // 权限来源（local / MHR）存 SystemConfig.json
            string LoginBy = MPS.Common.SystemConfigManager.Instance.Config.AuthSource
                ?? "local";
            if (LoginBy.Trim().Equals("MHR", StringComparison.OrdinalIgnoreCase))
            {
                var user = DbContext.GetConfigDb().Queryable<MHRUser>().Where(x => x.card_id == password).First();
                if (user != null)
                {
                    result = new UserInfo();
                    result.Name = user.work_id;
                    if (Enum.IsDefined(typeof(RoleLevel), (int)Convert.ToInt32(user.access_level)))
                    {
                        result.RoleName=((RoleLevel)Convert.ToInt32(user.access_level)).ToString();
                    }           
                    result.EmployeeId = user.work_id;
                    var role = DbContext.GetConfigDb().Queryable<Role>().Where(x => x.RoleName == result.RoleName).First();
                    if (role != null)
                    {
                        var roleMenus = DbContext.GetConfigDb().Queryable<RoleMenu>().Where(x => x.RoleId == role.Id).ToList();
                        if (roleMenus != null)
                        {
                            var ids = roleMenus.Select(x => x.MenuId).ToList();
                            var menus = DbContext.GetConfigDb().Queryable<Menu>().Where(x => ids.Contains(x.Id)).ToList();
                            result.UserMenus = menus;
                        }
                    }
                }
            }
            else
            {
                var user = DbContext.GetConfigDb().Queryable<User>().Where(x => x.PasswordHash == DbContext.HashPassword(password,"MPS")).First();
                if (user != null)
                {
                    result = new UserInfo();
                    result.Name = user.UserName; 
                    result.RoleName = user.RoleName;
                    result.EmployeeId = user.EmployeeId;
                    var role = DbContext.GetConfigDb().Queryable<Role>().Where(x => x.RoleName == user.RoleName).First();
                    if (role != null)
                    {
                        var roleMenus = DbContext.GetConfigDb().Queryable<RoleMenu>().Where(x => x.RoleId == role.Id).ToList();
                        if (roleMenus != null)
                        {
                            var ids = roleMenus.Select(x => x.MenuId).ToList();
                            var menus = DbContext.GetConfigDb().Queryable<Menu>().Where(x => ids.Contains(x.Id)).ToList();
                            result.UserMenus = menus;
                        }
                    }
                    if (user.UserName == "Firstadmin")
                    {
                        var menus = DbContext.GetConfigDb().Queryable<Menu>().ToList();
                        result.UserMenus = menus;
                    }
                }
            }
          
         
            UserChange?.Invoke(this, new EventArgs());
            return result;
        }
        public UserInfo LogOut()
        {
            UserChange?.Invoke(this, new EventArgs());
            return new UserInfo();
        }
        //用户切换
        public event EventHandler<EventArgs> UserChange;
    }
}
