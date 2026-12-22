using System;
using SqlSugar;
using MPS.Tool;

namespace MPS.Common.AuthService.Model
{
    [SugarTable("u_operation_log")]
    public class UserOperationLog
    {
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int Id { get; set; }

        public string UserName { get; set; }

        public string EmployeeId { get; set; }

        [SugarColumn(IsNullable = true)]
        public string Level { get; set; }

        public Operation Operation { get; set; }

        public string ViewName { get; set; }

        [SugarColumn(ColumnDataType = "text")]
        public string Description { get; set; }

        [SugarColumn(IsNullable = true)]
        public string UserWorkstations { get; set; }

        [SugarColumn(IsNullable = true)]
        public string IpAddress { get; set; }

        [SugarColumn(IsNullable = true)]
        public Device DeviceInfo { get; set; }

        [SugarColumn(DefaultValue = "CURRENT_TIMESTAMP")]
        public DateTime CreateTime { get; set; }
    }
}
