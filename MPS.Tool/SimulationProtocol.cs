using System;
using System.Collections.Generic;

namespace MPS.Tool
{
    /// <summary>
    /// PLC 测试模拟协议。无真实 PLC 硬件时替代 SIEMENSS7 / SIEMENSS7PLUS，
    /// 通过内存字节缓冲 + 固定默认值生成可读可写数据，驱动业务逻辑跑通全流程。
    /// 由 Group 在全局模拟开关开启时自动选用。
    /// 每个 DB 分配与真实 S7 一致的最大块长 64KB（65536 字节），保证地址/长度与实际一致。
    /// </summary>
    public class SimulationProtocol : IComProtocol
    {
        private const int DbBlockSize = 65536;
        private readonly object _lock = new object();

        // dbNr -> byte[]（每个 DbNr 一整块 64K 缓冲，按地址定位，与真实 S7 DB 块大小一致）
        private readonly Dictionary<int, byte[]> _buffers = new Dictionary<int, byte[]>();

        public bool Connected { get; private set; }

        public SimulationProtocol(string ip)
        {
            Connected = true;
        }

        public void Connect()
        {
            Connected = true;
        }

        /// <summary>
        /// 每个 DbNr 维护一整块 64KB 缓冲。读取/写入按地址定位同一块，保证跨 tag 一致，
        /// 且任意 startAddr+length 都能取到默认数据，杜绝模拟下 NG。
        /// </summary>
        private byte[] GetOrCreate(int dbNr)
        {
            if (!_buffers.TryGetValue(dbNr, out var buf))
            {
                buf = new byte[DbBlockSize];
                Array.Clear(buf, 0, buf.Length);
                _buffers[dbNr] = buf;
            }
            return buf;
        }

        public byte[] ReadBytes(int dbNr, int startAddr, int length, out bool valid)
        {
            lock (_lock)
            {
                try
                {
                    var buf = GetOrCreate(dbNr);
                    var result = new byte[length];
                    Array.Copy(buf, startAddr, result, 0, Math.Min(length, Math.Max(0, buf.Length - startAddr)));
                    valid = Connected;
                    return result;
                }
                catch
                {
                    valid = Connected;
                    return new byte[length];
                }
            }
        }

        public void WriteBytes(int dbNr, int startAddr, byte[] content, out bool valid)
        {
            lock (_lock)
            {
                try
                {
                    var buf = GetOrCreate(dbNr);
                    Array.Copy(content, 0, buf, startAddr, Math.Min(content.Length, Math.Max(0, buf.Length - startAddr)));
                    valid = Connected;
                }
                catch
                {
                    valid = false;
                }
            }
        }

        public void WriteBit(int dbNr, int startAddr, byte[] content, byte bit, out bool valid)
        {
            lock (_lock)
            {
                try
                {
                    var buf = GetOrCreate(dbNr);
                    if (content.Length > 0 && startAddr < buf.Length)
                    {
                        byte mask = (byte)(1 << bit);
                        byte b = buf[startAddr];
                        if ((content[0] & mask) != 0) buf[startAddr] |= mask;
                        else buf[startAddr] &= (byte)~mask;
                    }
                    valid = Connected;
                }
                catch
                {
                    valid = false;
                }
            }
        }
    }
}