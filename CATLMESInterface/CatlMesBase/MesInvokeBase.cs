using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NLog;

namespace CatlMesBase
{
    public class MesInvokeBase:IMesInterface
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        protected TxtFile txtFile;
        public string ConfigFileName { get; protected set; }
        public string SectionName { get; protected set; }

        public string InterfaceName { get; protected set; }
        public string ParamsConfigFile { get; protected set; }
        public MesModel Model { get; protected set; }
        public List<KeyValuePair<string, string>> paramsDic;

        private static readonly object _migrateLock = new object();
        private static HashSet<string> _migratedFiles = new HashSet<string>();

        /// <summary>
        /// 全局 MESLOG 写盘根路径（由上层 SystemConfig 配置注入，覆盖默认 D:\MESLOG）。
        /// </summary>
        public static string ConfiguredMesLogPath { get; set; }

        public MesInvokeBase(string configfile, string SectionName, string interfaceName, string paramsConfigFile = "")
        {
            this.ConfigFileName = configfile;
            this.SectionName = SectionName;
            this.InterfaceName = interfaceName;
            string logPath = string.IsNullOrWhiteSpace(ConfiguredMesLogPath)
                ? "D:\\MESLOG"
                : ConfiguredMesLogPath;
            txtFile = new TxtFile(logPath);
            if (string.IsNullOrEmpty(paramsConfigFile))
            {
                
            }
            else
            {
                paramsDic = new List<KeyValuePair<string, string>>();
                //read key value paries form configfile
            }

            EncryptPlaintextPasswords(configfile);

            //读取配置信息
            this.Model = new MesModel(configfile,SectionName);
            Model.ReadConfig();
        }

        /// <summary>
        /// 扫描 INI 文件所有 section 中的 password 字段，明文加密，已加密跳过。
        /// 每个文件只执行一次。
        /// </summary>
        private void EncryptPlaintextPasswords(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !System.IO.File.Exists(filePath))
                return;

            lock (_migrateLock)
            {
                if (_migratedFiles.Contains(filePath))
                    return;
                _migratedFiles.Add(filePath);
            }

            try
            {
                string[] sections = IniFileHelper.ReadSections(filePath);
                if (sections == null) return;

                foreach (var section in sections)
                {
                    string[] keys = IniFileHelper.ReadKeys(section, filePath);
                    if (keys == null) continue;

                    foreach (var key in keys)
                    {
                        if (!IniFileHelper.IsSensitiveKey(key)) continue;

                        // ReadValue 对 PassWord 会解密返回明文；WriteValue 对明文会自动加密写回
                        string value = IniFileHelper.ReadValue(section, key, filePath);
                        if (!string.IsNullOrEmpty(value) && !SecureConfigHelper.IsEncrypted(value))
                        {
                            IniFileHelper.WriteValue(section, key, value, filePath);
                            logger.Info($"已加密 [{section}].{key}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, $"EncryptPlaintextPasswords failed: {filePath}");
            }
        }

        public Dictionary<string, object> GetConfigValues()
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            //通过反射读取model的全部属性
            string[] keys = IniFileHelper.ReadKeys(SectionName,ConfigFileName);
            foreach (var item in keys)
            {
                object value = IniFileHelper.ReadValue(SectionName,item,ConfigFileName);
                result.Add(item, value);
            }
            return result;
        }
        public void SetConfigValue(string key, object value)
        {
            IniFileHelper.WriteValue(SectionName, key, value.ToString(), ConfigFileName);
        }
        public virtual List<object> GetResult(List<object> objs)
        {
            throw new NotImplementedException();
        }

        public virtual List<object> GetResultSimulation(List<object> objs)
        {
            // 默认模拟实现：未在子类覆盖时，返回与成功校验一致的通用模拟结果，
            // 避免抛 NotImplementedException 导致 MES 离线模拟崩溃。
            try
            {
                var returnResult = new List<object>
                {
                    0,
                    "校验成功(模拟)",
                    objs != null && objs.Count > 0 ? objs[0] : "",
                    null
                };
                return returnResult;
            }
            catch
            {
                return new List<object> { 0, "校验成功(模拟)" };
            }
        }

        /// <summary>
        /// 统一模拟结果判定（与 MesInterfaceManager.NgRolled 一致）：
        ///  直接读取 SystemConfig.json 的 "MesSimulationNgRate"（0-100 NG 率，界面系统配置写入）：
        ///   - rate<=0   ：恒成功
        ///   - rate>=100 ：恒失败
        ///   - 其他       ：按 NG 率随机
        /// 返回 (code, msg)。
        /// </summary>
        protected static (int code, string msg) SimulateVerdict()
        {
            try
            {
                double rate = ReadMesSimulationNgRateFromSystemConfig();
                if (rate <= 0)
                    return (0, "模拟OK");
                if (rate >= 100)
                    return (1, "模拟NG");
                Random n1 = new Random();
                int roll = n1.Next(0, 100);
                return roll < (int)rate ? (1, "随机模拟NG") : (0, "随机模拟OK");
            }
            catch
            {
                return (0, "模拟OK");
            }
        }

        /// <summary>
        /// 从 &lt;BaseDirectory&gt;\Config\SystemConfig.json 读取 "MesSimulationNgRate"（界面系统配置写入）。
        /// 读取失败或字段缺失返回 0。
        /// </summary>
        private static double ReadMesSimulationNgRateFromSystemConfig()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string path = System.IO.Path.Combine(baseDir, "Config", "SystemConfig.json");
                if (!System.IO.File.Exists(path))
                    return 0;

                string json = System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8);
                var obj = Newtonsoft.Json.Linq.JObject.Parse(json);
                var token = obj["MesSimulationNgRate"];
                if (token == null)
                    return 0;

                double rate;
                if (double.TryParse(token.ToString(), out rate))
                    return rate;
                return 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>写模拟日志（若 txtFile 为空则静默）。</summary>
        protected void WriteSimLog(string section, string content)
        {
            try
            {
                if (txtFile != null)
                    txtFile.WriteFile(section, content);
            }
            catch { }
        }

    }
}
