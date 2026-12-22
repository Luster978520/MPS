using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MPS.Tool;

namespace TestComm
{
    /// <summary>
    /// Tag 历史数据日志记录器 - 将数据保存到 CSV 文件
    /// </summary>
    public class TagValueLogger : IDisposable
    {
        private readonly string _logDirectory;
        private StreamWriter _writer;
        private string _currentFilePath;
        private DateTime _currentFileDate;
        private readonly object _lockObj = new object();
        private bool _disposed;

        /// <summary>
        /// Tag 名称
        /// </summary>
        public string TagName { get; private set; }

        /// <summary>
        /// 当前日志文件路径
        /// </summary>
        public string CurrentFilePath => _currentFilePath;

        /// <summary>
        /// CSV 文件分隔符
        /// </summary>
        public string CsvDelimiter { get; set; } = ",";

        /// <summary>
        /// 是否启用日志记录
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// 单文件最大行数（超过则创建新文件）
        /// </summary>
        public int MaxLinesPerFile { get; set; } = 100000;

        private int _currentFileLineCount;

        public TagValueLogger(string tagName, string logDirectory = null)
        {
            TagName = tagName ?? throw new ArgumentNullException(nameof(tagName));

            // 默认日志目录：程序目录下的 TagLogs\TagName\
            if (string.IsNullOrEmpty(logDirectory))
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                _logDirectory = Path.Combine(baseDir, "TagLogs", SanitizeFileName(tagName));
            }
            else
            {
                _logDirectory = logDirectory;
            }

            // 确保目录存在
            Directory.CreateDirectory(_logDirectory);
        }

