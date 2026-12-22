using MPS.Common;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Text;

namespace MPS.BusinessCore.Business
{
    /// <summary>
    /// 进站业务逻辑。
    /// 流程：收到 PLC 触发信号 → 读取 SFC → 调用 MES 进站接口（默认 miFindCustomAndSfcData）
    ///       → 成功则把 PN 写回 PLC 的 PN 变量 → 回写返回码并复位触发信号。
    /// MES 接口按调用顺序从业务配置取得（ConfigFile = 本 PLC 变量表名，Step = 1）。
    /// </summary>
    public class PlcProcessCheckIn : PlcInProgressBase
    {
        protected string StationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";

        /// <summary>进站接口在业务配置中的调用顺序（Step）。</summary>
        private const int StepCheckIn = 1;

        /// <summary>通用失败返回码（与既有业务类保持一致）。</summary>
        private const int ResultCodeFail = 30001;

        public PlcProcessCheckIn(string groupName, string mesInterfaceName) : base(groupName, mesInterfaceName)
        {
        }

        public override void Execute(Group group)
        {
            base.Execute(group);
            // 流程信息（收到触发信号）→ 运行日志
            DbContext.InfoK("", "Log_CheckInStart", 0, PlcGroup.GroupName);

            int resultCode = ResultCodeFail;
            string sfc = string.Empty;
            var message = new StringBuilder();

            try
            {
                // ===== 1. 读取 SFC 并校验 =====
                Tag sfcTag = group.GetTag("SFC");
                if (sfcTag == null)
                {
                    OnTagNullError("SFC", group.GroupName);
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagNotExist", "SFC"));
                    resultCode = ResultCodeFail;
                    return;
                }

                sfc = sfcTag.Result?.Value?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(sfc))
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_CheckInSfcEmpty"));
                    resultCode = ResultCodeFail;
                    return;
                }

                // ===== 2. 按调用顺序取进站接口并调用 =====
                string interfaceName = GetInterfaceName(group.GroupName, StepCheckIn);
                if (string.IsNullOrWhiteSpace(interfaceName))
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_CheckInNoInterface", group.GroupName, StepCheckIn));
                    resultCode = ResultCodeFail;
                    return;
                }

                var mesMgr = MesInterfaceManager.Instance;
                List<object> inputs = new List<object> { sfc };
                List<object> output = mesMgr.Invoke(interfaceName, inputs);

                if (output == null || output.Count < 2)
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_MesReturnEmpty", interfaceName));
                    resultCode = ResultCodeFail;
                    return;
                }

                var mesCode = (int)output[0];
                var mesMsg = output[1]?.ToString() ?? "";
                resultCode = mesCode;

                // ===== 3. 成功：写回 PN；失败：记录 MES 错误码与信息 =====
                if (mesCode == 0)
                {
                    // miFindCustomAndSfcData 返回：[code, msg, pn, reSFC, productType]
                    string pn = output.Count > 2 ? output[2]?.ToString() ?? "" : "";
                    if (!string.IsNullOrWhiteSpace(pn))
                    {
                        WriteTag("PN", pn);
                    }
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_CheckInOk", interfaceName, pn));
                }
                else
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_CheckInFail", interfaceName, mesCode, mesMsg));
                }
            }
            catch (Exception ex)
            {
                resultCode = ResultCodeFail;
                message.Append(LogLocalizer.MessageInLogLanguage("Log_CheckInException", ex.Message));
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
    }
}
