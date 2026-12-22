using System;

namespace MPS.Tool
{
  
    public class Tag : IComparable
    {
        public Connection Connection { get; private set; }
        public int Dbnr { get; private set; }
        public int StartAddress { get; private set; }
        public int DataLength { get; private set; }
        public DataType DataType { get; private set; }
        public byte DataBit { get; private set; }
        public string TagName { get; private set; }
        /// <summary>所属变量表(Group)名。用于区分不同变量表里同名同址的标签，避免跨表轮询去重误丢。</summary>
        public string GroupName { get; private set; }
        public TagResult Result { get; private set; }
        public string Remark { get; set; }

        public Tag(Connection connection, string tagName, int dbNr, int startAddress, int dateLength, DataType datatype, byte dateBit)
            : this(connection, tagName, dbNr, startAddress, dateLength, datatype, dateBit, null)
        {
        }

        public Tag(Connection connection, string tagName, int dbNr, int startAddress, int dateLength, DataType datatype, byte dateBit, string groupName)
        {
            this.Connection = connection;
            this.Dbnr = dbNr;
            this.DataLength = dateLength;
            this.DataType = datatype;
            this.DataBit = dateBit;
            this.StartAddress = startAddress;
            this.TagName = tagName;
            this.GroupName = groupName;

            switch (datatype)
            {
                case DataType.BIT:
                case DataType.BYTE:
                    DataLength = 1;
                    break;
                case DataType.UINT:
                case DataType.INT:
                    DataLength = 2;
                    break;
                case DataType.DINT:
                case DataType.UDINT:
                case DataType.REAL:
                    DataLength = 4;
                    break;
                case DataType.LREAL:
                    DataLength = 8;
                    break;
                case DataType.DTL:
                    DataLength = 12;
                    break;
                case DataType.STRING:
                case DataType.CHARARRAY:
                    DataLength = dateLength;
                    break;
            }

            Result = new TagResult();
            Result.SetAvailable(false);
            Result.SetValue(new object());
        }

        public void WriteValue(object obj)
        {
            Connection.WriteTagValue(this, obj);
        }

        public TagResult GetValue()
        {
            return Connection.ReadTag(this);
        }

        public override bool Equals(object obj)
        {
            if (obj is Tag temp)
            {
                return temp.TagName == TagName && temp.Dbnr == Dbnr && temp.StartAddress == StartAddress && temp.DataType == DataType && temp.Connection.Equals(Connection) && temp.DataBit == DataBit;
            }
            return false;
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = 17;
                hash = hash * 23 + (TagName?.GetHashCode() ?? 0);
                hash = hash * 23 + Dbnr;
                hash = hash * 23 + StartAddress;
                hash = hash * 23 + DataType.GetHashCode();
                hash = hash * 23 + (Connection?.GetHashCode() ?? 0);
                hash = hash * 23 + DataBit;
                return hash;
            }
        }

        public int CompareTo(object obj)
        {
            if (obj == null)
                return 1;
            Tag temp = obj as Tag;
            if (temp == null) return 1;
            if (temp.Dbnr != Dbnr)
                return Dbnr.CompareTo(temp.Dbnr);
            return StartAddress.CompareTo(temp.StartAddress);
        }
    }
}
