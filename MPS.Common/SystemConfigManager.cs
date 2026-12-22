using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using MPS.Common.Models;

namespace MPS.Common
{
    public class SystemConfigManager
    {
        private static SystemConfigManager _instance;
        private static readonly object _lock = new object();
        private SystemConfig _config;
        private readonly string _configPath;
        private readonly string _configDir;
        private readonly string _oldBizConfigPath;
        private readonly string _oldMesConfigPath;

        public static SystemConfigManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new SystemConfigManager();
                        }
                    }
                }
                return _instance;
            }
        }

        public SystemConfig Config => _config;

        private SystemConfigManager()
        {
            _configDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config");
            _configPath = Path.Combine(_configDir, "SystemConfig.json");
            _oldBizConfigPath = Path.Combine(_configDir, "BusinessConfig.json");
            _oldMesConfigPath = Path.Combine(_configDir, "MesInterfaces.json");
            Load();
        }

        public void Load()
        {
            try
            {
                if (!Directory.Exists(_configDir))
                    Directory.CreateDirectory(_configDir);

                if (File.Exists(_configPath))
                {
                    string json = File.ReadAllText(_configPath, Encoding.UTF8);
                    _config = JsonConvert.DeserializeObject<SystemConfig>(json) ?? CreateDefault();
                }
                else
                {
                    _config = CreateDefault();
                    MigrateOldConfigs();
                    Save();
                }
            }
            catch
            {
                _config = CreateDefault();
                try { Save(); } catch { }
            }

            if (_config.BusinessConfigs == null)
                _config.BusinessConfigs = new List<BusinessConfigRow>();

            // 兼容旧配置文件：属性默认值只在 JSON 里缺字段时生效，
            // 若字段存在但值为空字符串（如 RunLogPath=""），反序列化会覆盖掉默认值，
            // 导致界面显示空、保存时被校验拦住。这里统一补默认，并回写文件让界面显示一致。
            if (_config.LogSettings == null)
                _config.LogSettings = new LogSettings();

            bool needsBackfill = false;
            if (string.IsNullOrWhiteSpace(_config.LogSettings.MesLogPath))
            {
                _config.LogSettings.MesLogPath = @"D:\MESLOG";
                needsBackfill = true;
            }
            if (string.IsNullOrWhiteSpace(_config.LogSettings.RunLogPath))
            {
                _config.LogSettings.RunLogPath = @"D:\MPSlog";
                needsBackfill = true;
            }
            if (string.IsNullOrWhiteSpace(_config.LogSettings.MesDataPath))
            {
                _config.LogSettings.MesDataPath = @"D:\MESDATA";
                needsBackfill = true;
            }

            // 工位界面布局：兼容旧配置（无 StationSettings 节点或 EnabledPages 字段缺失/null）。
            // 两者都必须判断：旧文件可能整段缺少 StationSettings，只补 EnabledPages 会空引用。
            if (_config.StationSettings == null)
            {
                _config.StationSettings = new StationSettings();
                needsBackfill = true;
            }
            if (_config.StationSettings.EnabledPages == null)
            {
                _config.StationSettings.EnabledPages = new List<string>();
                needsBackfill = true;
            }

            if (needsBackfill)
            {
                try { Save(); } catch { }
            }
        }

        private void MigrateOldConfigs()
        {
            try
            {
                var mesDict = new Dictionary<string, dynamic>();

                if (File.Exists(_oldMesConfigPath))
                {
                    string mesJson = File.ReadAllText(_oldMesConfigPath, Encoding.UTF8);
                    dynamic mesData = JsonConvert.DeserializeObject(mesJson);
                    if (mesData != null && mesData.Interfaces != null)
                    {
                        foreach (var item in mesData.Interfaces)
                        {
                            string name = (string)item.InterfaceName;
                            mesDict[name] = item;
                        }
                    }
                }

                if (File.Exists(_oldBizConfigPath))
                {
                    string bizJson = File.ReadAllText(_oldBizConfigPath, Encoding.UTF8);
                    dynamic bizData = JsonConvert.DeserializeObject(bizJson);
                    if (bizData != null && bizData.GroupMappings != null)
                    {
                        foreach (var item in bizData.GroupMappings)
                        {
                            string mesInterface = (string)item.MesInterface;
                            string configFile = (string)item.ConfigFile;
                            string businessType = (string)item.BusinessType;

                            string lib = "";
                            string funcName = mesInterface;
                            string desc = "";

                            if (mesDict.TryGetValue(mesInterface, out dynamic mesItem))
                            {
                                lib = (string)mesItem.ClassName;
                                string ifaceName = (string)mesItem.InterfaceName;
                                if (ifaceName.Contains("_"))
                                {
                                    var parts = ifaceName.Split(new[] { '_' }, 2, StringSplitOptions.None);
                                    funcName = parts[0];
                                    desc = parts.Length > 1 ? parts[1] : "";
                                }
                            }

                            _config.BusinessConfigs.Add(new BusinessConfigRow
                            {
                                ConfigFile = configFile,
                                MesInterfaceLib = lib,
                                BusinessType = businessType,
                                FunctionName = funcName,
                                Step = null
                            });
                        }
                    }
                }
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(_configDir))
                    Directory.CreateDirectory(_configDir);
                string json = JsonConvert.SerializeObject(_config, Formatting.Indented);
                File.WriteAllText(_configPath, json, new UTF8Encoding(true));
            }
            catch (Exception) { }
        }

        public bool TrySave(out string error)
        {
            try
            {
                Save();
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private SystemConfig CreateDefault()
        {
            return new SystemConfig();
        }
    }
}
