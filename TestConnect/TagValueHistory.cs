using System;
using System.Collections.Generic;
using MPS.Tool;

namespace TestComm
{
    /// <summary>
    /// Tag 历史数据点
    /// </summary>
    public class TagHistoryPoint
    {
        /// <summary>
        /// 时间戳
        /// </summary>
        public DateTime Timestamp { get; set; }

        /// <summary>
        /// 数值（转换为double存储）
        /// </summary>
        public double Value { get; set; }

        /// <summary>
        /// 原始值对象
        /// </summary>
        public object OriginalValue { get; set; }

        public TagHistoryPoint(DateTime timestamp, double value, object originalValue)
        {
            Timestamp = timestamp;
            Value = value;
            OriginalValue = originalValue;
        }
    }

    /// <summary>
    /// Tag 历史数据管理类 - 永久保留所有数据
    /// </summary>
    public class TagValueHistory
    {
        private readonly List<TagHistoryPoint> _history;
        private readonly Tag _tag;

        /// <summary>
        /// 关联的 Tag
        /// </summary>
        public Tag Tag => _tag;

        /// <summary>
        /// Tag 名称
        /// </summary>
        public string TagName => _tag?.TagName ?? "Unknown";

        /// <summary>
        /// 数据类型
        /// </summary>
        public DataType DataType => _tag?.DataType ?? DataType.NONE;

        /// <summary>
        /// 历史数据点数量
        /// </summary>
        public int Count => _history.Count;

        /// <summary>
        /// 历史数据列表（只读副本）
        /// </summary>
        public IReadOnlyList<TagHistoryPoint> History => _history.AsReadOnly();

        /// <summary>
        /// 最早记录时间
        /// </summary>
        public DateTime? FirstRecordTime => _history.Count > 0 ? _history[0].Timestamp : (DateTime?)null;

        /// <summary>
        /// 最新记录时间
        /// </summary>
        public DateTime? LastRecordTime => _history.Count > 0 ? _history[_history.Count - 1].Timestamp : (DateTime?)null;

        public TagValueHistory(Tag tag)
        {
            _tag = tag ?? throw new ArgumentNullException(nameof(tag));
            _history = new List<TagHistoryPoint>();
        }

        /// <summary>
        /// 添加新的数据点
        /// </summary>
        public void AddPoint(DateTime timestamp, object value)
        {
            double numericValue = ConvertToDouble(value, _tag.DataType);
            _history.Add(new TagHistoryPoint(timestamp, numericValue, value));
        }

        /// <summary>
        /// 获取指定时间范围内的数据点
        /// </summary>
        public List<TagHistoryPoint> GetPointsInRange(DateTime startTime, DateTime endTime)
        {
            return _history.FindAll(p => p.Timestamp >= startTime && p.Timestamp <= endTime);
        }

        /// <summary>
        /// 获取最近 N 个数据点
        /// </summary>
        public List<TagHistoryPoint> GetRecentPoints(int count)
        {
            if (count <= 0) return new List<TagHistoryPoint>();
            if (count >= _history.Count) return new List<TagHistoryPoint>(_history);

            return _history.GetRange(_history.Count - count, count);
        }

        /// <summary>
        /// 清除所有历史数据
        /// </summary>
        public void Clear()
        {
            _history.Clear();
        }

        /// <summary>
        /// 将对象值转换为 double
        /// </summary>
        public static double ConvertToDouble(object value, DataType dataType)
        {
            try
            {
                switch (dataType)
                {
                    case DataType.BIT:
                        return (bool)value ? 1.0 : 0.0;
                    case DataType.BYTE:
                        return Convert.ToDouble(value);
                    case DataType.UINT:
                        return Convert.ToDouble(value);
                    case DataType.INT:
                        return Convert.ToDouble(value);
                    case DataType.DINT:
                        return Convert.ToDouble(value);
                    case DataType.UDINT:
                        return Convert.ToDouble(value);
                    case DataType.REAL:
                        return Convert.ToDouble(value);
                    case DataType.LREAL:
                        return Convert.ToDouble(value);
                    default:
                        throw new NotSupportedException($"数据类型 {dataType} 不支持转换为数值");
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"无法将 {dataType} 类型的值 '{value}' 转换为数值: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 检查数据类型是否支持曲线显示（非字符串类型）
        /// </summary>
        public static bool IsSupportedDataType(DataType dataType)
        {
            switch (dataType)
            {
                case DataType.BIT:
                case DataType.BYTE:
                case DataType.UINT:
                case DataType.INT:
                case DataType.DINT:
                case DataType.UDINT:
                case DataType.REAL:
                case DataType.LREAL:
                    return true;
                default:
                    return false;
            }
        }
    }
}
