using SqlSugar;
using System;

namespace MPS.Common.Models
{
    /// <summary>
    /// 曲线过程采样记录（每 2 秒一条）。
    ///
    /// 存于 DB 库，由 <c>DbContext</c> 的 CodeFirst 自动建表（表名 CurveProcessRecord）。
    /// 采集线程每轮写入一条；采集结束后把本轮采样导出为 CSV 到 MESDATA。
    ///
    /// 字段命名与具体业务解耦：不出现「加热/温度」等专有词，
    /// 各曲线点位统一为 CurveValue1 ~ CurveValue16，便于其他工序复用同一张表。
    /// </summary>
    [SugarTable("CurveProcessRecord")]
    public class CurveProcessRecord
    {
        /// <summary>自增主键。</summary>
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int Id { get; set; }

        /// <summary>SFC（托盘号）。</summary>
        [SugarColumn(Length = 128, IsNullable = true)]
        public string Sfc { get; set; }

        /// <summary>位置（库位号 / 工位位置）。</summary>
        [SugarColumn(Length = 64, IsNullable = true)]
        public string Position { get; set; }

        /// <summary>当前阶段。</summary>
        [SugarColumn(IsNullable = true)]
        public int Stage { get; set; }

        /// <summary>曲线均值。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveAverage { get; set; }

        /// <summary>曲线点位 1。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue1 { get; set; }
        /// <summary>曲线点位 2。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue2 { get; set; }
        /// <summary>曲线点位 3。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue3 { get; set; }
        /// <summary>曲线点位 4。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue4 { get; set; }
        /// <summary>曲线点位 5。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue5 { get; set; }
        /// <summary>曲线点位 6。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue6 { get; set; }
        /// <summary>曲线点位 7。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue7 { get; set; }
        /// <summary>曲线点位 8。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue8 { get; set; }
        /// <summary>曲线点位 9。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue9 { get; set; }
        /// <summary>曲线点位 10。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue10 { get; set; }
        /// <summary>曲线点位 11。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue11 { get; set; }
        /// <summary>曲线点位 12。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue12 { get; set; }
        /// <summary>曲线点位 13。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue13 { get; set; }
        /// <summary>曲线点位 14。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue14 { get; set; }
        /// <summary>曲线点位 15。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue15 { get; set; }
        /// <summary>曲线点位 16。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValue16 { get; set; }

        /// <summary>曲线上限（PLC 给定，用于画参考线）。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValueUpperLimit { get; set; }

        /// <summary>曲线下限（PLC 给定，用于画参考线）。</summary>
        [SugarColumn(IsNullable = true)]
        public double CurveValueLowerLimit { get; set; }

        /// <summary>采样时刻。</summary>
        [SugarColumn(IsNullable = true)]
        public DateTime RecordTime { get; set; }
    }
}
