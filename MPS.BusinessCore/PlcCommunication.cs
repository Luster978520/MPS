using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MPS.Tool;
using System.Threading;
using MPS.Common;
using System.Diagnostics;

namespace MPS.BusinessCore
{
    public class PlcCommunication
    {
        //定义触发器变化事件
        public EventHandler<PlcCommArgs> PlcTriggerChanged;
        public EventHandler<PlcCommArgs> UserChanged;
        public EventHandler ConnectedChangd;

        Dictionary<Tag, Group> GroupDic = new Dictionary<Tag, Group>();
        //plc变量组
        public List<Group> Groups { get; private set; }
        public Server PlcServer { get; private set; }

        // 统一控制 PLC 监控线程的退出（对应 Connection 轮询的 _cancelTask）
        private readonly CancellationTokenSource _cancelToken = new CancellationTokenSource();
        public CancellationToken CancelToken => _cancelToken.Token;

        public List<Tag> HeartBeat { get; private set; }
        public PlcCommunication(List<Group> groups, Server server)
        {
            this.PlcServer = server;
            this.Groups = groups;
            triggersTemp = new List<object>();
            triggers = new List<Tag>();
            CardIdTemp = new List<object>();
            cardId = new List<Tag>();


            heartBeats = new List<Tag>();
            //一个线程刷新变量值
            foreach (var group in Groups)
            {
                foreach (var tag in group.Tags)
                {
                    if (tag.TagName.Contains("DataRequest"))
                    {
                        triggers.Add(tag);
                        triggersTemp.Add(new object());
                        GroupDic[tag] = group;
                    }
                    if (tag.TagName.Contains("HeartBeat"))
                    {
                        heartBeats.Add(tag);
                        GroupDic[tag] = group;
                    }
                    if (tag.TagName.Contains("UserCardId"))
                    {
                        cardId.Add(tag);
                        CardIdTemp.Add(new object());
                        GroupDic[tag] = group;
                    }
    
                }
            }
            //一个线程处理公共信号

            Task.Run(() => PlcTagMonitor(), _cancelToken.Token);
            Task.Run(() => PlcCommonTag(), _cancelToken.Token);

        }

        /// <summary>停止 PLC 监控线程（App 退出或重建时调用，避免线程泄漏）。</summary>
        public void Shutdown()
        {
            try { _cancelToken.Cancel(); } catch { }
        }
        List<object> triggersTemp;
        List<Tag> triggers;
        List<Tag> heartBeats;
        bool isFirstCycle = true;
        bool heartBeatFlag;
        bool connected = false;

        List<object> CardIdTemp;
        List<Tag> cardId;

        public bool Connected
        {
            get
            {
                bool connected = true;
                if (PlcServer?.Connections != null)
                {
                    foreach (var item in PlcServer.Connections)
                    {
                        if (!item.Connected)
                        {
                            connected = false;
                        }
                    }
                }
                return connected;
            }
        }

public void PlcTagMonitor()
        {
            var ipList = PlcServer?.Connections != null
                ? string.Join(",", PlcServer.Connections.Select(c => c.IP))
                : "";
            DbContext.InfoK("心跳", "Log_SysRestartConnecting", 9999, "全部日志", ipList);


            while (!_cancelToken.IsCancellationRequested)
            {

                try
                {                  
                    if (connected != Connected)
                    {
                        connected = Connected;
                        if (!connected)
                        {
                            DbContext.ErrorK("心跳", "Log_SysConnectFailed", 9999, "全部日志", ipList);

                        }
                        else
                        {
                            DbContext.InfoK("心跳", "Log_SysConnected", 9999, "全部日志", ipList);

                        }
                        ConnectedChangd?.Invoke(this, new EventArgs());
                    }
                    if (!Connected)
                    {
                        isFirstCycle = true;
                    }
                    else
                    {
                        if (isFirstCycle)
                        {
                            isFirstCycle = false;
                            for (int i = 0; i < triggers.Count; i++)
                            {
                                if (triggers[i].Result.Available)
                                {
                                    triggersTemp[i] = triggers[i].Result.Value.ToString();
                                }
                                else
                                {
                                    isFirstCycle = true;
                                    continue;
                                }

                            }
                            for (int i = 0; i < cardId.Count; i++)
                            {
                                if (cardId[i].Result.Available)
                                {
                                    CardIdTemp[i] = cardId[i].Result.Value.ToString();
                                }
                                else
                                {
                                    isFirstCycle = true;
                                    continue;
                                }

                            }
                        }
                        else
                        {
                            ProcesTagChange();
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 单次轮询异常不终止主循环，避免因PLC短暂异常导致监控线程退出
                    try { DbContext.ErrorK("心跳", "Log_PlcPollError", 9999, "全部日志", ex.Message); } catch { }
                }
                finally
                {
                    Thread.Sleep(50);
                }
            }
        }
        public void PlcCommonTag()
        {
            DateTime dtNow = DateTime.Now;
            while (!_cancelToken.IsCancellationRequested)
            {
                try
                {
                    if (Connected)
                    {
                        TimeSpan sp = DateTime.Now.Subtract(dtNow);
                        if (sp.TotalMilliseconds > 1000)
                        {
                            dtNow = DateTime.Now;
                            heartBeatFlag = !heartBeatFlag;
                            foreach (var item in heartBeats)
                            {
                                item.WriteValue(heartBeatFlag);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 心跳写入异常不影响心跳线程继续运行
                    try { DbContext.ErrorK("心跳", "Log_HeartBeatWriteError", 9999, "全部日志", ex.Message); } catch { }
                }
                finally
                {
                    Thread.Sleep(100);
                }
            }
        }

        private void ProcesTagChange()
        {
            for (int i = 0; i < triggers.Count; i++)
            {
                if (!triggers[i].Result.Available) continue;

                string currentValue = triggers[i].Result.Value?.ToString() ?? string.Empty;
                string tempValue = triggersTemp[i]?.ToString() ?? string.Empty;

                if (tempValue != currentValue)
                    {
                        triggersTemp[i] = currentValue;
                        if (GroupDic.TryGetValue(triggers[i], out var g))
                            PlcTriggerChanged?.Invoke(this, new PlcCommArgs(g, triggers[i].Result.Value));
                    }
                else
                {
                    triggersTemp[i] = currentValue;
                }

            }
            for (int i = 0; i < cardId.Count; i++)
            {
                if (!cardId[i].Result.Available) continue;

                string currentValue = cardId[i].Result.Value?.ToString() ?? string.Empty;
                string tempValue = CardIdTemp[i]?.ToString() ?? string.Empty;

                if (tempValue != currentValue)
                {
                    CardIdTemp[i] = currentValue;
                    if (GroupDic.TryGetValue(cardId[i], out var g))
                        UserChanged?.Invoke(this, new PlcCommArgs(g, cardId[i].Result.Value));

                }
                else
                {
                    CardIdTemp[i] = currentValue;
                }

            }

        }
    }
}
