using MPS.Common;
using MPS.Common.Models;
using MPS.Tool;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MPS.BusinessCore.Business.Heating
{
    /// <summary>
    /// 加热收数出站：PLC 触发后读取左右侧板各阶段加热平均温度、加热起止时间、加热加压工位号、
    /// 加热/静置时间，组装参数调 MES 上传并出站（完工）。
    ///
    /// 上传参数与其他工序一致落到 UploadData 表（整批参数以 JSON 存在 UploadDataValue 列），
    /// 不再单独建汇总表——UploadData 已含 SFC / 工位 / 接口 / 全部参数，足以追溯。
    ///
    /// 库位号不在 PLC 侧配置，改为从过程采样库（CurveProcessRecord）按 SFC 回查最后一轮。
    /// ResCode 约定：1=OK，2=NG。
    /// </summary>
    public class PlcProcessHeatingOutStation : PlcInProgressBase
    {
        /// <summary>时间字段上传 MES 的格式。</summary>
        private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

        /// <summary>本机工位名（与既有工序一致，取自系统配置）。</summary>
        protected string StationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";

        public PlcProcessHeatingOutStation(string groupName, string mesInterfaceName)
            : base(groupName, mesInterfaceName)
        {
        }

        public override void Execute(Group group)
        {
            base.Execute(group);
            DbContext.Info("", "加热收数出站：收到 In_Requestprocess [False->True]", 0, PlcGroup.GroupName);
            WriteTag("In_Requestprocess", true);

            string productId = " ";
            int resultCode = 2;      // 1=OK，2=NG
            int mesResCode = 0;      // MES 原始返回码
            string message = "";
            DateTime batchTime = DateTime.Now;   // 本次批次时间，入库与 MES 共用

            try
            {
                // ===== 1. 读取 SFC（托盘号）=====
                string sfc = HeatingPlcHelper.ReadString(group, "SFC");
                if (string.IsNullOrWhiteSpace(sfc))
                {
                    message = "加热收数出站失败：SFC（托盘号）为空";
                    WriteTag("ResCode", resultCode);
                    DbContext.Error(productId, message, 9999, PlcGroup.GroupName);
                    return;
                }
                productId = sfc;

                // ===== 2. 读取收数数据 =====
                DateTime jrkssj = HeatingPlcHelper.ReadDateTime(group, "JRKSSJ");
                DateTime jrjssj = HeatingPlcHelper.ReadDateTime(group, "JRJSSJ");
                string jrjyugwh = HeatingPlcHelper.ReadString(group, "JRJYUGWH");
                int jrsj = HeatingPlcHelper.ReadInt(group, "JRSJ");
                int jzsj = HeatingPlcHelper.ReadInt(group, "JZSJ");

                double z1 = HeatingPlcHelper.ReadDouble(group, "ZCBJRWD1");
                double z2 = HeatingPlcHelper.ReadDouble(group, "ZCBJRWD2");
                double z3 = HeatingPlcHelper.ReadDouble(group, "ZCBJRWD3");
                double y1 = HeatingPlcHelper.ReadDouble(group, "YCBJRWD1");
                double y2 = HeatingPlcHelper.ReadDouble(group, "YCBJRWD2");
                double y3 = HeatingPlcHelper.ReadDouble(group, "YCBJRWD3");

                // 库位号：取该 SFC 最后一条过程采样记录
                string location = "";
                try
                {
                    location = DbContext.GetInstance()
                        .Queryable<CurveProcessRecord>()
                        .Where(r => r.Sfc == sfc)
                        .OrderBy(r => r.Id, SqlSugar.OrderByType.Desc)
                        .Select(r => r.Position)
                        .First() ?? "";
                }
                catch (Exception locEx)
                {
                    DbContext.Error(sfc, $"加热收数出站：查库位号失败：{locEx.Message}", 9999, PlcGroup.GroupName);
                }

                // ===== 3. 组装参数并调用 MES（上传 + 出站）=====
                var paramItems = BuildParamItems(z1, z2, z3, y1, y2, y3,
                    jrkssj, jrjssj, jrjyugwh, jrsj, jzsj);

                string interfaceName = MesInterfaceName;
                if (string.IsNullOrWhiteSpace(interfaceName))
                {
                    message = $"加热收数出站失败：工位[{PlcGroup.GroupName}]未配置 MES 接口名";
                    resultCode = 2;
                    DbContext.Error(productId, message, 9999, PlcGroup.GroupName);
                    return;
                }

                // 参数先入库再调 MES：无论 MES 成败都留痕（与既有工序一致，落在 UploadData）
                SaveDataToDb(sfc, interfaceName, paramItems, batchTime);

                var inputs = MesInterfaceManager.Instance.BuildMesInputs(interfaceName, sfc, paramItems);
                if (inputs == null)
                {
                    message = $"加热收数出站失败：MES 入参组装失败，接口[{interfaceName}]";
                    resultCode = 2;
                    DbContext.Error(productId, message, 9999, PlcGroup.GroupName);
                    return;
                }

                List<object> output = MesInterfaceManager.Instance.Invoke(interfaceName, inputs);
                if (output == null || output.Count < 2)
                {
                    mesResCode = 30001;
                    resultCode = 2;
                    message = $"加热收数出站失败：MES 接口[{interfaceName}]返回空";
                }
                else
                {
                    mesResCode = Convert.ToInt32(output[0]);
                    string mesMsg = output[1]?.ToString() ?? "";
                    if (mesResCode == 0)
                    {
                        resultCode = 1;
                        message = $"加热收数出站成功：SFC:{sfc}，工位:{jrjyugwh}，加热:{jrsj}s，静置:{jzsj}s";
                    }
                    else
                    {
                        resultCode = 2;
                        message = $"加热收数出站失败：SFC:{sfc}，MES代码[{mesResCode}]，MES信息[{mesMsg}]";
                    }
                }
            }
            catch (Exception ex)
            {
                resultCode = 2;
                message = $"加热收数出站异常：{ex.Message}";
            }
            finally
            {
                WriteTag("MESResCode", mesResCode);
                WriteTag("ResCode", resultCode);
                WriteTag("In_Requestprocess", false);

                if (resultCode == 1)
                    DbContext.Info(productId, message, resultCode, PlcGroup.GroupName);
                else
                    DbContext.Error(productId, message, resultCode, PlcGroup.GroupName);
                DbContext.MesInfo(productId, message, resultCode, PlcGroup.GroupName);
            }
        }

        /// <summary>
        /// 本次上传参数落库（UploadData 表），与既有工序为同一张表、同一种存法：
        /// 整批参数序列化为 JSON 存入 UploadDataValue，SFC / 工位 / 接口名各占一列。
        /// 出站参数没有数据组概念，DataGroup 留空（与无组别的工序一致）。
        /// 入库失败只记日志，不影响出站结果。
        /// </summary>
        private void SaveDataToDb(string productId, string uploadInterfaceName,
            List<Tuple<string, string, int>> items, DateTime batchTime)
        {
            try
            {
                var parameters = items.Select(i => new UploadData.UploadParameterItem
                {
                    name = i.Item1,
                    type = ((ParameterDataType)i.Item3).ToString(),
                    value = i.Item2,
                    dataGroup = ""
                }).ToList();

                DbContext.GetInstance().Insertable(new UploadData
                {
                    InterfaceName = uploadInterfaceName,
                    DataGroup = "",
                    StationName = StationName,
                    UploadDataValue = Newtonsoft.Json.JsonConvert.SerializeObject(parameters),
                    Time = batchTime,
                    SFC = productId
                }).AS("UploadData").ExecuteCommand();
            }
            catch (Exception ex)
            {
                DbContext.Error(productId, $"加热收数出站：上传参数入库失败：{ex.Message}", 9999, PlcGroup.GroupName);
            }
        }

        /// <summary>组装上传 MES 的参数三元组（MesName, 值字符串, ParameterDataType 序号）。</summary>
        private static List<Tuple<string, string, int>> BuildParamItems(
            double z1, double z2, double z3, double y1, double y2, double y3,
            DateTime jrkssj, DateTime jrjssj, string jrjyugwh, int jrsj, int jzsj)
        {
            int number = (int)ParameterDataType.NUMBER;
            int text = (int)ParameterDataType.TEXT;

            return new List<Tuple<string, string, int>>
            {
                Tuple.Create("ZCBJRWD1", FormatNumber(z1), number),
                Tuple.Create("ZCBJRWD2", FormatNumber(z2), number),
                Tuple.Create("ZCBJRWD3", FormatNumber(z3), number),
                Tuple.Create("YCBJRWD1", FormatNumber(y1), number),
                Tuple.Create("YCBJRWD2", FormatNumber(y2), number),
                Tuple.Create("YCBJRWD3", FormatNumber(y3), number),
                Tuple.Create("JRKSSJ", jrkssj.ToString(TimeFormat, CultureInfo.InvariantCulture), text),
                Tuple.Create("JRJSSJ", jrjssj.ToString(TimeFormat, CultureInfo.InvariantCulture), text),
                Tuple.Create("JRJYUGWH", jrjyugwh ?? "", text),
                Tuple.Create("JRSJ", jrsj.ToString(CultureInfo.InvariantCulture), number),
                Tuple.Create("JZSJ", jzsj.ToString(CultureInfo.InvariantCulture), number)
            };
        }

        /// <summary>数值按不变区域性输出，避免小数点被本地化成逗号。</summary>
        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
