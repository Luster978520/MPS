using SqlSugar;

namespace MPS.Common.AuthService.Model
{
    /// <summary>
    /// 变量表（数据库权威源）。替代原 Config\Tags\*.csv 文件。
    /// </summary>
    [SugarTable("TagDefinition")]
    public class TagDefEntity
    {
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int Id { get; set; }

        [SugarColumn(IsNullable = false, Length = 100)]
        public string GroupName { get; set; }

        [SugarColumn(IsNullable = false, Length = 100)]
        public string TagName { get; set; }

        [SugarColumn(IsNullable = false, Length = 50)]
        public string Protocol { get; set; } = "SIEMENSS7";

        [SugarColumn(IsNullable = false, Length = 50)]
        public string IP { get; set; }

        [SugarColumn(IsNullable = false, Length = 50)]
        public string DataType { get; set; }

        [SugarColumn(IsNullable = false)]
        public int DbNumber { get; set; }

        [SugarColumn(IsNullable = false)]
        public int StartAddress { get; set; }

        [SugarColumn(IsNullable = false)]
        public int Length { get; set; }

        [SugarColumn(IsNullable = false)]
        public byte Bit { get; set; }

        [SugarColumn(IsNullable = true, Length = 256)]
        public string Remark { get; set; }
    }
}