using SqlSugar;
using System;
using Newtonsoft.Json;
using System.Collections.Generic;

namespace MPS.Common.Models
{
    /// <summary>
    /// 本地数据存储实体类
    /// 每次业务逻辑执行只存一行：整批参数（名称/类型/值）以 JSON 数组形式存储于 UploadDataValue(jsonb) 列。
    /// </summary>
    [SugarTable("UploadData")]

    public class UploadData
    {
        /// <summary>
        /// 主键ID
        /// </summary>
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int ID { get; set; }

        /// <summary>
        /// 条码
        /// </summary>
        [SugarColumn(Length = 30)]
        public string SFC { get; set; }

        /// <summary>
        /// 上传接口（实际调用的接口函数名，按 GroupName+Step 从配置解析）
        /// </summary>
        [SugarColumn(Length = 50)]
        public string InterfaceName { get; set; }

        /// <summary>
        /// 数据组组别（MesTagConfig.DataGroup），同一批次不同数据组分行存储；无组别为空。
        /// </summary>
        [SugarColumn(Length = 50, IsNullable = true)]
        public string DataGroup { get; set; }

        /// <summary>
        /// 工位名称
        /// </summary>
        [SugarColumn(Length = 20)]
        public string StationName { get; set; }

        /// <summary>
        /// 整批参数，形如 [{ "name":"...", "type":"NUMBER", "value":"..." }]
        /// 以 JSON 形式存储。仅声明 IsJson=true，由 SqlSugar 按目标数据库自动选择
        /// 合适的 JSON 列类型（PostgreSQL=jsonb、MySQL=JSON、SQL Server=nvarchar(max) 等），
        /// 避免硬编码 jsonb 导致换库时报"未知数据类型"。
        /// </summary>
        [SugarColumn(IsJson = true)]
        public string UploadDataValue { get; set; }

        /// <summary>
        /// 参数数量（用于界面展示，不落库）
        /// </summary>
        [SugarColumn(IsIgnore = true)]
        public int ParameterCount => GetParameters().Count;

        /// <summary>
        /// 时间
        /// </summary>
        [SugarColumn(DefaultValue = "CURRENT_TIMESTAMP")]
        public DateTime Time { get; set; }

        /// <summary>
        /// 单个上传参数项（用于序列化为 JSON 数组元素）
        /// </summary>
        public class UploadParameterItem
        {
            public string name { get; set; }
            public string type { get; set; }
            public string value { get; set; }
            /// <summary>上限（可选，用于 UI 标红超限值）</summary>
            public double? upperLimit { get; set; }
            /// <summary>下限（可选，用于 UI 标红超限值）</summary>
            public double? lowerLimit { get; set; }
            /// <summary>是否校验上下限（存储时来自配置项的“是否校验”勾选）。true 时若值超出上下限会在界面标红。</summary>
            public bool isCheck { get; set; }
            /// <summary>所属数据收集组（DataGroup），用于标识该参数上传到哪个收集组；可为空。</summary>
            public string dataGroup { get; set; }

            /// <summary>
            /// 类型显示文本：兼容 "NUMBER"/"0" 等多种存储形式，统一返回枚举名（如 NUMBER、TEXT…）。
            /// 旧数据 type 存的是枚举整数值（"0"），新数据存枚举名（"NUMBER"）。未知值原样返回。
            /// </summary>
            public string TypeDisplay
            {
                get
                {
                    if (string.IsNullOrWhiteSpace(type)) return type ?? "";
                    if (int.TryParse(type, out int idx))
                    {
                        string n = Enum.IsDefined(typeof(MPS.Tool.ParameterDataType), idx)
                            ? ((MPS.Tool.ParameterDataType)idx).ToString()
                            : null;
                        if (n != null) return n;
                    }
                    return type;
                }
            }
        }

        /// <summary>
        /// 将 UploadDataValue 反序列化为参数项数组。
        /// 兼容两种存储形态：直接存 JSON 数组（"[]"）或被 jsonb 包成 JSON 字符串（"[...]"）。
        /// </summary>
        public List<UploadParameterItem> GetParameters()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(UploadDataValue))
                    return new List<UploadParameterItem>();

                var token = Newtonsoft.Json.Linq.JToken.Parse(UploadDataValue);
                // 若最外层是 JSON 字符串（值是数组文本），取其内容再解析
                if (token.Type == Newtonsoft.Json.Linq.JTokenType.String)
                {
                    string inner = token is Newtonsoft.Json.Linq.JValue jv
                        ? (jv.Value as string)
                        : null;
                    if (string.IsNullOrWhiteSpace(inner))
                        return new List<UploadParameterItem>();
                    token = Newtonsoft.Json.Linq.JToken.Parse(inner);
                }

                if (token.Type != Newtonsoft.Json.Linq.JTokenType.Array)
                    return new List<UploadParameterItem>();

                var list = token.ToObject<List<UploadParameterItem>>();
                return list ?? new List<UploadParameterItem>();
            }
            catch
            {
                return new List<UploadParameterItem>();
            }
        }
    }
}