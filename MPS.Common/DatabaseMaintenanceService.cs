using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SqlSugar;
using MPS.Common.Models;

namespace MPS.Common
{
    public static class DatabaseMaintenanceService
    {
        // 日志统一经 DbContext 落盘，以确保严格分流：
        // 迁移/删除/备份属流程信息走运行日志，失败走错误日志。
        private static readonly object _lock = new object();

        #region 常量与表名

        /// <summary>实时表（近期生产数据）表名。</summary>
        private const string LiveUpload = "UploadData";
        private const string LiveLocal = "LocalData";
        /// <summary>历史表（归档数据）表名。</summary>
        private const string HistoryUpload = "uploaddata_history";
        private const string HistoryLocal = "localdata_history";
        /// <summary>生产数据实体上的时间列名。</summary>
        private const string TimeColumn = "Time";
        /// <summary>操作日志表名（表内时间列为 CreateTime）。</summary>
        private const string OperationLogTable = "u_operation_log";
        /// <summary>操作日志表的时间列名。</summary>
        private const string OperationLogTimeColumn = "CreateTime";
        /// <summary>生产数据实体上的工位列名。</summary>
        private const string StationColumn = "StationName";

        /// <summary>
        /// 允许参与维护的表白名单（防止非法表名进入动态查询）。
        /// 键为实际表名，值为底层实体类型（历史表与实时表同构）。
        /// </summary>
        private static readonly Dictionary<string, Type> AllowedTables = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
        {
            { LiveUpload, typeof(UploadData) },
            { LiveLocal, typeof(UploadData) },
            { HistoryUpload, typeof(UploadData) },
            { HistoryLocal, typeof(UploadData) },
            // 操作日志只参与「超期导出后删除」，不参与迁移
            { OperationLogTable, typeof(MPS.Common.AuthService.Model.UserOperationLog) },
        };

        private static bool IsAllowedTable(string table)
            => !string.IsNullOrWhiteSpace(table) && AllowedTables.ContainsKey(table);

        #endregion

        #region 手动备份（整库导出，不删数据）

        /// <summary>
        /// 手动备份：把整个数据库完整导出为 SQL 文本，<b>不删除任何数据</b>。
        /// 备份范围：
        ///  · 共享业务库（GetInstance）：UploadData / LocalData / 历史表 / u_operation_log 等全部表；
        ///  · 本地配置库（GetConfigDb）：账号、菜单、权限、标签配置等全部表。
        ///    若未配置独立配置库（单库模式），两库其实是同一个库，只备份一次。
        /// 不依赖各库自己的备份工具（SqlSugar 的 BackupDataBase 在 PostgreSQL 下未实现），
        /// 逐表分批导出，MySQL / PostgreSQL / SQL Server 同一份代码。
        /// 与「自动维护」的区别：自动维护是「导出超期数据后删除」，手动备份只导出、不删。
        /// </summary>
        /// <param name="progress">进度回调：0-100，按已完成表数与当前表内进度折算。</param>
        public static bool BackupDatabase(out string result, IProgress<int?> progress = null,
            CancellationToken token = default(CancellationToken))
        {
            result = "";
            lock (_lock)
            {
                try
                {
                    token.ThrowIfCancellationRequested();

                    // 目录不可用时立即失败：此时还没读任何数据，提示要讲清楚
                    string backupDir;
                    try
                    {
                        backupDir = GetBackupDir();
                    }
                    catch (Exception ex)
                    {
                        result = $"备份失败：{ex.Message}。已停止，未导出任何数据。";
                        DbContext.ErrorK("数据维护", "Log_MaintBackupDirFailed", 9999, "System", ex.Message);
                        return false;
                    }

                    // 组装待备份的库：业务库 + 本地配置库（单库模式下两者相同，只备份一次）
                    var sources = new List<BackupSource>();
                    var shared = DbContext.GetInstance();
                    sources.Add(new BackupSource { Db = shared, Label = GetDbLabel(shared) });

                    if (DbContext.HasSeparateConfigDb)
                    {
                        try
                        {
                            var config = DbContext.GetConfigDb();
                            sources.Add(new BackupSource { Db = config, Label = GetDbLabel(config) });
                        }
                        catch (Exception ex)
                        {
                            DbContext.ErrorK("数据维护", "Log_MaintConfigDbUnavailable", 9999, "System", ex.Message);
                        }
                    }

                    // 预统计总表数，用于折算进度
                    int totalTables = 0;
                    foreach (var src in sources)
                    {
                        try { src.Tables = src.Db.DbMaintenance.GetTableInfoList(false).Select(t => t.Name).ToList(); }
                        catch (Exception ex)
                        {
                            DbContext.ErrorK("数据维护", "Log_MaintReadTablesFailed", 9999, "System", src.Label, ex.Message);
                            src.Tables = new List<string>();
                        }
                        totalTables += src.Tables.Count;
                    }

                    if (totalTables == 0)
                    {
                        result = "备份失败：没有找到任何表。";
                        DbContext.ErrorK("数据维护", "Log_MaintBackupNoTable", 9999, "System");
                        return false;
                    }

                    long totalRows = 0;
                    long totalFiles = 0;
                    int doneTables = 0;
                    var failed = new List<string>();

                    foreach (var src in sources)
                    {
                        foreach (var table in src.Tables)
                        {
                            token.ThrowIfCancellationRequested();

                            int currentIndex = doneTables;
                            // 整库备份：不设时间条件，备份全部数据
                            int exported = ExportTableToSqlFile(src.Db, table, null,
                                Path.Combine(backupDir, src.Label), token,
                                (doneRows, totalRowsInTable) =>
                                {
                                    int inner = totalRowsInTable > 0 ? (int)(doneRows * 100 / totalRowsInTable) : 0;
                                    progress?.Report(CalcPercent(currentIndex, totalTables, inner));
                                });

                            if (exported < 0)
                            {
                                // 单表失败不中断整库备份，但要记下来并让最终结果报失败
                                failed.Add($"{src.Label}.{table}");
                            }
                            else if (exported > 0)
                            {
                                totalRows += exported;
                                totalFiles++;
                            }

                            doneTables++;
                            progress?.Report(CalcPercent(doneTables, totalTables, 0));
                        }
                    }

                    progress?.Report(100);
                    foreach (var src in sources)
                        CleanupOldBackups(Path.Combine(backupDir, src.Label), 5);

                    if (failed.Count > 0)
                    {
                        result = $"备份未完成：{failed.Count} 张表导出失败（{string.Join("、", failed.Take(5))}"
                                 + (failed.Count > 5 ? " 等" : "") + $")，详见错误日志。成功导出 {totalFiles} 张表、{totalRows} 条。";
                        DbContext.ErrorK("数据维护", "Log_MaintBackupPartialFailed", 9999, "System",
                            failed.Count,
                            string.Join(LogLocalizer.Message("Common_ListSeparator"), failed.Take(5))
                                + (failed.Count > 5 ? " " + LogLocalizer.Message("Common_Etc") : ""),
                            totalFiles, totalRows);
                        return false;
                    }

                    result = $"备份完成：{sources.Count} 个库、{totalFiles} 张表、{totalRows} 条数据，文件位于 {backupDir}";
                    DbContext.InfoK("数据维护", "Log_MaintBackupOk", 0, "System",
                        sources.Count, totalFiles, totalRows, backupDir);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    // 锁失效导致中止：交由 MaintenanceCoordinator 统一记录
                    throw;
                }
                catch (Exception ex)
                {
                    result = $"备份异常: {ex.Message}";
                    DbContext.ErrorK("数据维护", "Log_MaintBackupException", 9999, "System", ex.Message);
                    return false;
                }
            }
        }

