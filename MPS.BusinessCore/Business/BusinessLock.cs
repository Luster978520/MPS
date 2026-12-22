using System;
using System.Collections.Concurrent;
using System.Threading;

namespace MPS.BusinessCore.Business
{
    /// <summary>
    /// 业务逻辑调用锁（按 GroupName 维度）：
    ///  - 防止同一业务逻辑被并发/重复进入；
    ///  - 锁被占用超过 30 秒（前一次调用卡死或异常未释放）时自动解锁，允许后续调用进入。
    /// 用法：TryAcquire(groupName) 返回 true 才执行 Execute，finally 中 Release(groupName)。
    /// </summary>
    public static class BusinessLock
    {
        /// <summary>自动解锁超时（秒）</summary>
        private const int ForceUnlockSeconds = 30;

        private class LockEntry
        {
            public SemaphoreSlim Semaphore = new SemaphoreSlim(1, 1);
            public DateTime AcquireTime = DateTime.MinValue;
        }

        private static readonly ConcurrentDictionary<string, LockEntry> _entries =
            new ConcurrentDictionary<string, LockEntry>(StringComparer.OrdinalIgnoreCase);

        /// <summary>尝试获取指定业务逻辑的调用锁。成功返回 true（调用方需在 finally 释放），超时或未超时被占用返回 false（跳过本次）。</summary>
        public static bool TryAcquire(string groupName)
        {
            if (string.IsNullOrWhiteSpace(groupName))
                return true; // 无 Group 名不参与锁控制

            var entry = _entries.GetOrAdd(groupName, _ => new LockEntry());

            // 非阻塞尝试获取
            if (entry.Semaphore.Wait(0))
            {
                entry.AcquireTime = DateTime.Now;
                return true;
            }

            // 锁被占用：检查是否超时，超时则强制解锁并重新获取
            lock (entry)
            {
                if ((DateTime.Now - entry.AcquireTime).TotalSeconds < ForceUnlockSeconds)
                    return false; // 未超时：重复进入被拦截

                // 超时强制解锁
                ForceRelease(entry);
                if (entry.Semaphore.Wait(0))
                {
                    entry.AcquireTime = DateTime.Now;
                    return true;
                }
                return false;
            }
        }

        /// <summary>释放指定业务逻辑的调用锁（调用方 finally 中调用）。</summary>
        public static void Release(string groupName)
        {
            if (string.IsNullOrWhiteSpace(groupName))
                return;
            if (_entries.TryGetValue(groupName, out var entry))
            {
                ForceRelease(entry);
            }
        }

        /// <summary>安全释放信号量（计数已满则忽略，避免 SynchronizationLockException 泄漏）。</summary>
        private static void ForceRelease(LockEntry entry)
        {
            try
            {
                entry.Semaphore.Release();
            }
            catch (SemaphoreFullException)
            {
                // 信号量已满（可能已被外部释放），忽略
            }
        }
    }
}