using MPS.Common.Models;
using MPS.Common;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using Newtonsoft.Json;
using MPS.Common.AuthService.Model;
using MPS.Common.AuthService;
namespace MPS.BusinessCore.Business
{
    public class PlcProcessGetMHRUsers : PlcInProgressBase
    {
        protected string StationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";
        public PlcProcessGetMHRUsers(string groupName, string mesInterfaceName) : base(groupName, mesInterfaceName)
        {
        }

        public static List<MHRUser> ParseMesResponse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<MHRUser>();
            try
            {
                var list = JsonConvert.DeserializeObject<List<MHRUser>>(json);
                if (list?.Count > 0)
                {
                    DateTime updateTime = DateTime.Now;
                    list.ForEach(user => user.updatetime = updateTime);
                }

                return list ?? new List<MHRUser>();
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return new List<MHRUser>();
            }
        }


        public override void Execute(Group group)
        {
            base.Execute(group);
            // 流程信息（收到 PLC 登录请求）→ 运行日志
            DbContext.InfoK("", "Log_PlcLoginRequest", 0, PlcGroup.GroupName);
            
            StringBuilder message = new StringBuilder();
            var mesMgr = MesInterfaceManager.Instance;

            try
            {

                Tag userCardId = group.GetTag("UserCardId");
                Tag workId = group.GetTag("WorkId");
                Tag accessLevel = group.GetTag("AccessLevel");
                if (userCardId == null)
                {
                    OnTagNullError("UserCardId", group.GroupName);
                    return;
                }
                if (workId == null)
                {
                    OnTagNullError("WorkId", group.GroupName);
                    return;
                }
                if (accessLevel == null)
                {
                    OnTagNullError("AccessLevel", group.GroupName);
                    return;
                }
                string cardID = userCardId.Result.Value?.ToString();
                if (string.IsNullOrEmpty(cardID))
                {
                    message.Append($"获取信息失败:传输Card ID为空");
                    return;
                }

                string LoginBy = SystemConfigManager.Instance.Config?.AuthSource;
                if (LoginBy == "MHR")
                {
                    #region 查询MHR下发用户等级
                    //查询本地数据库，判断是否需要调用接口更新
                    DateTime? lastUpdateTime = DbContext.GetConfigDb().Queryable<MHRUser>()
                                                       .OrderBy(r => r.updatetime,SqlSugar.OrderByType.Desc)
                                                       .Select(r => r.updatetime)
                                                       .First();
                    DateTime timetmp;
                    if (lastUpdateTime.HasValue)
                    {
                        timetmp = GetLatestUpdateTime(lastUpdateTime.Value);
                    }
                    else
                    {
                        timetmp = DateTime.MinValue;
                    }
                    if (DateTime.Now - timetmp > TimeSpan.FromHours(12))
                    {
                        message.Append("距离上次更新已超过12小时，开始更新用户数据库。");
                        List<object> inputs = new List<object>();
                        inputs.Add(cardID);  // 将卡号作为参数传入
                        List<object> output = mesMgr.Invoke(GetInterfaceName(group.GroupName, 1), inputs);
                        if ((int)(output[0]) == 0)
                        {
                            message.Append("调用mes接口[GetMHRUser]更新用户成功");
                            // 接口成功：解析返回数据并更新数据库
                            List<MHRUser> newUsers = ParseMesResponse(output[2].ToString());
                            if (newUsers == null)
                            {
                                accessLevel.WriteValue(7);
                                throw new Exception("调用mes接口[GetMHRUser]用户信息转换错误");
                            }
                            DbContext.GetConfigDb().Deleteable<MHRUser>().ExecuteCommand();
                            DbContext.GetConfigDb().Insertable(newUsers).ExecuteCommand();
                        }
                        else
                        {
                            accessLevel.WriteValue(7);
                            message.Append($"调用mes接口[GetMHRUser]更新用户失败，MES代码[{output[0]}] MES信息[{output[1]}]");
                        }
                    }

                    MHRUser user = DbContext.GetConfigDb().Queryable<MHRUser>().Where(r => r.card_id == cardID).First();
                    if (user == null)
                    {
                        message.Append("本地数据库仍未找到该用户");
                        accessLevel.WriteValue(7);
                    }
                    else
                    {
                        workId.WriteValue(user.work_id);
                        accessLevel.WriteValue(user.access_level);
                        message.Append($"下发用户信息成功");
                    }
                    #endregion
                }
                else
                {
                    #region //使用上位机本地权限下发
                    User user = null;
                    var allLocalUsers = DbContext.GetConfigDb().Queryable<User>().Where(x => x.IsActive == true).ToList();
                    foreach (var u in allLocalUsers)
                    {
                        if (DbContext.VerifyPassword(cardID, u.Salt, u.PasswordHash))
                        {
                            user = u;
                            break;
                        }
                    }
                    if (user == null)
                    {
                        message.Append("本地数据库未找到该用户");
                        accessLevel.WriteValue(7);
                    }
                    else
                    {
                        workId.WriteValue(user.EmployeeId);
                        RoleLevel RoleLevel;
                        if (Enum.TryParse<RoleLevel>(user.RoleName, true, out RoleLevel))
                        {
                            int RoleLevelValue = (int)RoleLevel;
                            accessLevel.WriteValue(RoleLevelValue);

                        }
                        else
                        {
            DbContext.ErrorK("UserLevel", "Log_RoleLevelEmpty", 9999, PlcGroup.GroupName, string.Join(",", Enum.GetNames(typeof(RoleLevel))));
                        }

                        message.Append($"下发用户信息成功");
                    }
                    #endregion

                }


                 

            }

            catch (Exception ex)
            {

                message.Append(ex.Message);
            }
            finally
            {
                DbContext.MesInfo("获取用户", message.ToString(), 0, PlcGroup.GroupName);
            }
        }


        private DateTime GetLatestUpdateTime(DateTime referenceTime)
        {
            DateTime datePart = referenceTime.Date;
            DateTime eightAM = datePart.AddHours(8);
            DateTime eightPM = datePart.AddHours(20);

            if (referenceTime < eightAM)
            {

                return datePart.AddDays(-1).AddHours(20);
            }
            else if (referenceTime < eightPM)
            {
                return eightAM;
            }
            else
            {
                return eightPM;
            }
        }

    }
}