        /// <summary>一次备份涉及的库：连接实例 + 用于分目录的名称。</summary>
        private class BackupSource
        {
            public ISqlSugarClient Db { get; set; }
            public string Label { get; set; }
            public List<string> Tables { get; set; }
        }

        /// <summary>取库名作为备份子目录：不同库分别存放，避免同名表互相覆盖。</summary>
        private static string GetDbLabel(ISqlSugarClient db)
        {
            try
            {
                string name = db.Ado.Connection.Database;
                if (string.IsNullOrWhiteSpace(name)) name = "Database";
                var invalid = Path.GetInvalidFileNameChars();
                var sb = new System.Text.StringBuilder(name.Length);
                foreach (var c in name)
                    sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
                return sb.ToString();
            }
            catch
            {
                return "Database";
            }
        }

        /// <summary>按已完成表数与当前表内进度折算百分比，封顶 99（剩余留给收尾）。</summary>
        private static int CalcPercent(int doneTables, int totalTables, int innerPercent)
        {
            if (totalTables <= 0) return 0;
            double p = (doneTables + innerPercent / 100.0) * 100.0 / totalTables;
            return (int)Math.Max(0, Math.Min(99, p));
        }


        /// <summary>返回指定路径所在磁盘的可用空间（MB）；取不到返回 -1。</summary>
        public static long GetAvailableDiskSpaceMB(string path)
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(path));
                return drive.AvailableFreeSpace / (1024 * 1024);
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// 清理超额的历史备份文件：每张表各保留最近 keepCount 个 .sql。
        /// 只删自己的命名格式（表名_时间戳.sql），不碰用户放到同一目录的其他文件。
        /// </summary>
        private static void CleanupOldBackups(string dir, int keepCount)
        {
            try
            {
                if (!Directory.Exists(dir) || keepCount < 1) return;

                var groups = new DirectoryInfo(dir).GetFiles("*.sql")
                    .Where(f => f.Name.Contains("_"))
                    .GroupBy(f =>
                    {
                        int idx = f.Name.LastIndexOf('_');
                        return idx > 0 ? f.Name.Substring(0, idx) : f.Name;
                    });

                foreach (var g in groups)
                {
                    var stale = g.OrderByDescending(f => f.CreationTimeUtc).Skip(keepCount);
                    foreach (var f in stale)
                    {
                        try { f.Delete(); } catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// 取备份目录，不存在时自动逐级创建。
        /// 路径为空/非法/无权限时抛出带明确原因的异常，由 BackupDatabase 捕获后提示用户。
        /// </summary>
        private static string GetBackupDir()
        {
            string dir = SystemConfigManager.Instance?.Config?.DatabaseSettings?.BackupPath;
            if (string.IsNullOrWhiteSpace(dir)) dir = @"F:\DatabaseBackup";
            dir = dir.Trim().TrimEnd('\\', '/');

            try
            {
                // Directory.CreateDirectory 会逐级创建缺失的父目录
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                return dir;
            }
            catch (Exception ex)
            {
                throw new IOException($"备份路径 [{dir}] 不可用，无法创建目录：{ex.Message}", ex);
            }
        }

        #endregion

        #region 数据归档（实时表 -> 历史表）

        public static void ArchiveOldData()
        {
            try
            {
                var db = DbContext.GetInstance();
                int retentionDays = SystemConfigManager.Instance.Config.DatabaseSettings.DataRetentionDays;
                if (retentionDays <= 0) retentionDays = 30;
                DateTime cutoff = DateTime.Now.AddDays(-retentionDays);

                ArchiveTable(db, LiveUpload, HistoryUpload, cutoff);
                ArchiveTable(db, LiveLocal, HistoryLocal, cutoff);

                DbContext.InfoK("数据维护", "Log_MaintArchiveOldDataOk", 0, "System", cutoff.ToString("yyyy-MM-dd"));
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintArchiveOldDataFailed", 9999, "System", ex.Message);
            }
        }

        /// <summary>
        /// 数据生命周期维护（每日一次）：
        ///  1) 迁移：实时表最老记录超过「迁移触发天」时，把超过「快查保留天」的数据迁入历史表。
        ///  2) 删除：历史表最老记录超过「删除触发天」时，先导出超过「历史保留天」的数据到导出路径，导出成功后才删除。
        /// token 用于多节点租约锁失效时中止任务（单机调用可省略）。
        /// </summary>
        public static void PerformDataLifecycle(CancellationToken token = default(CancellationToken))
        {
            try
            {
                var settings = SystemConfigManager.Instance.Config.DatabaseSettings;
                var db = DbContext.GetInstance();

                token.ThrowIfCancellationRequested();

                // 确保时间列索引，避免最老一条 / 迁移 / 删除的全表扫描
                EnsureTimeIndex(db, LiveUpload);
                EnsureTimeIndex(db, LiveLocal);
                EnsureTimeIndex(db, HistoryUpload);
                EnsureTimeIndex(db, HistoryLocal);
                // 数据查询按 (工位, 时间区间) 过滤，补联合索引
                EnsureStationTimeIndex(db, LiveUpload);
                EnsureStationTimeIndex(db, LiveLocal);

                // ---------- 迁移 ----------
                MigrateToHistory(db, LiveUpload, HistoryUpload,
                    settings.MigrateTriggerDays, settings.DataRetentionDays, token);
                token.ThrowIfCancellationRequested();

                MigrateToHistory(db, LiveLocal, HistoryLocal,
                    settings.MigrateTriggerDays, settings.DataRetentionDays, token);
                token.ThrowIfCancellationRequested();

                // ---------- 删除（导出后删）----------
                DeleteExpiredHistory(db, HistoryUpload,
                    settings.DeleteTriggerDays, settings.ColdRetentionDays, "UploadData", token);
                token.ThrowIfCancellationRequested();

                DeleteExpiredHistory(db, HistoryLocal,
                    settings.DeleteTriggerDays, settings.ColdRetentionDays, "LocalData", token);

                // ---------- 操作日志（超期导出后删）----------
                token.ThrowIfCancellationRequested();
                DeleteExpiredOperationLogs(db, settings.OperationLogRetentionDays, token);

                DbContext.InfoK("数据维护", "Log_MaintLifecycleOk", 0, "System");
            }
            catch (OperationCanceledException)
            {
                // 锁失效导致中止：交由 MaintenanceCoordinator 统一记录，这里不再重复报错
                throw;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintLifecycleFailed", 9999, "System", ex.Message);
            }
        }

        /// <summary>
        /// 确保时间列索引存在（幂等）。走 DbMaintenance 通用 API，
        /// PostgreSQL / MySQL / SQL Server 通用，不写任何数据库专有语法。
        /// </summary>
        private static void EnsureTimeIndex(ISqlSugarClient db, string table)
        {
            if (!IsAllowedTable(table)) return;
            EnsureIndex(db, table, new[] { TimeColumn }, "idx_" + table.ToLower() + "_time");
        }

        /// <summary>确保 (工位, 时间) 联合索引存在（幂等）。索引名带表名，避免 PostgreSQL 全 schema 索引名冲突。</summary>
        private static void EnsureStationTimeIndex(ISqlSugarClient db, string table)
        {
            if (!IsAllowedTable(table)) return;
            EnsureIndex(db, table, new[] { StationColumn, TimeColumn }, "idx_" + table.ToLower() + "_station_time");
        }

        /// <summary>通用建索引：存在则跳过；失败只记日志不中断。</summary>
        private static void EnsureIndex(ISqlSugarClient db, string table, string[] columns, string indexName)
        {
            try
            {
                if (!db.DbMaintenance.IsAnyTable(table, false)) return;

                var exists = db.DbMaintenance.GetIndexList(table)
                    .Any(x => string.Equals(x, indexName, StringComparison.OrdinalIgnoreCase));
                if (exists) return;

                db.DbMaintenance.CreateIndex(table, columns, indexName);
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintCreateIndexFailed", 9999, "System", table, indexName, ex.Message);
            }
        }

        /// <summary>
        /// 迁移：仅当实时表最老记录超过 triggerDays 才迁移超过 liveRetentionDays 的数据。
        /// 全程使用 SqlSugar 动态表 Queryable/Insertable/Deleteable，跨数据库通用。
        /// </summary>
        private static void MigrateToHistory(ISqlSugarClient db, string liveTable, string historyTable,
            int triggerDays, int liveRetentionDays, CancellationToken token = default(CancellationToken))
        {
            try
            {
                if (triggerDays <= 0) triggerDays = 60;
                if (liveRetentionDays <= 0) liveRetentionDays = 30;
                if (!IsAllowedTable(liveTable) || !IsAllowedTable(historyTable)) return;
                if (!db.DbMaintenance.IsAnyTable(liveTable, false)) return;

                // 最老一条判断是否触发（空表返回 null）
                var oldest = db.Queryable<UploadData>().AS(liveTable)
                    .Min(x => (DateTime?)x.Time);
                if (!oldest.HasValue) return;
                if ((DateTime.Now - oldest.Value).TotalDays <= triggerDays) return;

                DateTime cutoff = DateTime.Now.AddDays(-liveRetentionDays);
                ArchiveTable(db, liveTable, historyTable, cutoff, token);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintMigrateFailed", 9999, "System", liveTable, historyTable, ex.Message);
            }
        }

        /// <summary>
        /// 按当前数据库类型给标识符加引号（PostgreSQL/SQL Server 用双引号，MySQL 用反引号）。
        /// 直接用 SqlSugar 的 SqlBuilder.GetTranslationColumnName，保证跨库一致。
        /// </summary>
        private static string Quote(ISqlSugarClient db, string identifier)
        {
            var builder = db.Queryable<UploadData>().SqlBuilder;
            return builder.GetTranslationColumnName(identifier);
        }

        /// <summary>
        /// 实时表数据迁移至历史表：分批「复制到历史表 -> 从实时表删除」，每批独立事务。
        /// 分批的目的：避免一次性把整月数据读入内存导致 OOM，也避免单个超长事务锁表。
        /// </summary>
        private static void ArchiveTable(ISqlSugarClient db, string sourceTable, string historyTable,
            DateTime cutoff, CancellationToken token = default(CancellationToken))
        {
            try
            {
                if (!IsAllowedTable(sourceTable) || !IsAllowedTable(historyTable)) return;

                int total = 0;
                const int batchSize = 2000;

                while (true)
                {
                    token.ThrowIfCancellationRequested();

                    // 取一批待迁移数据（按时间升序，保证先进先出）
                    var batch = db.Queryable<UploadData>().AS(sourceTable)
                        .Where(x => x.Time < cutoff)
                        .OrderBy(x => x.Time)
                        .Take(batchSize)
                        .ToList();
                    if (batch.Count == 0) break;

                    // 确保历史表存在（首次自动按实体结构创建，与实时表同构）
                    if (!db.DbMaintenance.IsAnyTable(historyTable, false))
                        db.CodeFirst.As<UploadData>(historyTable).InitTables<UploadData>();

                    var ids = batch.Select(x => x.ID).ToList();

                    // 待插入列（排除 IsIgnore），显式包含 ID 等主键列
                    var props = typeof(UploadData).GetProperties()
                        .Where(p => p.CanRead && p.GetIndexParameters().Length == 0
                                    && p.GetCustomAttributes(typeof(SugarColumn), true)
                                        .Cast<SugarColumn>().All(a => !a.IsIgnore))
                        .ToList();

                    // 一批一个事务：先写历史表，再删实时表，避免中途崩溃丢数据
                    var tran = db.Ado.UseTran(() =>
                    {
                        // 历史表必须保留实时表的原始 ID：
                        //  - Insertable 会把 ID 当作自增列忽略（实测会重排 ID），
                        //    导致后续批次按原 ID 清理时误删别的数据。
                        //  - 因此用参数化的多行 INSERT 显式带上全部列。
                        var paramList = new List<SugarParameter>();
                        var valueGroups = new List<string>();

                        for (int i = 0; i < batch.Count; i++)
                        {
                            var item = batch[i];
                            var names = new List<string>();
                            foreach (var p in props)
                            {
                                string pn = "@v" + i + "_" + p.Name;
                                names.Add(pn);

                                object value = p.GetValue(item);
                                var sp = new SugarParameter(pn, value);

                                // JSON 列（UploadDataValue）需要显式绑定：
                                // PostgreSQL 的 json/jsonb 列不接受 text 参数，必须指定类型；
                                // 其他数据库不受影响，设了也不会出错。
                                var sugarCol = p.GetCustomAttributes(typeof(SugarColumn), true)
                                    .Cast<SugarColumn>().FirstOrDefault();
                                if (sugarCol != null && sugarCol.IsJson)
                                {
                                    sp.DbType = System.Data.DbType.String;
                                    sp.IsJson = true;
                                }
                                paramList.Add(sp);
                            }
                            valueGroups.Add("(" + string.Join(",", names) + ")");
                        }

                        // 先清理可能存在的同 ID 残留（幂等重试）
                        db.Deleteable<UploadData>().AS(historyTable).Where(x => ids.Contains(x.ID)).ExecuteCommand();

                        var sql = "INSERT INTO " + Quote(db, historyTable) + " (" +
                                  string.Join(",", props.Select(p => Quote(db, p.Name))) + ") VALUES " +
                                  string.Join(",", valueGroups);
                        db.Ado.ExecuteCommand(sql, paramList.ToArray());

                        db.Deleteable<UploadData>().AS(sourceTable).Where(x => ids.Contains(x.ID)).ExecuteCommand();
                    });

                    if (!tran.IsSuccess)
                    {
                        DbContext.ErrorK("数据维护", "Log_MaintArchiveBatchFailed", 9999, "System",
                            sourceTable, historyTable, total + 1, tran.ErrorMessage);
                        return;
                    }

                    total += batch.Count;
                    if (batch.Count < batchSize) break;
                }

                if (total > 0)
                    DbContext.InfoK("数据维护", "Log_MaintArchiveOk", 0, "System", sourceTable, historyTable, total);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintArchiveFailed", 9999, "System", sourceTable, ex.Message);
            }
        }

        #endregion

        #region 删除超期历史数据

        /// <summary>
        /// 删除历史表超期数据：仅当历史表最老记录超过 triggerDays 才处理；
        /// 先导出超过 historyRetentionDays 的数据到导出路径，导出并通过行数校验后才删除。
        /// 导出格式为 SQL 文本，与「立即备份」使用同一个实现（ExportTableToSqlFile），
        /// 保证两处导出的文件可用同一种方式恢复。
        /// </summary>
        private static void DeleteExpiredHistory(ISqlSugarClient db, string historyTable,
            int triggerDays, int historyRetentionDays, string tag,
            CancellationToken token = default(CancellationToken))
        {
            try
            {
                if (triggerDays <= 0) triggerDays = 120;
                if (historyRetentionDays <= 0) historyRetentionDays = 90;
                if (!IsAllowedTable(historyTable)) return;
                if (!db.DbMaintenance.IsAnyTable(historyTable, false)) return;

                // 最老一条判断是否触发
                var oldest = db.Queryable<UploadData>().AS(historyTable).Min(x => (DateTime?)x.Time);
                if (!oldest.HasValue) return;
                if ((DateTime.Now - oldest.Value).TotalDays <= triggerDays) return;

                DateTime cutoff = DateTime.Now.AddDays(-historyRetentionDays);

                // 本次待删数量
                int delCount = db.Queryable<UploadData>().AS(historyTable).Where(x => x.Time < cutoff).Count();
                if (delCount <= 0) return;

                // 导出目录不可用时直接中止：此时还没碰数据，不必进入删除
                string exportDir;
                try
                {
                    exportDir = GetExportDir();
                }
                catch (Exception ex)
                {
                    DbContext.ErrorK("数据维护", "Log_MaintExportDirUnavailable", 9999, "System", historyTable, ex.Message);
                    RaiseAlert($"导出路径不可用，已跳过删除（{tag}）。请检查导出路径配置。");
                    return;
                }

                // 导出（必须先成功并通过行数校验）
                int exported = ExportTableToSqlFile(db, historyTable, cutoff, exportDir, token, null);
                if (exported <= 0)
                {
                    // 导出失败或校验不通过：绝不删除
                    DbContext.ErrorK("数据维护", "Log_MaintExportBeforeDeleteFailed", 9999, "System",
                        historyTable, cutoff.ToString("yyyy-MM-dd"));
                    RaiseAlert($"数据导出失败，已中止删除（{tag}）。请检查导出路径配置。");
                    return;
                }

                token.ThrowIfCancellationRequested();

                int deleted = db.Deleteable<UploadData>().AS(historyTable)
                    .Where(x => x.Time < cutoff)
                    .ExecuteCommand();

                DbContext.InfoK("数据维护", "Log_MaintDeleteExpiredOk", 0, "System", historyTable, exported, deleted);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintDeleteExpiredFailed", 9999, "System", historyTable, ex.Message);
            }
        }

        /// <summary>
        /// 清理超期操作日志（u_operation_log）：与历史表删除同一套安全策略 ↓
        ///  · 保留天数取 <see cref="DatabaseSettings.OperationLogRetentionDays"/>，&lt;= 0 表示不清理；
        ///  · 先导出超期数据到导出路径，导出失败或行数校验不通过则<b>绝不删除</b>；
        ///  · 导出格式与「立即备份」一致（ExportTableToSqlFile），可用同一种方式恢复。
        /// 时间列是 CreateTime，条件按物理列名走原生 SQL，保证三种数据库通用。
        /// </summary>
        private static void DeleteExpiredOperationLogs(ISqlSugarClient db, int retentionDays,
            CancellationToken token = default(CancellationToken))
        {
            try
            {
                // 0 或负数 = 关闭清理，日志永久保留
                if (retentionDays <= 0) return;
                if (!db.DbMaintenance.IsAnyTable(OperationLogTable, false)) return;

                token.ThrowIfCancellationRequested();

                // 物理列名可能被库改成小写（PostgreSQL），按不区分大小写定位真实列名
                string timeCol = db.DbMaintenance.GetColumnInfosByTableName(OperationLogTable, false)
                    .Select(c => c.DbColumnName)
                    .FirstOrDefault(n => string.Equals(n, OperationLogTimeColumn, StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(timeCol))
                {
                    DbContext.ErrorK("数据维护", "Log_MaintOpLogNoTimeColumn", 9999, "System", OperationLogTable);
                    return;
                }

                DateTime cutoff = DateTime.Now.AddDays(-retentionDays);
                string quotedTable = Quote(db, OperationLogTable);
                string quotedTime = Quote(db, timeCol);

                // 本次待删数量：为 0 时连导出都不必做
                object cv = db.Ado.GetScalar(
                    "SELECT COUNT(*) FROM " + quotedTable + " WHERE " + quotedTime + " < @cutoff",
                    new SugarParameter("@cutoff", cutoff));
                long delCount = cv == null || cv == DBNull.Value ? 0 : Convert.ToInt64(cv);
                if (delCount <= 0) return;

                // 导出目录不可用时直接中止：此时还没碰数据
                string exportDir;
                try
                {
                    exportDir = GetExportDir();
                }
                catch (Exception ex)
                {
                    DbContext.ErrorK("数据维护", "Log_MaintExportDirUnavailable", 9999, "System", OperationLogTable, ex.Message);
                    RaiseAlert($"导出路径不可用，已跳过删除（操作日志）。请检查导出路径配置。");
                    return;
                }

                // 导出（必须先成功并通过行数校验）
                int exported = ExportTableToSqlFile(db, OperationLogTable, cutoff, exportDir, token, null,
                    OperationLogTimeColumn);
                if (exported <= 0)
                {
                    DbContext.ErrorK("数据维护", "Log_MaintExportBeforeDeleteFailed", 9999, "System",
                        OperationLogTable, cutoff.ToString("yyyy-MM-dd"));
                    RaiseAlert($"数据导出失败，已中止删除（操作日志）。请检查导出路径配置。");
                    return;
                }

                token.ThrowIfCancellationRequested();

                int deleted = db.Ado.ExecuteCommand(
                    "DELETE FROM " + quotedTable + " WHERE " + quotedTime + " < @cutoff",
                    new SugarParameter("@cutoff", cutoff));

                DbContext.InfoK("数据维护", "Log_MaintDeleteExpiredOk", 0, "System", OperationLogTable, exported, deleted);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintDeleteExpiredFailed", 9999, "System", OperationLogTable, ex.Message);
            }
        }

        /// <summary>
        /// 取导出目录（历史数据导出），不存在时逐级创建。
        /// 未配置时回落到「备份目录\Export」，与备份文件分开存放，便于区分。
        /// </summary>
        private static string GetExportDir()
        {
            var settings = SystemConfigManager.Instance?.Config?.DatabaseSettings;
            string dir = settings?.ExportPath;
            if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(GetBackupDir(), "Export");
            dir = dir.Trim().TrimEnd('\\', '/');

            try
            {
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                return dir;
            }
            catch (Exception ex)
            {
                throw new IOException($"导出路径 [{dir}] 不可用，无法创建目录：{ex.Message}", ex);
            }
        }

        /// <summary>告警回调（供 UI 订阅展示）。日志由各调用点在记录时按语言键落盘，此处不再重复写日志。</summary>
        public static event EventHandler<string> DataLifecycleAlert;
        private static void RaiseAlert(string message)
        {
            try { DataLifecycleAlert?.Invoke(null, message); } catch { }
        }

        #endregion

        #region 文件清理

        public static void CleanupOldLogFiles()
        {
            try
            {
                var config = SystemConfigManager.Instance.Config;
                int mesDays = config.LogSettings.MesLogRetentionDays > 0 ? config.LogSettings.MesLogRetentionDays : 30;
                int runDays = config.LogSettings.RunLogRetentionDays > 0 ? config.LogSettings.RunLogRetentionDays : 180;

                string runBase = string.IsNullOrWhiteSpace(config.LogSettings.RunLogPath)
                    ? @"D:\MPSlog"
                    : config.LogSettings.RunLogPath;
                CleanupDirectory(config.LogSettings.MesLogPath, mesDays);
                CleanupDirectory(Path.Combine(runBase, "run"), runDays);
                CleanupDirectory(Path.Combine(runBase, "mes"), mesDays);
                CleanupDirectory(Path.Combine(runBase, "error"), runDays);
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("数据维护", "Log_MaintCleanupLogFailed", 9999, "System", ex.Message);
            }
        }

        private static void CleanupDirectory(string dir, int keepDays)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
                DateTime limit = DateTime.Now.AddDays(-keepDays);
                foreach (var f in new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (f.LastWriteTime < limit) f.Delete();
                    }
                    catch { }
                }
            }
            catch { }
        }

        #endregion

        #region 分批导出 SQL（手动备份）

        /// <summary>
        /// 分批导出待删数据为 SQL 文本，返回已导出条数；失败返回 -1。
        /// 跨库通用要点（均已实测）：
        ///  · 标识符用 SqlBuilder.GetTranslationColumnName 加引号；
        ///  · 值统一写成 CAST(N'...' AS &lt;列类型&gt;)，PostgreSQL 的 json 列不接受裸字面量，
        ///    CAST 在 MySQL / SQL Server 下同样合法；
        ///  · 字符串只需把单引号翻倍，反斜杠 / 换行 / 制表符 / 百分号 / 下划线均无需转义（已实测往返一致）；
        ///  · 列类型取自 GetColumnInfosByTableName，不按 DbType 写分支。
        /// 文件写完后逐条比对行数，与数据库 COUNT 不一致时删除文件并返回 -1，绝不进入删除步骤。
        /// </summary>
        /// <param name="cutoff">只导出此时间之前的数据；传 null 表示整表导出（手动整库备份用）。</param>
        /// <param name="timeColumnName">按 cutoff 过滤时使用的时间列名，默认 <see cref="TimeColumn"/>；</param>
        private static int ExportTableToSqlFile(ISqlSugarClient db, string table, DateTime? cutoff,
            string dir, CancellationToken token, Action<int, int> onProgress,
            string timeColumnName = TimeColumn)
        {
            // 文件名精确到毫秒并追加序号：同一秒内连续备份（连点、定时任务与手动撞车）不会互相覆盖
            string baseName = $"{table}_{DateTime.Now:yyyyMMdd_HHmmss_fff}";
            string file = Path.Combine(dir, baseName + ".sql");
            for (int seq = 1; File.Exists(file); seq++)
            {
                file = Path.Combine(dir, $"{baseName}_{seq}.sql");
                if (seq > 999) break; // 防御：理论上不会到这里
            }
            var tempFile = file + ".writing";
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                // 列顺序与类型：走元数据 API，跨库一致
                var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false);
                if (columns == null || columns.Count == 0)
                {
                    DbContext.ErrorK("数据维护", "Log_MaintExportNoColumns", 9999, "System", table);
                    return -1;
                }
                var colNames = columns.Select(c => c.DbColumnName).ToList();
                var colTypes = columns.Select(c => c.DataType ?? "").ToList();

                // 时间列在物理表里可能被库改成小写（PostgreSQL），按不区分大小写定位真实列名
                string timeCol = colNames.FirstOrDefault(
                    n => string.Equals(n, timeColumnName, StringComparison.OrdinalIgnoreCase));

                // 游标列：优先主键，没有主键时退回第一个整型列；两者都没有则用第一列。
                // 整库备份会遇到结构各异的表（如 maintenancelock 的主键是字符串 taskname），
                // 不能用 UploadData 实体的 ID 做通用条件。
                var pkCols = columns.Where(c => c.IsPrimarykey).Select(c => c.DbColumnName).ToList();
                string cursorCol = pkCols.Count == 1
                    ? pkCols[0]
                    : (columns.FirstOrDefault(c => IsIntegerType(c.DataType))?.DbColumnName ?? colNames[0]);

                string quotedTable = Quote(db, table);
                string colSql = string.Join(",", colNames.Select(n => Quote(db, n)));

                // 只有存在时间列时才支持「仅导出此时间之前的数据」
                bool filterByTime = cutoff.HasValue && !string.IsNullOrEmpty(timeCol);
                string quotedTime = filterByTime ? Quote(db, timeCol) : null;

                long expected;
                string countSql = filterByTime
                    ? "SELECT COUNT(*) FROM " + quotedTable + " WHERE " + quotedTime + " < @cutoff"
                    : "SELECT COUNT(*) FROM " + quotedTable;
                try
                {
                    // 注意：不能给 GetScalar 传 null 作 params 参数（会抛 NullReferenceException），
                    // 无参时用空数组。
                    object cv = filterByTime
                        ? db.Ado.GetScalar(countSql, new SugarParameter("@cutoff", cutoff.Value))
                        : db.Ado.GetScalar(countSql, new SugarParameter[0]);
                    expected = cv == null || cv == DBNull.Value ? 0 : Convert.ToInt64(cv);
                }
                catch (Exception ex)
                {
                    DbContext.ErrorK("数据维护", "Log_MaintExportCountFailed", 9999, "System", table, ex.Message);
                    return -1;
                }
                if (expected <= 0) return 0;

                long written = 0;
                const int batchSize = 2000;
                int pageIndex = 1;

                using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var sw = new StreamWriter(fs, new System.Text.UTF8Encoding(true)))
                {
                    sw.WriteLine("-- MPS 数据备份  表: " + table);
                    sw.WriteLine("-- 导出时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    sw.WriteLine(filterByTime
                        ? "-- 截止时间: " + cutoff.Value.ToString("yyyy-MM-dd HH:mm:ss") + "（仅导出此时间之前的数据）"
                        : "-- 范围: 整表导出（全部数据）");
                    sw.WriteLine("-- 预计行数: " + expected);
                    sw.WriteLine();
                    // 恢复时整体放入一个事务：要么全部导入成功，要么全部回滚，不留下半截数据
                    sw.WriteLine("BEGIN;");
                    sw.WriteLine();

                    // 分页交给 SqlSugar 的方言适配（Queryable<object> 对任意表返回真实列并生成各库分页语法）。
                    // 用原生 SQL 拼 LIMIT 会在 MySQL / PostgreSQL / SQL Server 之间产生差异，故不采用。
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();

                        // 动态实体无法用 Lambda 写类型安全的条件，时间过滤改用原生 SQL 前置筛选，
                        // 保证自动维护「只导出超期数据」的语义不被破坏。
                        List<object> page;
                        if (filterByTime)
                        {
                            string pageSql = "SELECT " + colSql + " FROM " + quotedTable +
                                             " WHERE " + quotedTime + " < @cutoff" +
                                             " ORDER BY " + Quote(db, cursorCol);
                            var dt = db.Ado.GetDataTable(pageSql, new SugarParameter("@cutoff", cutoff.Value));
                            if (dt == null || dt.Rows.Count == 0) break;

                            // 返回 DataRow 以便按列顺序取值
                            page = new List<object>();
                            int start = (pageIndex - 1) * batchSize;
                            for (int i = start; i < dt.Rows.Count && page.Count < batchSize; i++)
                                page.Add(dt.Rows[i]);
                        }
                        else
                        {
                            page = db.Queryable<object>().AS(table)
                                .OrderBy(cursorCol)
                                .ToPageList(pageIndex, batchSize);
                        }
                        if (page == null || page.Count == 0) break;

                        int inThisBatch = 0;
                        foreach (var item in page)
                        {
                            // 两种来源：Dictionary（动态实体）或 DataRow（原生分页）
                            var dict = item as IDictionary<string, object>;
                            var row = item as System.Data.DataRow;
                            if (dict == null && row == null) continue;

                            var values = new List<string>(colNames.Count);
                            for (int i = 0; i < colNames.Count; i++)
                            {
                                object v = null;
                                if (row != null)
                                {
                                    // DataRow 按列顺序取值
                                    v = i < row.Table.Columns.Count ? row[i] : null;
                                }
                                else
                                {
                                    string key = colNames[i];
                                    if (!dict.TryGetValue(key, out v))
                                    {
                                        foreach (var kv in dict)
                                        {
                                            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                                            { v = kv.Value; break; }
                                        }
                                    }
                                }
                                values.Add(ToSqlLiteral(v, (colTypes[i] ?? "").Trim()));
                            }

                            sw.WriteLine("INSERT INTO " + quotedTable + " (" + colSql + ") VALUES (" +
                                         string.Join(",", values) + ");");
                            written++;
                            inThisBatch++;
                        }

                        onProgress?.Invoke((int)Math.Min(written, expected), (int)expected);
                        if (inThisBatch < batchSize) break;
                        pageIndex++;
                    }

                    sw.WriteLine();
                    sw.WriteLine("COMMIT;");
                }

