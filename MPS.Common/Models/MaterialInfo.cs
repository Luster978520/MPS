using SqlSugar;
using System;

namespace MPS.Common.Models
{
    /// <summary>
    /// 物料信息（工位物料批次台账）。
    ///
    /// 存于本地配置库 LocalConfig，由 <c>DbContext</c> 的 CodeFirst 自动建表。
    /// 按「物料 PN」组织：同一 PN 下可有多条批次记录，界面左侧按 PN 分组展示。
    /// </summary>
    [SugarTable("MaterialInfo")]
    public class MaterialInfo
    {
        /// <summary>自增主键。</summary>
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int Id { get; set; }

        /// <summary>物料 PN（物料号）。界面左侧分组依据。</summary>
        [SugarColumn(Length = 128, IsNullable = true)]
        public string MaterialPN { get; set; }

        /// <summary>物料批次码。</summary>
        [SugarColumn(Length = 256, IsNullable = true)]
        public string MaterialBatch { get; set; }

        /// <summary>条码规则（用于解析该物料标签的规则标识）。</summary>
        [SugarColumn(Length = 256, IsNullable = true)]
        public string MaterialBarCodeRule { get; set; }

        /// <summary>是否启用。新建时默认启用；停用后不参与业务使用。</summary>
        [SugarColumn(IsNullable = false)]
        public bool IsEnabled { get; set; }

        /// <summary>备注。</summary>
        [SugarColumn(Length = 512, IsNullable = true)]
        public string Remark { get; set; }

        /// <summary>创建人（操作员账号）。</summary>
        [SugarColumn(Length = 64, IsNullable = true)]
        public string Creator { get; set; }

        /// <summary>创建时间。</summary>
        [SugarColumn(IsNullable = true)]
        public DateTime CreateDate { get; set; }

        /// <summary>最近修改人。</summary>
        [SugarColumn(Length = 64, IsNullable = true)]
        public string Modifier { get; set; }

        /// <summary>最近修改时间。</summary>
        [SugarColumn(IsNullable = true)]
        public DateTime? ModifyDate { get; set; }
    }
}
