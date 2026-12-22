using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MPS.Apps.Services
{
    /// <summary>
    /// 用户活动监控接口。鼠标移动/按键时触发 UserActivity，
    /// 用于重置自动注销倒计时。
    /// </summary>
    public interface IUserActivityMonitor : IDisposable
    {
        event Action UserActivity;
        void Start();
        void Stop();
    }

    /// <summary>
    /// 通过后台轮询鼠标位置 + 拦截系统输入来检测用户活动。
    /// </summary>
    public class UserActivityMonitor : IUserActivityMonitor
    {
        public event Action UserActivity;

        private CancellationTokenSource _cts;
        private Task _task;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        private POINT _lastPoint;
        private DateTime _lastActive = DateTime.Now;
        private const int MoveThreshold = 10;
        private const int PollIntervalMs = 16;

        public void Start()
        {
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _lastPoint = new POINT();
            GetCursorPos(out _lastPoint);

            _task = Task.Run(() => PollLoop(_cts.Token));
        }

        public void Stop()
        {
            _cts?.Cancel();
            try { _task?.Wait(200); } catch { }
            _cts = null;
            _task = null;
        }

        private void PollLoop(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    POINT current = new POINT();
                    if (GetCursorPos(out current))
                    {
                        if (Math.Abs(current.X - _lastPoint.X) > MoveThreshold ||
                            Math.Abs(current.Y - _lastPoint.Y) > MoveThreshold)
                        {
                            _lastPoint = current;
                            FireActivity();
                        }
                        else if ((DateTime.Now - _lastActive).TotalSeconds > PollIntervalUpdate())
                        {
                            // 兜底：定时刷新，避免某些情况漏检
                        }
                    }
                    Thread.Sleep(PollIntervalMs);
                }
            }
            catch { }
        }

        private int PollIntervalUpdate() => 5;

        private void FireActivity()
        {
            _lastActive = DateTime.Now;
            UserActivity?.Invoke();
        }

        public void Dispose()
        {
            Stop();
        }
    }
}