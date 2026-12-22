using MPS.Common.Models;
using SqlSugar;
using System;
using System.Diagnostics;
using System.Threading;

namespace MPS.Common
{
    /// <summary>
    /// 多节点共库时的维护任务协调器。
    /// 通过数据库租约锁保证同一时刻整个集群只有一个节点执行某项维护任务，
    /// 解决「多台程序各自跑清理/备份导致重复删除、文件名撞车」的问题。
    ///
    /// 设计要点：
    ///  - 时间一律取数据库 CURRENT_TIMESTAMP，避免各节点系统时钟漂移导致误判；
    ///  - 抢锁与续租共用同一条 UPDATE，affectedRows==1 即成功；
    ///  - 执行期间心跳线程定期续租，续租失败立即通知业务中止，避免锁已丢失仍在跑；
    ///  - finally 中主动释放，任务抛异常时不必等租约自然到期。
    /// 单机部署时本节点永远抢到锁，行为与原先「每台都跑」完全一致。
    /// </summary>
    public static class MaintenanceCoordinator
    {
        /// <summary>本进程的持有者标识，进程内固定（机器名#PID#启动时间）。</summary>
        private static readonly string _ownerId = BuildOwnerId();

        private static string BuildOwnerId()
        {
            try
            {
                var start = Process.GetCurrentProcess().StartTime;
                return $"{Environment.MachineName}#{Process.GetCurrentProcess().Id}#{start:yyyyMMddHHmmss}";
            }
            catch
            {
                return Environment.MachineName + "#0#0";
            }
        }

        /// <summary>启动时确保各任务的锁行存在（幂等；并发插入冲突可忽略）。</summary>
        /// <param name="db">由 DbContext.InitDatabase 传入，避免初始化期重入 GetInstance 死锁</param>
        public static void EnsureLockRows(ISqlSugarClient db)
        {
            if (db == null) return;
            try
            {
                foreach (var task in MaintenanceTaskNames.All)
                {
                    if (db.Queryable<MaintenanceLock>().Any(x => x.TaskName == task))
                        continue;
                    try
                    {
                        // ExpiresAt 写为过去时间，任何人可立即抢到
                        db.Insertable(new MaintenanceLock
                        {
                            TaskName = task,
                            OwnerId = "",
                            LockedAt = DateTime.MinValue,
                            ExpiresAt = DateTime.MinValue
                        }).ExecuteCommand();
                    }
                    catch
                    {
                        // 并发插入冲突：其他节点已插入，忽略
                    }
                }
            }
            catch (Exception ex)
            {
                DbContext.ErrorK("", "Log_MaintenanceLockInitFail", 9999, "System", ex.Message);
            }
        }

        /// <summary>
        /// 在租约锁保护下执行维护任务。
        /// 返回 true 表示本节点执行了任务；false 表示其他节点持有锁，本节点跳过。
        /// </summary>
        /// <param name="taskName">任务名（MaintenanceTaskNames 常量）</param>
        /// <param name="lease">租约时长；任务执行期间由心跳持续续租，因此只影响崩溃后的恢复速度</param>
        /// <param name="heartbeat">心跳间隔，需明显小于租约时长</param>
        /// <param name="action">实际任务，支持通过 token 被中止</param>
        public static bool RunWithLock(string taskName, TimeSpan lease, TimeSpan heartbeat, Action<CancellationToken> action)
        {
            bool acquired;
            try
            {
                acquired = TryUpdateLock(taskName, lease);
            }
            catch (Exception ex)
            {
                // 数据库不可用等异常：本次跳过，不抛给上层（避免每台节点都弹窗）
                DbContext.ErrorK("", "Log_MaintenanceLockAcquireFail", 9999, "System", taskName, ex.Message);
                return false;
            }

            if (!acquired)
            {
                DbContext.InfoK("", "Log_MaintenanceSkipped", 0, "System", taskName);
                return false;
            }

            using (var cts = new CancellationTokenSource())
            using (var hbTimer = new Timer(_ => RenewOrCancel(taskName, lease, cts), null, heartbeat, heartbeat))
            {
                try
                {
                    action(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    DbContext.ErrorK("", "Log_MaintenanceAborted", 9999, "System", taskName);
                }
                catch (Exception ex)
                {
                    DbContext.ErrorK("", "Log_MaintenanceTaskFail", 9999, "System", taskName, ex.Message);
                }
                finally
                {
                    ReleaseLock(taskName);
                }
            }
            return true;
        }

        /// <summary>心跳回调：续租成功则什么都不做；失败（含锁被抢走）立即通知业务中止。</summary>
        private static void RenewOrCancel(string taskName, TimeSpan lease, CancellationTokenSource cts)
        {
            try
            {
                if (!TryUpdateLock(taskName, lease))
                {
                    // 锁已被其他节点接管，本节点必须停止，否则会与对方同时操作
                    cts.Cancel();
                }
            }
            catch
            {
                // 续租异常（如数据库瞬断）：保守处理，停止任务
                try { cts.Cancel(); } catch { }
            }
        }

        /// <summary>
        /// 抢锁/续租的核心逻辑：一条 UPDATE，靠数据库行锁保证原子性。
        /// 通用 SQL，无任何数据库专有函数——时间由数据库取出后在 C# 计算再作为参数传入。
        /// </summary>
        private static bool TryUpdateLock(string taskName, TimeSpan leaseMinutes)
        {
            var db = DbContext.GetInstance();

            // 统一以数据库时间为准，避免各节点时钟漂移
            DateTime dbNow = db.Ado.GetDateTime("SELECT CURRENT_TIMESTAMP");
            DateTime expiresAt = dbNow.Add(leaseMinutes);

            string sql =
                "UPDATE MaintenanceLock " +
                "SET OwnerId = @ownerId, LockedAt = @dbNow, ExpiresAt = @expiresAt " +
                "WHERE TaskName = @taskName AND (ExpiresAt < @dbNow OR OwnerId = @ownerId)";

            int rows = db.Ado.ExecuteCommand(sql, new
            {
                ownerId = _ownerId,
                dbNow,
                expiresAt,
                taskName
            });

            return rows == 1;
        }

        /// <summary>主动释放：把到期时间设为过去，任何节点可立即抢到。</summary>
        private static void ReleaseLock(string taskName)
        {
            try
            {
                var db = DbContext.GetInstance();
                db.Ado.ExecuteCommand(
                    "UPDATE MaintenanceLock SET OwnerId = '', ExpiresAt = @past WHERE TaskName = @taskName AND OwnerId = @ownerId",
                    new { past = DateTime.MinValue, taskName, ownerId = _ownerId });
            }
            catch
            {
                // 释放失败不影响结果：租约到期后会自动失效
            }
        }
    }
}
