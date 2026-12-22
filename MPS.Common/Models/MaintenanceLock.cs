using SqlSugar;
using System;

namespace MPS.Common.Models
{
    /// <summary>
    /// 多节点共库时的维护任务租约锁。
    /// 每个维护任务对应一行（TaskName 为主键），抢锁即更新 OwnerId/ExpiresAt，
    /// 靠数据库行锁保证同一时刻整个集群只有一个节点持有。
    /// 不使用租约的节点不会写这张表，单机部署时行为与原先完全一致。
    /// </summary>
    [SugarTable("MaintenanceLock")]
    public class MaintenanceLock
    {
        /// <summary>维护任务名（见 MaintenanceTaskNames 常量）。</summary>
        [SugarColumn(IsPrimaryKey = true, Length = 64)]
        public string TaskName { get; set; }

        /// <summary>当前持有者标识（机器名#进程ID#启动时间戳），空表示无人持有。</summary>
        [SugarColumn(IsNullable = false, Length = 128)]
        public string OwnerId { get; set; }

        /// <summary>最近一次抢锁/续租时间（数据库时间）。</summary>
        [SugarColumn(IsNullable = false)]
        public DateTime LockedAt { get; set; }

        /// <summary>租约到期时间（数据库时间）。超过该时间即视为无人持有，可被其他节点抢走。</summary>
        [SugarColumn(IsNullable = false)]
        public DateTime ExpiresAt { get; set; }
    }

    /// <summary>维护任务名常量。新增任务只需在此加一个常量，无需改表结构。</summary>
    public static class MaintenanceTaskNames
    {
        /// <summary>数据生命周期：冷热迁移 + 导出 + 删除超期数据。</summary>
        public const string DataLifecycle = "DataLifecycle";

        /// <summary>数据库备份。</summary>
        public const string DatabaseBackup = "DatabaseBackup";

        /// <summary>全部维护任务名（供启动时初始化锁行）。</summary>
        public static readonly string[] All =
        {
            DataLifecycle,
            DatabaseBackup,
        };
    }
}
