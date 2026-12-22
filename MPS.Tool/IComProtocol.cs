using System;

namespace MPS.Tool
{
    public interface IComProtocol
    {
        bool Connected { get; }
        void Connect();
        byte[] ReadBytes(int dbNr, int startAddr, int Length, out bool valid);
        void WriteBytes(int dbNr, int startAddr, byte[] content, out bool valid);
        void WriteBit(int dbNr, int startAddr, byte[] content, byte bit, out bool valid);
    }
}