        /// <summary>
        /// 写入单个数据点
        /// </summary>
        public void WritePoint(DateTime timestamp, object value, DataType dataType)
        {
            if (!Enabled || _disposed) return;

            lock (_lockObj)
            {
                try
                {
                    // 检查是否需要创建新文件（按天分割或行数超限）
                    if (NeedNewFile())
                    {
                        CreateNewFile();
                    }

                    // 写入数据行
                    string line = FormatCsvLine(timestamp, value, dataType);
                    _writer?.WriteLine(line);
                    _writer?.Flush();
                    _currentFileLineCount++;
                }
                catch (Exception ex)
                {
                    // 记录到系统日志或控制台
                    System.Diagnostics.Debug.WriteLine($"[TagValueLogger] 写入日志失败: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 批量写入数据点
        /// </summary>
        public void WritePoints(IEnumerable<TagHistoryPoint> points, DataType dataType)
        {
            if (!Enabled || _disposed) return;

            lock (_lockObj)
            {
                try
                {
                    foreach (var point in points)
                    {
                        if (NeedNewFile())
                        {
                            CreateNewFile();
                        }

                        string line = FormatCsvLine(point.Timestamp, point.OriginalValue, dataType);
                        _writer?.WriteLine(line);
                        _currentFileLineCount++;
                    }
                    _writer?.Flush();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[TagValueLogger] 批量写入日志失败: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 检查是否需要创建新文件
        /// </summary>
        private bool NeedNewFile()
        {
            if (_writer == null) return true;
            if (_currentFileDate.Date != DateTime.Now.Date) return true;
            if (_currentFileLineCount >= MaxLinesPerFile) return true;
            return false;
        }

        /// <summary>
        /// 创建新的日志文件
        /// </summary>
        private void CreateNewFile()
        {
            try
            {
                // 关闭旧文件
                _writer?.Close();
                _writer?.Dispose();
                _writer = null;

                // 生成新文件名
                _currentFileDate = DateTime.Now;
                string fileName = $"{SanitizeFileName(TagName)}_{_currentFileDate:yyyyMMdd_HHmmss_fff}.csv";
                _currentFilePath = Path.Combine(_logDirectory, fileName);
                _currentFileLineCount = 0;

                // 创建新文件并写入表头
                _writer = new StreamWriter(_currentFilePath, false, Encoding.UTF8);
                _writer.WriteLine("Timestamp,Value,DataType,OriginalValue");
                _writer.Flush();
                _currentFileLineCount = 1; // 表头也算一行

                System.Diagnostics.Debug.WriteLine($"[TagValueLogger] 创建新日志文件: {_currentFilePath}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TagValueLogger] 创建日志文件失败: {ex.Message}");
                _writer = null;
            }
        }

        /// <summary>
        /// 格式化 CSV 数据行
        /// </summary>
        private string FormatCsvLine(DateTime timestamp, object value, DataType dataType)
        {
            string timestampStr = timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string valueStr = value?.ToString() ?? "";
            string dataTypeStr = dataType.ToString();
            string originalValueStr = value?.ToString() ?? "";

            // 处理 CSV 特殊字符
            valueStr = EscapeCsvField(valueStr);
            originalValueStr = EscapeCsvField(originalValueStr);

            return $"{timestampStr}{CsvDelimiter}{valueStr}{CsvDelimiter}{dataTypeStr}{CsvDelimiter}{originalValueStr}";
        }

        /// <summary>
        /// 转义 CSV 字段（处理包含逗号、引号、换行的情况）
        /// </summary>
        private string EscapeCsvField(string field)
        {
            if (string.IsNullOrEmpty(field))
                return "";

            // 如果字段包含逗号、引号或换行符，需要用引号包裹
            if (field.Contains(",") || field.Contains("\"") || field.Contains("\n") || field.Contains("\r"))
            {
                // 将字段中的引号替换为两个引号
                field = field.Replace("\"", "\"\"");
                return $"\"{field}\"";
            }

            return field;
        }

        /// <summary>
        /// 清理文件名（移除非法字符）
        /// </summary>
        private string SanitizeFileName(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
                return "Unknown";

            char[] invalidChars = Path.GetInvalidFileNameChars();
            foreach (char c in invalidChars)
            {
                fileName = fileName.Replace(c, '_');
            }

            // 限制文件名长度
            if (fileName.Length > 100)
            {
                fileName = fileName.Substring(0, 100);
            }

            return fileName;
        }

        /// <summary>
        /// 获取指定 Tag 的所有日志文件列表
        /// </summary>
        public static List<string> GetLogFiles(string tagName)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string logDir = Path.Combine(baseDir, "TagLogs", tagName);

            if (!Directory.Exists(logDir))
                return new List<string>();

            return Directory.GetFiles(logDir, "*.csv")
                .OrderBy(f => f)
                .ToList();
        }

        /// <summary>
        /// 从日志文件加载历史数据
        /// </summary>
        public static List<TagHistoryPoint> LoadFromFile(string filePath, DataType dataType)
        {
            var points = new List<TagHistoryPoint>();

            if (!File.Exists(filePath))
                return points;

            try
            {
                using (var reader = new StreamReader(filePath, Encoding.UTF8))
                {
                    string header = reader.ReadLine(); // 跳过表头

                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        try
                        {
                            var parts = ParseCsvLine(line);
                            if (parts.Count >= 4)
                            {
                                DateTime timestamp = DateTime.Parse(parts[0]);
                                string valueStr = parts[1];
                                object originalValue = ConvertValue(valueStr, dataType);
                                double numericValue = TagValueHistory.ConvertToDouble(originalValue, dataType);

                                points.Add(new TagHistoryPoint(timestamp, numericValue, originalValue));
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[TagValueLogger] 解析行失败: {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TagValueLogger] 加载日志文件失败: {ex.Message}");
            }

            return points;
        }

        /// <summary>
        /// 解析 CSV 行（简单实现，处理引号包裹的字段）
        /// </summary>
        private static List<string> ParseCsvLine(string line)
        {
            var result = new List<string>();
            bool inQuotes = false;
            var field = new StringBuilder();

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];

                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        // 两个引号表示一个引号字符
                        field.Append('"');
                        i++; // 跳过下一个引号
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else if (c == ',' && !inQuotes)
                {
                    result.Add(field.ToString());
                    field.Clear();
                }
                else
                {
                    field.Append(c);
                }
            }

            result.Add(field.ToString());
            return result;
        }

        /// <summary>
        /// 将字符串值转换为对应类型的对象
        /// </summary>
        private static object ConvertValue(string valueStr, DataType dataType)
        {
            switch (dataType)
            {
                case DataType.BIT:
                    return valueStr.Equals("True", StringComparison.OrdinalIgnoreCase) ||
                           valueStr == "1" ||
                           valueStr.Equals("true", StringComparison.OrdinalIgnoreCase);
                case DataType.BYTE:
                    return byte.Parse(valueStr);
                case DataType.UINT:
                    return ushort.Parse(valueStr);
                case DataType.INT:
                    return short.Parse(valueStr);
                case DataType.DINT:
                    return int.Parse(valueStr);
                case DataType.UDINT:
                    return uint.Parse(valueStr);
                case DataType.REAL:
                case DataType.LREAL:
                    return float.Parse(valueStr);
                default:
                    return valueStr;
            }
        }

        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _writer?.Close();
                _writer?.Dispose();
                _writer = null;
            }
        }
    }
}
