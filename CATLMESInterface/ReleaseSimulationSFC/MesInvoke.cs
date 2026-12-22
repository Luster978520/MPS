using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using System.Net;
using System.Configuration;
using System.Threading;
using System.IO;

namespace ReleaseSimulationSFC
{
    public class MesInvoke : MesInvokeBase
    {
        public string SectionNamePath;
        public StringBuilder Strb_Log { get; private set; }
        public MesInvoke(string configfile, string SectionName, string interfaceName, string paramsConfigFile = "") : base(configfile, SectionName, interfaceName, paramsConfigFile)
        {
            Model = new MesDataModel(configfile, SectionName);
            TxtFile.ExistsPath(SectionName);
            SectionNamePath = SectionName;
        }
        public override List<object> GetResult(List<object> objs)
        {
            string modCode = string.Empty;
            Strb_Log = new StringBuilder();
            int qty = 0;
            string PN = string.Empty;
            if (objs != null && objs.Count == 2)
            {
                qty = int.Parse(objs[0].ToString());
                PN = objs[1].ToString();
            }
            else
            {
                txtFile.WriteFile(SectionNamePath, "Invalid input params");
                return null;
            }
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;

            int retCode = 111;
            string errMsg = string.Empty;
            List<string> sfcs = new List<string>();
            for (int i = 0; i < qty; i++)
            {
                sfcs.Add(string.Empty);
            }
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("sfcPN:").Append(",").Append(PN).Append("\r\n");
                Strb_Log.Append("上传参数:").Append(",").Append("sfcPN:").Append(",").Append("\r\n");
                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");
                for (int i = 0; i < qty; i++)
                {

                    sfcs[i] = SfcGenerator.GenerateSFC(model.OperationField, PN);
                    Strb_Log.Append("模组号:").Append(sfcs[i]).Append(",");
                }
                Strb_Log.Append("\r\n");
                retCode = 0;
            }
            catch (WebException ex)
            {
                retCode = 221;
                errMsg = ex.Message;
            }
            catch (Exception ex)
            {
                retCode = 231;
                errMsg = ex.Message;
            }
            finally
            {
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append("SFC").Append(sfcs[0]).Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);
                ReturnResult.Add(sfcs);
            }
            try
            {
                txtFile.WriteFile(SectionNamePath, Strb_Log.ToString());
            }
            catch (Exception)
            {
                throw;
            }
            return ReturnResult;
        }

        public override List<object> GetResultSimulation(List<object> objs)
        {
            string modCode = string.Empty;
            Strb_Log = new StringBuilder();
            int qty = 0;
            string PN = string.Empty;
            if (objs != null && objs.Count == 2)
            {
                qty = int.Parse(objs[0].ToString());
                PN = objs[1].ToString();
            }
            else
            {
                txtFile.WriteFile(SectionNamePath, "Invalid input params");
                return null;
            }
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;

            int retCode = 111;
            string errMsg = string.Empty;
            List<string> sfcs = new List<string>();
            for (int i = 0; i < qty; i++)
            {
                sfcs.Add(string.Empty);
            }
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("sfcPN:").Append(",").Append(PN).Append("\r\n");
                Strb_Log.Append("上传参数:").Append(",").Append("sfcPN:").Append(",").Append("\r\n");
                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");
                for (int i = 0; i < qty; i++)
                {

                    sfcs[i] = SfcGenerator.GenerateSFC(model.OperationField, PN);
                    Strb_Log.Append("模组号:").Append(sfcs[i]).Append(",");
                }
                Strb_Log.Append("\r\n");
                retCode = 0;
            }
            catch (WebException ex)
            {
                retCode = 221;
                errMsg = ex.Message;
            }
            catch (Exception ex)
            {
                retCode = 231;
                errMsg = ex.Message;
            }
            finally
            {
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append("SFC").Append(sfcs[0]).Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);
                ReturnResult.Add(sfcs);
            }
            try
            {
                txtFile.WriteFile(SectionNamePath, Strb_Log.ToString());
            }
            catch (Exception)
            {
                throw;
            }
            return ReturnResult;
        }
    }

    public class SfcGenerator
    {
        private static readonly string _counterDir = "sfc_counters";
        private static readonly object _instanceLock = new object();

        public static string GenerateSFC(string operationField, string pn)
        {
            string today = DateTime.Now.ToString("yyMMdd");
            int seq = GetNextSequence(today);

            return string.Format("{0}{1}{2}{3:D5}",
                (operationField ?? "0")[0],
                (pn ?? "000000000000").PadRight(12, '0').Substring(0, 12),
                today,
                seq);
        }

        private static int GetNextSequence(string dateStr)
        {
            string filePath = Path.Combine(_counterDir, $"sfc_seq_{dateStr}.dat");
            Directory.CreateDirectory(_counterDir);

            lock (_instanceLock)
            {
                // 文件锁防止多实例冲突
                using (var lockFile = new FileStream(filePath + ".lock",
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    int current = 0;
                    if (File.Exists(filePath))
                    {
                        int.TryParse(File.ReadAllText(filePath, System.Text.Encoding.UTF8), out current);
                    }

                    current++;
                    if (current > 99999)
                    {
                        throw new Exception($"{dateStr} 当天序号已用尽（超过99999）");
                    }

                    File.WriteAllText(filePath, current.ToString(), System.Text.Encoding.UTF8);
                    return current;
                }
            }
        }
    }
}
