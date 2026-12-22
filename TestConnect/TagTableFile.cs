using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MPS.Tool;

namespace TestComm
{
    /// <summary>
    /// 变量表本地文件读写（CSV 文本，逗号分隔）。
    ///
    /// 文件格式（首行为表头，后续每行一条变量定义）：
    ///   TagName,Protocol,IP,DataType,DbNumber,StartAddress,Length,Bit,MesName,MesDataType,LowerLimit,UpperLimit,IsChecked,IsUpload
    ///
    /// 说明：
    ///  - 只有前 8 列（TagName..Bit）参与 Group 构建；Mes* / LowerLimit / UpperLimit / IsChecked / IsUpload
    ///    为 MES 采集相关字段，本工具仅透传导出（读取时忽略），保证导出的示例文件与实际变量表字段对齐。
    ///  - 编码固定 UTF-8（不带 BOM），与现场工具链一致；读取时自动兼容 UTF-8 BOM。
    /// </summary>
    internal static class TagTableFile
    {
        /// <summary>标准表头（导出示例文件时使用）。</summary>
        public const string Header =
            "TagName,Protocol,IP,DataType,DbNumber,StartAddress,Length,Bit,MesName,MesDataType,LowerLimit,UpperLimit,IsChecked,IsUpload";

        /// <summary>变量表文件默认所在目录：exe 目录下的 Config。</summary>
        public static string DefaultConfigDir
            => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config");

        /// <summary>
        /// 从本地文件读取变量定义。
        /// 解析失败的整行会被跳过（不阻断整体加载），并可通过 skipped 返回数量。
        /// </summary>
        public static List<TagDefinition> Read(string filePath, string groupName, out int skipped)
        {
            skipped = 0;
            var result = new List<TagDefinition>();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return result;

            string[] lines;
            try
            {
                lines = File.ReadAllLines(filePath, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                throw new IOException($"读取变量表失败：{ex.Message}", ex);
            }

            bool headerSkipped = false;
            foreach (var raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;

                // 首行若为表头则跳过
                if (!headerSkipped)
                {
                    headerSkipped = true;
                    if (raw.TrimStart().StartsWith("TagName", StringComparison.OrdinalIgnoreCase))
                        continue;
                }

                var cols = raw.Split(',');
                if (cols.Length < 8)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    string tagName = cols[0].Trim();
                    if (string.IsNullOrEmpty(tagName))
                    {
                        skipped++;
                        continue;
                    }

                    string protocol = cols[1].Trim();
                    if (string.IsNullOrEmpty(protocol)) protocol = "SIEMENSS7";

                    string ip = cols[2].Trim();
                    string dataType = NormalizeDataType(cols[3].Trim());

                    if (!int.TryParse(cols[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dbNumber) ||
                        !int.TryParse(cols[5].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int startAddress) ||
                        !int.TryParse(cols[6].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int length))
                    {
                        skipped++;
                        continue;
                    }

                    byte bit = 0;
                    if (cols.Length > 7 && !string.IsNullOrWhiteSpace(cols[7]))
                        byte.TryParse(cols[7].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out bit);

                    result.Add(new TagDefinition
                    {
                        GroupName = groupName,
                        TagName = tagName,
                        Protocol = protocol,
                        IP = ip,
                        DataType = dataType,
                        DbNumber = dbNumber,
                        StartAddress = startAddress,
                        Length = length,
                        Bit = bit
                    });
                }
                catch
                {
                    skipped++;
                }
            }

            // 预校验：DataType 必须能解析为 MPS.Tool.DataType 枚举，否则 Group 构造会抛异常导致整组失败。
            // 这里剔除无效类型的行（计入 skipped），保证其余变量可正常加载。
            var valid = new List<TagDefinition>(result.Count);
            foreach (var d in result)
            {
                if (Enum.TryParse((d.DataType ?? "").Trim().ToUpperInvariant(), out DataType _))
                    valid.Add(d);
                else
                    skipped++;
            }
            return valid;
        }

        /// <summary>
        /// 数据类型名归一化：把现场/旧变量表常见的 S7 别名映射到 MPS.Tool.DataType 枚举成员，
        /// 避免 Enum.TryParse 失败导致整组变量加载抛异常。
        ///   SHORT -> INT（S7 SHORT 即 16 位有符号，对应 INT）
        ///   USINT -> BYTE
        ///   WORD  -> UINT
        ///   DWORD -> UDINT
        ///   FLOAT -> REAL
        ///   BOOL  -> BIT
        /// 其余原样转大写（已与枚举同名的直接可用）。
        /// </summary>
        private static string NormalizeDataType(string raw)
        {
            string t = (raw ?? "").Trim().ToUpperInvariant();
            switch (t)
            {
                case "SHORT":
                case "SINT":
                    return "INT";
                case "USINT":
                    return "BYTE";
                case "WORD":
                    return "UINT";
                case "DWORD":
                    return "UDINT";
                case "FLOAT":
                case "SINGLE":
                    return "REAL";
                case "BOOL":
                    return "BIT";
                default:
                    return t;
            }
        }

        /// <summary>
        /// 导出示例变量表文件（UTF-8，无 BOM）。
        /// 内容为常见可跑通的示例：读取卡片号/工号、读写位信号、数值量、字符串。
        /// </summary>
        public static void WriteSample(string filePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Header);

            // 示例：同一 IP 下的一组典型变量（DB 号/地址按实际 PLC 修改）
            void Row(string tagName, string targetIp, string dataType, int db, int start, int length, byte bit,
                     string mesName, string mesType)
            {
                sb.AppendLine(string.Join(",",
                    tagName, "SIEMENSS7", targetIp, dataType,
                    db.ToString(CultureInfo.InvariantCulture),
                    start.ToString(CultureInfo.InvariantCulture),
                    length.ToString(CultureInfo.InvariantCulture),
                    bit.ToString(CultureInfo.InvariantCulture),
                    mesName, mesType, "0", "0", "False", "False"));
            }

            const string ip = "192.168.1.100";
            Row("UserCardId", ip, "STRING", 1, 0, 26, 0, "UserCardId", "TEXT");
            Row("WorkId", ip, "STRING", 1, 26, 22, 0, "WorkId", "TEXT");
            Row("DataRequest", ip, "BIT", 1, 48, 1, 0, "DataRequest", "TEXT");
            Row("HeartBeat", ip, "BIT", 1, 48, 1, 1, "HeartBeat", "TEXT");
            Row("ResCode", ip, "INT", 1, 50, 2, 0, "ResCode", "NUMBER");
            Row("Temperature", ip, "REAL", 1, 52, 4, 0, "Temperature", "NUMBER");

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
