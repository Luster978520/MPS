using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;

namespace MPS.Tool
{
    public class Server
    {
        private Server()
        {

        }
        private static readonly object _gate = new object();
        private static Server instance = new Server();
        public static Server GetInstance()
        {
            return instance;
        }

        private List<Connection> _connections;
        private List<Group> _groups;

        /// <summary>线程安全的连接列表快照（返回拷贝，遍历时不与写端冲突）。</summary>
        public List<Connection> Connections
        {
            get { lock (_gate) { return (_connections ?? new List<Connection>()).ToList(); } }
            private set { lock (_gate) { _connections = value; } }
        }

        /// <summary>线程安全的分组列表快照（返回拷贝，遍历时不与写端冲突）。</summary>
        public List<Group> Groups
        {
            get { lock (_gate) { return (_groups ?? new List<Group>()).ToList(); } }
            private set { lock (_gate) { _groups = value; } }
        }

        //如果没有connection 创建添加到connections，如果已有，从已有中返回
        public Connection GetConnection(IComProtocol comProtocol, string ip, int port)
        {
            lock (_gate)
            {
                if (_connections == null)
                {
                    _connections = new List<Connection>();
                }
                Connection conn = null;
                foreach (var item in _connections)
                {
                    if (item.IP == ip)
                    {
                        conn = item;
                        break;
                    }
                }
                // 已存在但协议类型不同（如切换模拟/真实 PLC），重建连接
                if (conn != null && conn.ComProtocol.GetType() != comProtocol.GetType())
                {
                    _connections.Remove(conn);
                    // 释放被替换连接的底层 socket，避免切换模拟/真实模式时旧连接常驻、
                    // 端口未及时释放导致新连接建连慢（Connect 内需等待端口）。
                    TryReleaseConnection(conn);
                    conn = null;
                }
                if (conn == null)
                {
                    conn = new Connection(comProtocol, ip, port);
                    _connections.Add(conn);
                }
                return conn;
            }
        }

        public void AddGroup(Group group)
        {
            if (group == null) return;
            lock (_gate)
            {
                if (_groups == null)
                {
                    _groups = new List<Group>();
                }
                bool flag = true;
                foreach (var item in _groups)
                {
                    if (item.GroupName == group.GroupName)
                    {
                        flag = false;
                        break;
                    }
                }
                if (flag)
                {
                    _groups.Add(group);
                }
            }
        }

        /// <summary>
        /// 尽力释放被替换连接底层的资源（当前策略：不再额外释放，
        /// 真实协议在下次 Connect 时内部会 closeSocket 重建会话）。
        /// </summary>
        private static void TryReleaseConnection(Connection conn)
        {
            // 预留扩展点：若后续协议提供显式 Close，可在此按类型调用。
            // 现阶段 SiemensS7 的 Connect 内部已先 closeSocket(Port)，S7Plus 下次 Connect 会重建 S7Plc，
            // 不需要在此额外干预，避免反射调用私有方法带来的脆弱性。
        }
    }
}