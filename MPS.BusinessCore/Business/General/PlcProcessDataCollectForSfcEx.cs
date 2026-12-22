using MPS.Common.Models;
using MPS.Common;
using MPS.Common.AuthService.Model;
using MPS.Tool;
using SqlSugar;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using CatlMesBase;
using MPS.BusinessCore;

namespace MPS.BusinessCore.Business
{
    public class PlcProcessDataCollectForSfcEx : PlcInProgressBase
    {
        protected string StationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";

        /// <summary>超限明细在日志中最多展示条数（数据很多时仅展示前几条，避免日志过长）。</summary>
        private const int MaxOutOfRangeDetailLog = 10;

        public PlcProcessDataCollectForSfcEx(string groupName, string mesInterfaceName) : base(groupName, mesInterfaceName)
        {
        }

        public override void Execute(Group group)
        {
            base.Execute(group);
            // 流程信息（收到触发信号）→ 运行日志
            DbContext.InfoK("", "Log_OutStartSignal", 0, PlcGroup.GroupName);
            DbContext.InfoK(string.Empty, "Log_WritePlcOk", 0, PlcGroup.GroupName, WriteTag("In_Requestprocess", true));
            StringBuilder message = new StringBuilder();
            string sfc = string.Empty;
            var mesMgr = MesInterfaceManager.Instance;
            int resultCode = 30001;
            string productId = string.Empty;
            // ===== 分步耗时统计 =====
            var swTotal = Stopwatch.StartNew();
            long loadCfgMs = 0, collectMs = 0, saveMs = 0, uploadMs = 0;
            var groupTiming = new StringBuilder();   // 记录每个数据组上传耗时

            try
            {
                Tag sfcT = group.GetTag("SFC");
                if (sfcT == null)
                {
                    OnTagNullError("SFC", group.GroupName);
                    WriteTag("ResCode", resultCode);
                    return;
                }
                sfc = sfcT.Result.Value?.ToString();
                if (string.IsNullOrEmpty(sfc?.Trim()))
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutBindFail"));
                    WriteTag("ResCode", resultCode);
                    return;
                }

                List<object> pnInputs = new List<object> { sfc };
                List<object> pnOutput = mesMgr.Invoke(GetInterfaceName(group.GroupName, 1), pnInputs);

                if ((int)pnOutput[0] != 0)
                {
                    resultCode = (int)pnOutput[0];
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutGetPnFail", pnOutput[0], pnOutput[1]));
                    WriteTag("ResCode", resultCode);
                    return;
                }

                string pn = pnOutput[2].ToString();
                if (string.IsNullOrEmpty(pn))
                {
                    resultCode = 30001;
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutPackCodeEmpty"));
                    WriteTag("ResCode", resultCode);
                    return;
                }

                productId = sfc;
                DateTime batchTime = DateTime.Now;

                var mesConfigs = DbContext.GetConfigDb().Queryable<MesTagConfig>()
                    .Where(x => x.Pn == pn && x.GroupName == group.GroupName)
                    .ToList();
                loadCfgMs = swTotal.ElapsedMilliseconds;

                if (mesConfigs.Count == 0)
                {
                    resultCode = 30002;
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutPnNoConfig", pn));
                    WriteTag("ResCode", resultCode);
                    return;
                }

                // ===== 第一步：遍历变量、校验、收集参数（超限只记录，不中断）=====
                var collectSw = Stopwatch.StartNew();
                bool hasError = false;
                int errorCount = 0;
                var outOfRangeDetails = new StringBuilder();   // 超限明细（截断展示）
                var uploadGroups = mesConfigs.Where(x => x.IsUpload).GroupBy(x => x.DataGroup ?? "").ToList();
                var allUploadParams = new List<UploadData.UploadParameterItem>();
                var allLocalParams = new List<UploadData.UploadParameterItem>();
                // 仅用于本地 CSV 保存的 name/value 记录（不直接依赖具体 MES 接口类型）
                var csvRecords = new List<Tuple<string, string>>();

                foreach (var cfg in mesConfigs)
                {
                    Tag tag = group.GetTag(cfg.TagName);
                    if (tag == null)
                    {
                        message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagNotExist", cfg.TagName));
                        hasError = true;
                        continue;
                    }
                    if (tag.Result.Value == null)
                    {
                        message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagReadError", cfg.TagName));
                        hasError = true;
                        continue;
                    }

                    string valueStr = tag.Result.Value.ToString();
                    string dataGroup = cfg.DataGroup ?? "";

                    // 超限校验：记录具体值，超限项个数超过最大展示数后只计数、不再逐条追加明细
                    if (cfg.IsChecked)
                    {
                        if (float.TryParse(valueStr, out float value))
                        {
                            if (value < cfg.LowerLimit || value > cfg.UpperLimit)
                            {
                                hasError = true;
                                errorCount++;
                                if (errorCount <= MaxOutOfRangeDetailLog)
                                {
                                    outOfRangeDetails.Append(
                                        LogLocalizer.MessageInLogLanguage("Log_OutTagOutOfRangeValue", cfg.TagName, valueStr, cfg.LowerLimit, cfg.UpperLimit));
                                    outOfRangeDetails.Append(";");
                                }
                            }
                        }
                    }
                    if (cfg.IsUpload)
                    {
                        csvRecords.Add(Tuple.Create(cfg.MesName, valueStr));
                        allUploadParams.Add(new UploadData.UploadParameterItem
                        {
                            name = cfg.MesName,
                            type = ((ParameterDataType)cfg.MesDataType).ToString(),
                            value = valueStr,
                            upperLimit = cfg.UpperLimit,
                            lowerLimit = cfg.LowerLimit,
                            isCheck = cfg.IsChecked,
                            dataGroup = dataGroup
                        });
                    }
                    else
                    {
                        allLocalParams.Add(new UploadData.UploadParameterItem
                        {
                            name = cfg.MesName,
                            type = ((ParameterDataType)cfg.MesDataType).ToString(),
                            value = valueStr,
                            upperLimit = cfg.UpperLimit,
                            lowerLimit = cfg.LowerLimit,
                            isCheck = cfg.IsChecked,
                            dataGroup = dataGroup
                        });
                    }
                }
                collectSw.Stop();
                collectMs = collectSw.ElapsedMilliseconds;
                // 流程信息（遍历校验耗时）→ 运行日志；MES 日志只记接口调用本身
                DbContext.InfoK(productId, "Log_CollectTiming", 0, PlcGroup.GroupName, collectMs, mesConfigs.Count);

                // ===== 第二步：无论是否超限，都保存数据库 + 写 CSV =====
                var saveSw = Stopwatch.StartNew();
                SaveDataToDb(sfc, GetInterfaceSection(group.GroupName, 2), allUploadParams, allLocalParams, batchTime);
                SaveCsv(sfc, csvRecords);
                saveSw.Stop();
                saveMs = saveSw.ElapsedMilliseconds;

                // ===== 超限：仅存库、不传 MES =====
                if (hasError)
                {
                    resultCode = 30001;
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagOutOfRangeCount", errorCount, outOfRangeDetails.ToString()));
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutUploadSkippedOutOfRange"));
                }
                else
                {
                    // ===== 第三步：无超限，按数据组 A→B→C 串行上传 MES =====
                    var uploadSw = Stopwatch.StartNew();
                    int mesResultCode = 0;   // 汇总各数据组上传结果，保留首个非 0
                    int grpIndex = 0;
                    foreach (var grp in uploadGroups)
                    {
                        grpIndex++;
                        string grpKey = string.IsNullOrWhiteSpace(grp.Key) ? ("组" + grpIndex) : grp.Key;
                        var grpConfigs = grp.ToList();
                        var grpParamItems = new List<Tuple<string, string, int>>();
                        foreach (var cfg in grpConfigs)
                        {
                            Tag tag = group.GetTag(cfg.TagName);
                            if (tag?.Result.Value == null) continue;
                            grpParamItems.Add(Tuple.Create(cfg.MesName, tag.Result.Value.ToString(), cfg.MesDataType));
                        }
                        if (grpParamItems.Count == 0) continue;

                        var grpSw = Stopwatch.StartNew();
                        // 各接口入参结构不同，统一交给 BuildMesInputs 按接口契约组装：
                        //   MiBatchdataCollectForSfc → [ List<sfcObj> ]（参数挂在 sfcObj.parametricDataArray）
                        //   dataCollectForSfcEx 等   → [ sfc, List<参数类> ]
                        //   DataCollectForResourceInspectTask → [ List<参数类> ]（不带 sfc）
                        var inputs = mesMgr.BuildMesInputs(GetInterfaceName(group.GroupName, 2), productId, grpParamItems);
                        if (inputs == null)
                        {
                            grpSw.Stop();
                            message.Append(LogLocalizer.MessageInLogLanguage("Log_OutBuildParamFail", grpKey));
                            groupTiming.Append($"DataGroup[{grpKey}]:{grpSw.ElapsedMilliseconds}ms(建参失败);");
                            if (mesResultCode == 0) mesResultCode = 30001;
                            continue;
                        }
                        List<object> output = mesMgr.Invoke(GetInterfaceName(group.GroupName, 2), inputs);
                        grpSw.Stop();
                        if (output == null || output.Count < 2)
                        {
                            message.Append(LogLocalizer.MessageInLogLanguage("Log_OutUploadFail", grpKey, 30001, "MES 接口返回空"));
                            groupTiming.Append($"DataGroup[{grpKey}]:{grpSw.ElapsedMilliseconds}ms(返回空);");
                            if (mesResultCode == 0) mesResultCode = 30001;
                            continue;
                        }
                        groupTiming.Append($"DataGroup[{grpKey}]:{grpSw.ElapsedMilliseconds}ms - {(int)output[0]};");
                        if ((int)output[0] != 0)
                        {
                            if (mesResultCode == 0) mesResultCode = (int)output[0];   // 仅保留首个非 0
                            message.Append(LogLocalizer.MessageInLogLanguage("Log_OutUploadFail", grpKey, output[0], output[1]));
                        }
                    }
                    uploadSw.Stop();
                    uploadMs = uploadSw.ElapsedMilliseconds;
                    resultCode = mesResultCode;

                    if (resultCode == 0)
                        message.Append(LogLocalizer.MessageInLogLanguage("Log_OutUploadOk"));
                }

                // 流程信息（整体耗时统计）→ 运行日志（不是 MES 接口调用本身）
                DbContext.InfoK(productId, "Log_TotalTiming", resultCode, PlcGroup.GroupName,
                    loadCfgMs, collectMs, saveMs, uploadMs, swTotal.ElapsedMilliseconds, groupTiming.ToString());
            }
            catch (Exception ex)
            {
                message.Append(ex.Message);
            }
            finally
            {
                // F4：出站清除涂胶倒计时（R15：无论成功/失败/超限拦截，只要 Execute 走完就清除）
                // 清除前按当前时间算出本 Pack 见过的最大超时秒数，用于埋点统计超时出站率。
                // 未激活或 SFC 不一致时 GlueTimerState.Clear 内部静默返回，不会误清其它工位。
                try
                {
                    int overdueSeconds = 0;
                    if (GlueTimerState.IsActive)
                    {
                        int timeoutSeconds = GlueTimerState.TimeoutMinutes * 60;
                        double elapsed = (DateTime.Now - GlueTimerState.GlueStartTime).TotalSeconds;
                        overdueSeconds = Math.Max(0, (int)(elapsed - timeoutSeconds));
                    }
                    GlueTimerState.Clear(productId, overdueSeconds);
                }
                catch (Exception glueEx)
                {
                    try { DbContext.ErrorK(productId, "Log_GlueTimerClearFail", 9999, PlcGroup.GroupName, glueEx.Message); } catch { }
                }

                // 流程信息（写 PLC 回码/复位）→ 运行日志
                DbContext.InfoK(productId, "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("ResCode", resultCode));
                DbContext.InfoK(productId, "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("In_Requestprocess", false));
                // MES 日志：只记录本次 MES 接口调用的结果（成功 / 失败及错误码），不掺流程信息
                DbContext.MesInfo(productId, message.ToString(), resultCode, PlcGroup.GroupName);
            }
        }


        /// <summary>保存上传/本地参数入库（无论是否超限都会执行，保证超限数据也留痕）。
        /// 按数据组（DataGroup）分行存储：不同组别各存一行，无组别的组别为空。</summary>
        private void SaveDataToDb(string productId, string uploadInterfaceName,
            List<UploadData.UploadParameterItem> allUploadParams,
            List<UploadData.UploadParameterItem> allLocalParams, DateTime batchTime)
        {
            foreach (var grp in allUploadParams.GroupBy(p => p.dataGroup ?? ""))
            {
                DbContext.GetInstance().Insertable(new UploadData
                {
                    InterfaceName = uploadInterfaceName,
                    DataGroup = grp.Key,
                    StationName = StationName,
                    UploadDataValue = Newtonsoft.Json.JsonConvert.SerializeObject(grp.ToList()),
                    Time = batchTime,
                    SFC = productId
                }).AS("UploadData").ExecuteCommand();
            }

            foreach (var grp in allLocalParams.GroupBy(p => p.dataGroup ?? ""))
            {
                DbContext.GetInstance().Insertable(new UploadData
                {
                    InterfaceName = uploadInterfaceName,
                    DataGroup = grp.Key,
                    StationName = StationName,
                    UploadDataValue = Newtonsoft.Json.JsonConvert.SerializeObject(grp.ToList()),
                    Time = batchTime,
                    SFC = productId
                }).AS("LocalData").ExecuteCommand();
            }
        }

        /// <summary>写本地 CSV（分级目录：MESDATA\yyyy-MM\{SFC}_{时间戳}.csv）。</summary>
        private void SaveCsv(string sfc, List<Tuple<string, string>> csvRecords)
        {
            string filePath = GetMesDataSavePath();
            string monthFolder = DateTime.Now.ToString("yyyy-MM");
            filePath = Path.Combine(filePath, monthFolder);

            if (Directory.Exists(filePath) == false)
                Directory.CreateDirectory(filePath);
            string fullName = Path.Combine(filePath, $"{sfc}_{DateTime.Now:yyyyMMdd-HHmmssfff}.csv");
            using (FileStream fs = new FileStream(fullName, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
            using (StreamWriter swr = new StreamWriter(fs, new System.Text.UTF8Encoding(true)))
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(string.Join(",", csvRecords.Select(d => d.Item1))).Append("\r\n");
                sb.Append(string.Join(",", csvRecords.Select(d => d.Item2))).Append("\r\n");
                swr.WriteLine(sb.ToString());
            }
        }

        /// <summary>MES 上传数据本地保存路径：读取 SystemConfig 配置（可实时生效），缺省回退 D:\MESDATA。</summary>
        private static string GetMesDataSavePath()
        {
            try
            {
                var p = MPS.Common.SystemConfigManager.Instance.Config.LogSettings.MesDataPath;
                if (!string.IsNullOrWhiteSpace(p))
                    return p.Trim();
            }
            catch { }
            return @"D:\MESDATA";
        }
    }
}
