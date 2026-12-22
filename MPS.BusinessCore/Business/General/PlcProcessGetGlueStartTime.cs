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
using GetParametricValue.GetParametricValue;
using MPS.BusinessCore;

namespace MPS.BusinessCore.Business
{
    public class PlcProcessGetGlueStartTime : PlcInProgressBase
    {
        /// <summary>读取涂胶时效配置时使用的 PN：默认 PN。</summary>
        private const string DefaultPn = "\u9ed8\u8ba4";

        public PlcProcessGetGlueStartTime(string groupName, string mesInterface) : base(groupName, mesInterface)
        {
        }
        string sfc = string.Empty;
        public override void Execute(Group group)
        {
            base.Execute(group);
            short resultCode = 30001;
            StringBuilder message = new StringBuilder();
            string productId = string.Empty;
            // 从参数中获取输入数据
            var mesMgr = MesInterfaceManager.Instance;
            try
            {
                DbContext.InfoK("", "Log_OutStartSignal", 0, PlcGroup.GroupName);
                DbContext.InfoK(string.Empty, "Log_WritePlcOk", 0, PlcGroup.GroupName, WriteTag("In_Requestprocess", true));          
                // 获取Pack码
                Tag pcodeTag = group.GetTag("ResCode");
                if (pcodeTag == null)
                {
                    OnTagNullError("PackCode", group.GroupName);
                    WriteTag("ResCode", resultCode);
                    return;
                }
                string pcode = pcodeTag.Result.Value?.ToString() ?? string.Empty;
                pcode = "123";
                if (string.IsNullOrEmpty(pcode))
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutBindFail"));
                    WriteTag("ResCode", resultCode);
                    return;
                }

                // 2. 准备时间相关变量
                DateTime dt = DateTime.Now;
                int year = 0;
                int month = 0;
                int day = 0;
                int hour = 0;
                int minute = 0;
                int second = 0;

                // 3. 根据控制标志决定使用在线还是离线模式
                var dbData = DbContext.GetInstance();
          
                // 离线模式 - 使用当前时间
                dt = DateTime.Now.AddSeconds(-1800);
               
                    List<object> inputs = new List<object>();
                    //var tjcs = dbData.Queryable<CtrlString>().First(it => it.Id == CtrlString.StringId.获取涂胶时间参数).Value;
                    var datas = new List<GetParametricValueRequestData>
                        {
                            new GetParametricValueRequestData() { parameter = "tjcs", parameterDec = string.Empty }
                        };
                    inputs.Add(pcode);
                    inputs.Add(datas);

                    List<object> output = mesMgr.Invoke(GetInterfaceName(group.GroupName, 1), inputs);
                    var s = Convert.ToInt16(output[0]);
                    resultCode = (short)s;
                    if (resultCode != 0)
                    {
                        string errorMsg = output.Count > 1 ? output[1].ToString() : "未知错误,";
                        message.Append($"调用mes接口[GetParametricValue]获取涂胶时间失败，MES代码[{output[0]}]， MES信息[{errorMsg}],");
                        return;
                    }
                    var aaa = (List<GetParametricValueData>)output[3];
                    dt = DateTime.Parse(aaa.First().value);
                    Tag secondtag = group.GetTag("DT");
                    if (secondtag == null)
                    {
                        OnTagNullError("DT", group.GroupName);
                        WriteTag("ResCode", 30001);
                        return;
                    }
                    secondtag.WriteValue(dt);
                    message.Append($"当前pack：【{pcode}】涂胶开始时间为:[{dt}],");

                    // F1：写入涂胶计时倒计时状态（仅供界面显示，不改变 PLC 交互与返回值）
                    // 注意：此处 pcode 为实际使用的 Pack 码（若上方调试硬编码生效，则为该值）
                    // 时效直接取「默认」PN 下 DT 变量的上限值（分钟），查不到时传 0 由状态管理回落默认值。
                    try
                    {
                        GlueTimerState.Set(pcode, dt, GetGlueTimeoutMinutes(group.GroupName), group.GroupName);
                    }
                    catch (Exception glueEx)
                    {
                        // 倒计时写入失败不影响业务主流程
                        try { DbContext.ErrorK(pcode, "Log_GlueTimerSetFail", 9999, group.GroupName, glueEx.Message); } catch { }
                    }


               
           
             
             

            }
            catch (Exception ex)
            {
                message.Append(ex.Message);
    
            }
            finally
            {
                // 回写返回码 + 复位触发信号，并记录日志
                DbContext.InfoK(sfc, "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("ResCode", resultCode));
                DbContext.InfoK(sfc, "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("In_Requestprocess", false));
                // MES 日志：只记录本次 MES 接口调用结果
                DbContext.MesInfo(sfc, message.ToString(), resultCode, PlcGroup.GroupName);
            }
        }

        /// <summary>
        /// 读取涂胶时效（分钟）：取「默认」PN 在该变量组下 DT 变量的上限值。
        /// 仅用于界面倒计时显示，任何失败都返回 0，由 GlueTimerState 回落默认值，不影响主流程。
        /// </summary>
        private int GetGlueTimeoutMinutes(string groupName)
        {
            try
            {
                var cfg = DbContext.GetConfigDb().Queryable<MesTagConfig>()
                    .First(x => x.Pn == DefaultPn && x.GroupName == groupName && x.TagName == "DT");

                return cfg == null ? 0 : (int)cfg.UpperLimit;
            }
            catch
            {
                return 0;
            }
        }

    }
}