                // 行数校验：不一致直接判定失败
                if (written != expected)
                {
                    File.Delete(tempFile);
                    DbContext.ErrorK("数据维护", "Log_MaintExportRowCountMismatch", 9999, "System",
                        table, expected, written);
                    return -1;
                }

                File.Move(tempFile, file);
                DbContext.InfoK("数据维护", "Log_MaintExportOk", 0, "System", table, written, file);
                return (int)written;
            }
            catch (OperationCanceledException)
            {
                // 中止时清掉半成品，避免留下不完整的备份文件
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                throw;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                DbContext.ErrorK("数据维护", "Log_MaintExportFailed", 9999, "System", table, ex.Message);
                return -1;
            }
        }

        /// <summary>判断列类型是否为整型（可用作游标分页排序依据）。</summary>
        private static bool IsIntegerType(string dataType)
        {
            string t = (dataType ?? "").ToUpperInvariant();
            if (t.Contains("BIGINT") || t.Contains("SMALLINT") || t.Contains("INT")) return true;
            return false;
        }

        /// <summary>单个值 -> SQL 字面量。类型为空时退化为纯文本字面量。</summary>
        private static string ToSqlLiteral(object value, string colType)
        {
            if (value == null || value == DBNull.Value) return "NULL";

            string t = (colType ?? "").ToUpperInvariant();
            bool isBool = t.Contains("BOOL") || t.Contains("BIT");
            bool isNumeric = t.Contains("INT") || t.Contains("NUMERIC") || t.Contains("DECIMAL")
                             || t.Contains("NUMBER") || t.Contains("FLOAT") || t.Contains("DOUBLE")
                             || t.Contains("REAL") || t.Contains("MONEY") || t.Contains("SERIAL");

            if (isBool)
            {
                bool b;
                if (value is bool bb) b = bb;
                else
                {
                    string sv = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    if (sv == "1") b = true;
                    else if (sv == "0") b = false;
                    else bool.TryParse(sv, out b);
                }
                // 必须套 CAST：PostgreSQL 的 boolean 列不接受整数 '1'/'0' 直接赋值（42804 类型不匹配），
                // 而 MySQL / SQL Server 接受 CAST(... AS BIT)。因此统一写成 CAST(N'1' AS BOOLEAN/BIT) 一类形式。
                string plain = b ? "1" : "0";
                return string.IsNullOrEmpty(t) ? plain : "CAST(" + plain + " AS " + t + ")";
            }

            if (value is DateTime dt)
            {
                // 固定格式，不受服务器区域设置影响
                string text = dt.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
                return string.IsNullOrEmpty(t) ? "N'" + text + "'" : "CAST(N'" + text + "' AS " + t + ")";
            }

            if (isNumeric && !(value is string))
            {
                // 数值直接写字面量，不套 CAST，避免精度被类型长度截断
                return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
            }

            // 其余一律按文本处理：只把单引号翻倍，其余字符（反斜杠、% 等）均已实测无副作用
            string s = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            return BuildTextLiteral(s, t);
        }

        /// <summary>
        /// 构造文本字面量。含换行/制表符等控制字符时，改用拼接写法保证每条 INSERT 严格占一行：
        ///   CAST(concat(N'换行A', U&amp;'\000D', U&amp;'\000A', N'B') AS 类型)
        /// 为什么必须单行：备份文件按行执行导入时，多行字面量会被当成多条语句，恢复必然失败。
        /// 为什么用 concat + U&amp;：
        ///  · 不用 CHR()/CHAR()——PostgreSQL 是 CHR()，MySQL / SQL Server 是 CHAR()，属方言差异；
        ///  · 不用 || 或 +——各库连接运算符不通用；
        ///  · concat() 与标准 Unicode 转义 U&amp;'\XXXX' 是 SQL 标准写法，无需按 DbType 分支。
        /// </summary>
        private static string BuildTextLiteral(string s, string type)
        {
            string castSuffix = string.IsNullOrEmpty(type) ? "" : " AS " + type;
            bool hasControl = s.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0;

            if (!hasControl)
            {
                string plain = "N'" + s.Replace("'", "''") + "'";
                return string.IsNullOrEmpty(type) ? plain : "CAST(" + plain + castSuffix + ")";
            }

            // 拆成「文本片段 / 控制字符」交替序列，逐段拼接
            var parts = new List<string>();
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '\r' || c == '\n' || c == '\t')
                {
                    if (sb.Length > 0) { parts.Add("N'" + sb.ToString().Replace("'", "''") + "'"); sb.Clear(); }
                    parts.Add("U&'\\" + ((int)c).ToString("X4") + "'");
                }
                else sb.Append(c);
            }
            if (sb.Length > 0) parts.Add("N'" + sb.ToString().Replace("'", "''") + "'");
            if (parts.Count == 0) parts.Add("N''");

            string joined = "concat(" + string.Join(",", parts) + ")";
            return string.IsNullOrEmpty(type) ? joined : "CAST(" + joined + castSuffix + ")";
        }

        #endregion
    }
}
