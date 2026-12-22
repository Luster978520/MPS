namespace MPS.Tool
{
    /// <summary>
    /// 变量定义（数据库变量表的一行）。
    /// 数据库为权威源，Group 根据此定义构建 Tag 与 PLC 连接。
    /// </summary>
    public class TagDefinition
    {
        public string GroupName { get; set; }
        public string TagName { get; set; }
        public string Protocol { get; set; } = "SIEMENSS7";
        public string IP { get; set; }
        public string DataType { get; set; }
        public int DbNumber { get; set; }
        public int StartAddress { get; set; }
        public int Length { get; set; }
        public byte Bit { get; set; }
        public string Remark { get; set; }
    }
}