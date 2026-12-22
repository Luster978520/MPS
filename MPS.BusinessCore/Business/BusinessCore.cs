using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Threading;

using MPS.Tool;
using SqlSugar;
using MPS.Common;
using MPS.BusinessCore.Business;
namespace MPS.BusinessCore
{
    public class BusinessCore
    {
        /// <summary>重建互斥锁：防止两次重建并发交错（如连续修改变量触发多个 RebuildPlcCommunication）。</summary>
        private static readonly object _rebuildLock = new object();
        public PlcCommunication PlcComm { get; private set; }
        public BusinessDic BusinessDic { get; private set; }

        public BusinessCore()
        {
            //初始化数据库
            BusinessDic = new BusinessDic();
            this.PlcComm = new PlcCommunication(BusinessDic.PlcGroups, BusinessDic.PlcServer);
            this.PlcComm.PlcTriggerChanged += new EventHandler<PlcCommArgs>(TriggerChanged);
            this.PlcComm.UserChanged += new EventHandler<PlcCommArgs>(UserChanged);

            DbContext.ProgressErrorChange += new Action<string>(ProgressErrorChange);
            DbContext.ProgressInfoChange += new Action(ProgressInfoChange);

        }

        private void ProgressInfoChange()
        {
            InfoChanged?.Invoke("", "");
        }

        private void ProgressErrorChange(string obj)
        {
            ErrorOccured?.Invoke("", obj);
        }

        public Action<string, string> InfoChanged;
        public Action<string, string> ErrorOccured;


        private void UserChanged(object sender, PlcCommArgs e)
        {
            ThreadPool.QueueUserWorkItem(OnUserChange, e);
        }

        private void TriggerChanged(object sender, PlcCommArgs e)
        {
            ThreadPool.QueueUserWorkItem(OnTriggerChange, e);
        }

        /// <summary>
        /// 运行时重建 PLC 连接（模拟开关切换时调用）。
        /// 先停止当前轮询、清除 PnGroupManager 缓存、重新构建 BusinessDic，
        /// 然后用新 Groups 新建 PlcCommunication 并补齐事件绑定。
        /// </summary>
        public void RebuildPlcCommunication()
        {
            // 互斥：避免两次修改连续触发时两个重建流程交错（一个在 Reload 构造中、另一个又 Shutdown）
            lock (_rebuildLock)
            {
                PlcComm.Shutdown();

                PnGroupManager.Instance.RefreshAllGroups();

                BusinessDic.Reload();

                var oldTrigger = PlcComm.PlcTriggerChanged;
                var oldUser = PlcComm.UserChanged;
                PlcComm = new PlcCommunication(BusinessDic.PlcGroups, BusinessDic.PlcServer);
                PlcComm.PlcTriggerChanged += new EventHandler<PlcCommArgs>(TriggerChanged);
                PlcComm.UserChanged += new EventHandler<PlcCommArgs>(UserChanged);
            }
        }

        private void OnUserChange(object obj)
        {
            try
            {
                PlcCommArgs e = (PlcCommArgs)obj;
                if (BusinessDic.ProcessDics.ContainsKey(e.PlcGroup.GroupName))
                {
                    string result = string.Empty;
                    try
                    {
                        result = (string)e.TagValue;
                    }
                    catch (Exception)
                    {
                        ErrorOccured(e.PlcGroup.GroupName, "无法将PLC请求值转换为string类型");
                    }
                    if (string.IsNullOrEmpty(result))
                        return;
                    IPlcInProcess plcProgress = BusinessDic.ProcessDics[e.PlcGroup.GroupName];
                    if (plcProgress.ActionChanged == null || plcProgress.ActionChanged.GetInvocationList().Length == 0)
                    {
                        plcProgress.ActionChanged += new Action<string, string>(PlcActionChange);
                    }

                    if (plcProgress.ErrorOccured == null || plcProgress.ErrorOccured.GetInvocationList().Length == 0)
                    {
                        plcProgress.ErrorOccured += new Action<string, string>(PlcErrorOccured);
                    }
                    RunBusinessWithLock(plcProgress, e.PlcGroup);
                }
            }
            catch (Exception ex)
            {
                // 业务逻辑异常不得逃逸到 UnobservedTaskException（会触发进程强杀）
                try { DbContext.ErrorK("UserChange", "Log_UserChangeError", 9999, "全部日志", ex.Message); } catch { }
            }
        }

        private void OnTriggerChange(object obj)
        {
            try
            {
                PlcCommArgs e = (PlcCommArgs)obj;
                if (BusinessDic.ProcessDics.ContainsKey(e.PlcGroup.GroupName))
                {
                    bool result = false;
                    try
                    {
                        result = (bool)e.TagValue;
                    }
                    catch (Exception)
                    {
                        ErrorOccured(e.PlcGroup.GroupName, "无法将PLC请求值转换为Bool类型");
                    }
                    if (!result)
                        return;
                    IPlcInProcess plcProgress = BusinessDic.ProcessDics[e.PlcGroup.GroupName];
                    if (plcProgress.ActionChanged == null || plcProgress.ActionChanged.GetInvocationList().Length == 0)
                    {
                        plcProgress.ActionChanged += new Action<string, string>(PlcActionChange);
                    }

                    if (plcProgress.ErrorOccured == null || plcProgress.ErrorOccured.GetInvocationList().Length == 0)
                    {
                        plcProgress.ErrorOccured += new Action<string, string>(PlcErrorOccured);
                    }
                    RunBusinessWithLock(plcProgress, e.PlcGroup);
                }
            }
            catch (Exception ex)
            {
                // 业务逻辑异常不得逃逸到 UnobservedTaskException（会触发进程强杀）
                try { DbContext.ErrorK("TriggerChange", "Log_TriggerChangeError", 9999, "全部日志", ex.Message); } catch { }
            }
        }

        private void PlcErrorOccured(string groupName, string message)
        {
            ErrorOccured(groupName, message);
        }

        private void PlcActionChange(string groupName, string message)
        {
            InfoChanged(groupName, message);
        }

        /// <summary>
        /// 带执行锁调用业务逻辑（按 Group 名维度）。
        /// 防止同一业务在上一轮 Execute 未结束时被再次触发（无论是触发变量还是刷卡并发到达）。
        /// 尝试获取锁失败（前一轮仍在执行、未超时）时直接跳过本次触发。
        /// </summary>
        private void RunBusinessWithLock(IPlcInProcess plcProgress, Group group)
        {
            if (plcProgress == null || group == null)
                return;
            string key = group.GroupName;
            if (!BusinessLock.TryAcquire(key))
                return;   // 业务执行中（未超时），本次触发被拦截
            try
            {
                plcProgress.Execute(group);
            }
            finally
            {
                BusinessLock.Release(key);
            }
        }

    }
}
