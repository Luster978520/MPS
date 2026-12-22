#pragma warning disable 0618
using System;
using System.Collections;
using S7Plc = S7.Net.Plc;
using S7DataType = S7.Net.DataType;
using S7CpuType = S7.Net.CpuType;

namespace MPS.Tool
{
    /// <summary>
    /// 基于 S7netplus (S7.Net Plus) 的 Siemens S7 通信实现。
    /// 与 SiemensS7（libnodave）实现同一 IComProtocol 接口，可随时切换使用。
    /// 切换方式：数据库 TagDefinition.Protocol = "SIEMENSS7PLUS"。
    ///
    /// 兼容性说明：
    /// 1) lib\S7.Net.dll 为官方 S7.Net Plus 0.20.0，程序集清单记录依赖
    ///    System.Memory 4.0.1.2 / System.Buffers 4.0.3.0，而 lib 提供 4.0.5.0。
    ///    .NET Framework 不会自动向上滚动版本，须由 App.config 的
    ///    assemblyBinding 做 bindingRedirect（见 MPS.Apps.exe.Config），否则运行时
    ///    抛 FileLoadException（程序集清单定义与引用不匹配）。
    /// 2) 本类刻意使用 S7.Net 的同步 API（Open/ReadBytes/WriteBytes/WriteBit），
    ///    以匹配 IComProtocol 的同步契约；这些 API 在新版被标记为 Obsolete，
    ///    因此在文件头关闭 CS0618 警告。
    /// </summary>
    public class SiemensS7Plus : IComProtocol
    {
        private readonly object _ioLock = new object();
        private S7Plc _plc;

        private readonly S7CpuType _cpuType;
        private readonly short _rack;
        private readonly short _slot;

        public string IP { get; private set; }

        public SiemensS7Plus(string ip, S7CpuType cpuType = S7CpuType.S71200, short rack = 0, short slot = 1)
        {
            this.IP = ip;
            _cpuType = cpuType;
            _rack = rack;
            _slot = slot;
        }

        public S7CpuType CpuType => _cpuType;

        public bool Connected
        {
            get
            {
                lock (_ioLock)
                {
                    return _plc != null && _plc.IsConnected;
                }
            }
        }

        public void Connect()
        {
            lock (_ioLock)
            {
                try
                {
                    if (_plc == null)
                    {
                        _plc = new S7Plc(_cpuType, IP, _rack, _slot);
                    }

                    if (!_plc.IsConnected)
                    {
                        _plc.Open();
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception($"In class SiemensS7Plus, Func: Connect, Error: {ex.Message}", ex);
                }
            }
        }

        public byte[] ReadBytes(int dbNr, int startAddr, int length, out bool valid)
        {
            lock (_ioLock)
            {
                valid = true;
                try
                {
                    if (_plc != null && _plc.IsConnected)
                    {
                        byte[] buffer = _plc.ReadBytes(S7DataType.DataBlock, dbNr, startAddr, length);
                        if (buffer == null || buffer.Length != length)
                        {
                            valid = false;
                            return new byte[0];
                        }
                        return buffer;
                    }
                    valid = false;
                    return new byte[0];
                }
                catch (S7.Net.PlcException)
                {
                    TryReconnect();
                    valid = Connected;
                    return new byte[0];
                }
                catch (Exception ex)
                {
                    TryReconnect();
                    valid = Connected;
                    throw new Exception($"In SiemensS7Plus ReadBytes: {ex.Message}", ex);
                }
            }
        }

        public void WriteBytes(int dbNr, int startAddr, byte[] content, out bool valid)
        {
            lock (_ioLock)
            {
                valid = true;
                if (content == null)
                {
                    valid = false;
                    return;
                }
                try
                {
                    if (_plc != null && _plc.IsConnected)
                    {
                        _plc.WriteBytes(S7DataType.DataBlock, dbNr, startAddr, content);
                    }
                    else
                    {
                        valid = false;
                    }
                }
                catch (S7.Net.PlcException)
                {
                    TryReconnect();
                    valid = Connected;
                }
                catch (Exception ex)
                {
                    TryReconnect();
                    valid = Connected;
                    throw new Exception($"In SiemensS7Plus WriteBytes: {ex.Message}", ex);
                }
            }
        }

        public void WriteBit(int dbNr, int startAddr, byte[] content, byte bit, out bool valid)
        {
            lock (_ioLock)
            {
                valid = true;
                if (content == null)
                {
                    valid = false;
                    return;
                }
                try
                {
                    bool value = false;
                    if (content.Length > 0)
                    {
                        BitArray ba = new BitArray(content);
                        value = ba.Get(bit);
                    }

                    if (_plc != null && _plc.IsConnected)
                    {
                        _plc.WriteBit(S7DataType.DataBlock, dbNr, startAddr, bit, value);
                    }
                    else
                    {
                        valid = false;
                    }
                }
                catch (S7.Net.PlcException)
                {
                    TryReconnect();
                    valid = Connected;
                }
                catch (Exception ex)
                {
                    TryReconnect();
                    valid = Connected;
                    throw new Exception($"In SiemensS7Plus WriteBit: {ex.Message}", ex);
                }
            }
        }

        private void TryReconnect()
        {
            try
            {
                if (_plc == null)
                {
                    _plc = new S7Plc(_cpuType, IP, _rack, _slot);
                }
                _plc.Close();
                _plc.Open();
            }
            catch
            {
            }
        }
    }
}
