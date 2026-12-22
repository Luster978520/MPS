using System;
using System.Collections.Generic;

namespace MPS.Common.Models
{
    public class SystemConfig
    {
        /// <summary>界面语言（如 zh-CN / en-US），存 SystemConfig.json。</summary>
        public string Language { get; set; } = "zh-CN";

        /// <summary>登录权限来源：local=本地用户，MHR=MHR 刷卡用户。存 SystemConfig.json。</summary>
        public string AuthSource { get; set; } = "local";

        /// <summary>MES 仿真 NG 率（0-100，%）。存 SystemConfig.json。</summary>
        public double MesSimulationNgRate { get; set; } = 0;

        public LogSettings LogSettings { get; set; } = new LogSettings();
        public UserSettings UserSettings { get; set; } = new UserSettings();
        public StationSettings StationSettings { get; set; } = new StationSettings();
        public DatabaseSettings DatabaseSettings { get; set; } = new DatabaseSettings();
        public ShiftSettings ShiftSettings { get; set; } = new ShiftSettings();
        public List<BusinessConfigRow> BusinessConfigs { get; set; } = new List<BusinessConfigRow>();
    }

    public class LogSettings
    {
        public int MesLogRetentionDays { get; set; } = 30;
        public int RunLogRetentionDays { get; set; } = 90;
        public string MesLogPath { get; set; } = @"D:\MESLOG";
        /// <summary>运行日志路径（NLog run/mes/error 所在目录）。默认 D:\MPSlog。</summary>
        public string RunLogPath { get; set; } = @"D:\MPSlog";
        /// <summary>MES 上传数据本地保存路径（CSV 文件落盘目录）。</summary>
        public string MesDataPath { get; set; } = @"D:\MESDATA";
        /// <summary>
        /// MESLOG 报文落盘方向。
        ///   Vertical（默认）：纵向，一次接口调用的多行明细依次追加（原模式）。
        ///   Horizontal     ：横向，首行写表头，之后每次接口调用追加一行。
        /// </summary>
        public string MesLogLayout { get; set; } = "Vertical";
        /// <summary>日志文件语言（zh-CN / en-US / es / id / hu / de）。日志落盘用该语言渲染 key 文本；默认 zh-CN。</summary>
        public string LogFileLanguage { get; set; } = "zh-CN";
    }

    public class UserSettings
    {
        public int AutoLogoutSeconds { get; set; } = 180;
    }

    public class StationSettings
    {
        public string StationName { get; set; } = "A";

        /// <summary>允许运行本程序的电脑 IP（远程IP启动防呆）。为空表示不校验。</summary>
        public string AllowedIP { get; set; } = "";

        /// <summary>
        /// 全局 PLC 通信协议：SIEMENSS7(libnodave，默认) / SIEMENSS7PLUS(S7.Net Plus)。
        /// 优先级高于变量表单条 Protocol 配置，用于一键切换所有变量的连接方式。
        /// </summary>
        public string PlcProtocol { get; set; } = "SIEMENSS7";

        /// <summary>
        /// 本工位启用的专用页面 Key 列表（默认页面不需要列，始终启用）。
        /// 取值来自 <c>LayoutRegistry</c> 登记表，大小写不敏感，重复自动去重；重启生效。
        /// 由系统设置页勾选写入；人工编辑 SystemConfig.json 作为兜底路径。
        /// </summary>
        public List<string> EnabledPages { get; set; } = new List<string>();
    }

    public class DatabaseSettings
    {
        /// <summary>实时数据保留天数（实时表保留天数；超期迁往历史表）。</summary>
        public int DataRetentionDays { get; set; } = 30;
        /// <summary>定时清理时间点（一天中的分钟数，0-1439，默认 120 = 02:00）。</summary>
        public int CleanupMinute { get; set; } = 120;
        public string BackupPath { get; set; } = @"F:\DatabaseBackup";
        /// <summary>实时数据迁移至历史数据天数：实时表最老记录超过该天数时触发迁移（默认60天）。</summary>
        public int MigrateTriggerDays { get; set; } = 60;
        /// <summary>历史数据删除触发天数：历史表最老记录超过该天数时触发删除（默认120天 ≈ 4个月）。</summary>
        public int DeleteTriggerDays { get; set; } = 120;
        /// <summary>历史数据保留天数：删除只删历史表中超过该天数的数据（默认90天 ≈ 3个月）。</summary>
        public int ColdRetentionDays { get; set; } = 90;
        /// <summary>
        /// 操作日志（u_operation_log）保留天数，默认 90 天。
        /// 超期部分在每日维护时先导出到导出路径、校验行数通过后才删除。
        /// 小于等于 0 表示不清理，操作日志永久保留。
        /// </summary>
        public int OperationLogRetentionDays { get; set; } = 90;
        /// <summary>删除前的数据导出落盘路径（备份导出）。</summary>
        public string ExportPath { get; set; } = @"F:\DatabaseBackup\Export";
        /// <summary>
        /// 多节点共库时的维护任务租约时长（分钟）。执行期间由心跳持续续租，
        /// 因此该值只影响「节点崩溃后多久由其他节点接管」，默认 30 分钟。
        /// </summary>
        public int MaintenanceLeaseMinutes { get; set; } = 30;
        /// <summary>维护任务心跳间隔（分钟），需明显小于租约时长，默认 5 分钟。</summary>
        public int MaintenanceHeartbeatMinutes { get; set; } = 5;
    }

    public class ShiftSettings
    {
        public string MorningShiftStart { get; set; } = "08:00";
        public string EveningShiftStart { get; set; } = "20:00";
    }

    public class BusinessConfigRow
    {
        public string ConfigFile { get; set; }
        public string MesInterfaceLib { get; set; }
        public string BusinessType { get; set; }
        public string FunctionName { get; set; }
        /// <summary>调用顺序（1-10），业务类用 GetInterfaceName(step) 按序号取接口名。未选择时为 null。</summary>
        public int? Step { get; set; }
        /// <summary>
        /// MESCFG.ini 中的 section 名：MesInterfaceLib + "_" + FunctionName，全局唯一且稳定。
        /// 不调用 MES 的配置行（两列都为空）返回空字符串：该行没有 MES 段，
        /// 调用方必须跳过空值，不能拿 "_" 去查/建段。
        /// </summary>
        public string SectionName =>
            (string.IsNullOrWhiteSpace(MesInterfaceLib) || string.IsNullOrWhiteSpace(FunctionName))
                ? ""
                : MesInterfaceLib + "_" + FunctionName;
    }
}
