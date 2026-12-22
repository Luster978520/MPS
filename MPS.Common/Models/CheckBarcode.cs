using SqlSugar;
using System;

namespace MPS.Common.Models
{
    /// <summary>
    /// 校验条码（单行配置表：整个表只保留一条记录）。
    ///
    /// 存于 DB 库，由 <c>DbContext</c> 的 CodeFirst 自动建表。
    /// 「更新条码」= 调 MES 释放一枚新条码并覆盖本行；「编辑」= 手动改本行的条码文本。
    /// </summary>
    [SugarTable("CheckBarcode")]
    public class CheckBarcode
    {
        /// <summary>自增主键。</summary>
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int Id { get; set; }

        /// <summary>校验条码。</summary>
        [SugarColumn(Length = 128, IsNullable = true)]
        public string Barcode { get; set; }

        /// <summary>更新时间。</summary>
        [SugarColumn(IsNullable = true)]
        public DateTime UpdateTime { get; set; }
    }
}
