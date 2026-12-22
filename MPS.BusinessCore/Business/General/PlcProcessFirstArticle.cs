using MPS.Common;
using MPS.Common.AuthService.Model;
using MPS.Common.Models;
using MPS.Tool;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MPS.BusinessCore.Business
{
    /// <summary>
    /// 首件业务逻辑。
    /// 流程：收到 PLC 触发信号 → 生成首件码（sj + 日期）→ 按 PN 收集变量参数（含上下限校验）
    ///       → 落库 UploadData/LocalData + 保存 CSV → 调用 MES 数据采集接口上传首件数据
    ///       → 回写返回码并复位触发信号。
    /// MES 接口按调用顺序从业务配置取得（ConfigFile = 本 PLC 变量表名，Step = 1）。
    /// </summary>
    public class PlcProcessFirstArticle : PlcInProgressBase
    {
        protected string StationName = MPS.Common.SystemConfigManager.Instance?.Config?.StationSettings?.StationName ?? "";

        /// <summary>首件接口在业务配置中的调用顺序（Step）。</summary>
        private const int StepFirstArticle = 1;

        /// <summary>通用失败返回码（与既有业务类保持一致）。</summary>
        private const int ResultCodeFail = 30001;

        /// <summary>超限明细在日志中最多展示条数。</summary>
        private const int MaxOutOfRangeDetailLog = 10;

        public PlcProcessFirstArticle(string groupName, string mesInterfaceName) : base(groupName, mesInterfaceName)
        {
        }

        public override void Execute(Group group)
        {
            base.Execute(group);
            // 流程信息（收到触发信号）→ 运行日志
            DbContext.InfoK("", "Log_FirstArticleStart", 0, PlcGroup.GroupName);
            DbContext.InfoK("", "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("In_Requestprocess", true));

            int resultCode = ResultCodeFail;
            string productId = string.Empty;
            var message = new StringBuilder();

            try
            {
                // ===== 1. 生成首件码（沿用老系统规则：sj + 日期）=====
                string firstArticleSfc = "sj" + DateTime.Now.ToString("yyyy-MM-dd");
                productId = firstArticleSfc;
                message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleSfc", firstArticleSfc) + ";");

                // ===== 2. 读取 PN 并校验 =====
                Tag pnTag = group.GetTag("PN");
                if (pnTag == null)
                {
                    OnTagNullError("PN", group.GroupName);
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagNotExist", "PN"));
                    return;
                }

                string pn = pnTag.Result?.Value?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(pn))
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleNoPn"));
                    return;
                }

                // ===== 3. 按调用顺序取首件接口 =====
                string interfaceName = GetInterfaceName(group.GroupName, StepFirstArticle);
                if (string.IsNullOrWhiteSpace(interfaceName))
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleNoIf", group.GroupName, StepFirstArticle));
                    return;
                }

                // ===== 4. 读取该 PN + 工位下的变量配置 =====
                DateTime batchTime = DateTime.Now;
                var mesConfigs = DbContext.GetConfigDb().Queryable<MesTagConfig>()
                    .Where(x => x.Pn == pn && x.GroupName == group.GroupName)
                    .ToList();

                if (mesConfigs.Count == 0)
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleNoCfg", pn, group.GroupName));
                    return;
                }

                // ===== 5. 遍历变量：上下限校验 + 收集上传/本地参数 =====
                bool hasError = false;
                int errorCount = 0;
                var outOfRangeDetails = new StringBuilder();
                var allUploadParams = new List<UploadData.UploadParameterItem>();
                var allLocalParams = new List<UploadData.UploadParameterItem>();
                var csvRecords = new List<Tuple<string, string>>();

                foreach (var cfg in mesConfigs)
                {
                    Tag tag = group.GetTag(cfg.TagName);
                    if (tag == null)
                    {
                        message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagNotExist", cfg.TagName) + ";");
                        hasError = true;
                        continue;
                    }
                    if (tag.Result?.Value == null)
                    {
                        message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagReadError", cfg.TagName) + ";");
                        hasError = true;
                        continue;
                    }

                    string valueStr = tag.Result.Value.ToString();
                    string dataGroup = cfg.DataGroup ?? "";

                    // 上下限校验：超限只记录明细，不中断采集（与数据采集类保持一致）
                    if (cfg.IsChecked && float.TryParse(valueStr, out float value))
                    {
                        if (value < cfg.LowerLimit || value > cfg.UpperLimit)
                        {
                            hasError = true;
                            errorCount++;
                            if (errorCount <= MaxOutOfRangeDetailLog)
                            {
                                outOfRangeDetails.Append(
                                    LogLocalizer.MessageInLogLanguage("Log_OutTagOutOfRangeValue",
                                        cfg.TagName, valueStr, cfg.LowerLimit, cfg.UpperLimit) + ";");
                            }
                        }
                    }

                    var item = new UploadData.UploadParameterItem
                    {
                        name = cfg.MesName,
                        type = ((ParameterDataType)cfg.MesDataType).ToString(),
                        value = valueStr,
                        upperLimit = cfg.UpperLimit,
                        lowerLimit = cfg.LowerLimit,
                        isCheck = cfg.IsChecked,
                        dataGroup = dataGroup
                    };

                    if (cfg.IsUpload)
                    {
                        csvRecords.Add(Tuple.Create(cfg.MesName, valueStr));
                        allUploadParams.Add(item);
                    }
                    else
                    {
                        allLocalParams.Add(item);
                    }
                }

                if (errorCount > 0)
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_OutTagOutOfRangeCount", errorCount, outOfRangeDetails.ToString()));
                }

                // ===== 6. 落库：按数据组分行存储（无论是否超限都留痕）=====
                SaveDataToDb(firstArticleSfc, GetInterfaceSection(group.GroupName, StepFirstArticle),
                    allUploadParams, allLocalParams, batchTime);

                // ===== 7. 保存首件 CSV =====
                SaveCsv(firstArticleSfc, csvRecords);

                // 本地校验失败（超限）不传 MES，直接回写失败码
                if (hasError)
                {
                    resultCode = ResultCodeFail;
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleOver"));
                    return;
                }

                // ===== 8. 组装入参并调用 MES 首件接口 =====
                // 各接口入参结构不同：DataCollectForResourceInspectTask 只吃参数列表、不带 sfc；
                // dataCollectForSfcEx 需要 [sfc, 参数列表]；MiBatchdataCollectForSfc 需要 List<sfcObj>。
                // 统一交给 BuildMesInputs 按接口契约组装，业务侧不再自行拼装。
                var mesMgr = MesInterfaceManager.Instance;
                var paramItems = allUploadParams
                    .Select(p => Tuple.Create(p.name, p.value, (int)(ParameterDataType)Enum.Parse(typeof(ParameterDataType), p.type, true)))
                    .ToList();

                var inputs = mesMgr.BuildMesInputs(interfaceName, firstArticleSfc, paramItems);
                if (inputs == null)
                {
                    resultCode = ResultCodeFail;
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_BuildParamFail", interfaceName));
                    return;
                }

                List<object> output = mesMgr.Invoke(interfaceName, inputs);

                if (output == null || output.Count < 2)
                {
                    resultCode = ResultCodeFail;
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_MesReturnEmpty", interfaceName));
                    return;
                }

                resultCode = (int)output[0];
                if (resultCode == 0)
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleOk", interfaceName));
                }
                else
                {
                    message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleFail", interfaceName, output[0], output[1]));
                }
            }
            catch (Exception ex)
            {
                resultCode = ResultCodeFail;
                message.Append(LogLocalizer.MessageInLogLanguage("Log_FirstArticleExc", ex.Message));
            }
            finally
            {
                // 回写返回码 + 复位触发信号，并记录日志
                DbContext.InfoK(productId, "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("ResCode", resultCode));
                DbContext.InfoK(productId, "Log_WritePlcVariableOk", 0, PlcGroup.GroupName, WriteTag("In_Requestprocess", false));
                // MES 日志：只记录本次 MES 接口调用结果
                DbContext.MesInfo(productId, message.ToString(), resultCode, PlcGroup.GroupName);
            }
        }

        /// <summary>
        /// 保存上传/本地参数入库，按数据组（DataGroup）分行存储；无组别的组别字段留空。
        /// </summary>
        private void SaveDataToDb(string productId, string uploadInterfaceName,
            List<UploadData.UploadParameterItem> allUploadParams,
            List<UploadData.UploadParameterItem> allLocalParams, DateTime batchTime)
        {
            // 生产数据（UploadData/LocalData）走共享库
            var db = DbContext.GetInstance();

            foreach (var grp in allUploadParams.GroupBy(p => p.dataGroup ?? ""))
            {
                db.Insertable(new UploadData
                {
                    InterfaceName = uploadInterfaceName,
                    DataGroup = grp.Key,
                    StationName = StationName,
                    UploadDataValue = JsonConvert.SerializeObject(grp.ToList()),
                    Time = batchTime,
                    SFC = productId
                }).AS("UploadData").ExecuteCommand();
            }

            foreach (var grp in allLocalParams.GroupBy(p => p.dataGroup ?? ""))
            {
                db.Insertable(new UploadData
                {
                    InterfaceName = uploadInterfaceName,
                    DataGroup = grp.Key,
                    StationName = StationName,
                    UploadDataValue = JsonConvert.SerializeObject(grp.ToList()),
                    Time = batchTime,
                    SFC = productId
                }).AS("LocalData").ExecuteCommand();
            }
        }

        /// <summary>
        /// 保存首件采集数据到 CSV：{MES数据路径}\SFC\{首件码}\yyyy-MM-dd HHmmss.csv
        /// 表头为参数名，下一行为参数值。
        /// </summary>
        private void SaveCsv(string productId, List<Tuple<string, string>> records)
        {
            try
            {
                if (records == null || records.Count == 0) return;

                string baseDir = MPS.Common.SystemConfigManager.Instance?.Config?.LogSettings?.MesDataPath;
                if (string.IsNullOrWhiteSpace(baseDir)) baseDir = @"D:\MESDATA";

                string sfcDir = Path.Combine(baseDir, "SFC", productId);
                if (!Directory.Exists(sfcDir))
                    Directory.CreateDirectory(sfcDir);

                string fullName = Path.Combine(sfcDir, $"{DateTime.Now:yyyy-MM-dd HHmmss}.csv");
                var sb = new StringBuilder();
                sb.Append(string.Join(",", records.Select(r => r.Item1))).Append("\r\n");
                sb.Append(string.Join(",", records.Select(r => r.Item2))).Append("\r\n");

                using (var fs = new FileStream(fullName, FileMode.Create, FileAccess.Write, FileShare.Read))
                using (var sw = new StreamWriter(fs, new UTF8Encoding(true)))
                {
                    sw.Write(sb.ToString());
                }
            }
            catch (Exception ex)
            {
                // CSV 保存失败不影响主流程，仅记运行日志
                DbContext.InfoK(productId, "Log_FirstArticleCsvErr", 0, PlcGroup.GroupName, ex.Message);
            }
        }
    }
}
