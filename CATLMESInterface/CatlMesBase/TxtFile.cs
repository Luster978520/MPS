using NLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CatlMesBase
{
    public class TxtFile
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        //不能定义成static
        private static ReaderWriterLockSlim readerWriterLock = new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion);
        private static string rootPath;
        private static string folder;
        public TxtFile(string root)
        {
            TxtFile.rootPath = root;
        }

        public static void DeleteFile(string path, int days)
        {
            try
            {
                if (!string.IsNullOrEmpty(path))
                {
                    string[] files = Directory.GetFiles(path);
                    string[] dictionarys = Directory.GetDirectories(path);
                    if (files != null && files.Length > 0)
                    {
                        for (int i = 0; i < files.Length; i++)
                        {
                            if (File.GetCreationTime(files[i]).AddDays(days) < DateTime.Now)
                            {
                                File.Delete(files[i]);
                            }
                        }
                    }
                    if (dictionarys != null && dictionarys.Length > 0)
                    {
                        for (int i = 0; i < dictionarys.Length; i++)
                        {
                            DeleteFile(dictionarys[i], days);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex.Message);
            }
        }

        /// <summary>
        /// MESLOG 报文落盘方向：Vertical（纵向，一次调用多行）/ Horizontal（横向，首行表头 + 每次调用一行）。
        /// 由上层 SystemConfig 注入，改配置实时生效。
        /// </summary>
        public static string Layout { get; set; } = "Vertical";

        /// <summary>横向模式的表头列（顺序与 BuildHorizontalRow 输出一致）。</summary>
        private const string HorizontalHeader = "调用接口,开始时间,结束时间,耗时ms,上传参数,返回参数,返回代码,返回信息";

        /// <summary>
        /// 写入文本文件
        /// </summary>
        /// <param name="filePath"></param>
        /// <param name="content"></param>
        public void WriteFile(string folder, string content)
        {
            // 每次写盘前同步到系统配置的 MESLOG 根路径（改配置实时生效）
            var configured = MesInvokeBase.ConfiguredMesLogPath;
            if (!string.IsNullOrWhiteSpace(configured) && !string.Equals(rootPath, configured, StringComparison.OrdinalIgnoreCase))
                rootPath = configured.Trim().TrimEnd('\\', '/');

            string fileName = DateTime.Now.ToString("yyyy_MM_dd");
            // 分级目录：MESLOG\{接口名}\yyyy-MM\{接口名}_yyyy_MM_dd.csv
            string monthFolder = DateTime.Now.ToString("yyyy-MM");
            string fullName = Path.Combine(rootPath, folder, monthFolder, folder + fileName + ".csv");
            string path = Path.Combine(rootPath, folder, monthFolder);
            bool lockAcquired = false;
            try
            {
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
                lockAcquired = readerWriterLock.TryEnterWriteLock(2000);
                if (!lockAcquired) return;

                bool horizontal = string.Equals(Layout, "Horizontal", StringComparison.OrdinalIgnoreCase);
                bool writeHeader = horizontal && !File.Exists(fullName);

                using (FileStream fs = new FileStream(fullName, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                {
                    using (StreamWriter sw = new StreamWriter(fs, new UTF8Encoding(true)))
                    {
                        if (horizontal)
                        {
                            if (writeHeader)
                            {
                                sw.Write(HorizontalHeader + "\r\n");
                                // 文件已存在但为空时也补表头
                            }
                            else if (fs.Length == 0)
                            {
                                sw.Write(HorizontalHeader + "\r\n");
                            }
                            sw.Write(BuildHorizontalRow(folder, content) + "\r\n");
                        }
                        else
                        {
                            sw.Write(content + "\r\n");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex.Message);
            }
            finally
            {
                if (lockAcquired)
                {
                    readerWriterLock.ExitWriteLock();
                }
            }
        }

        /// <summary>
        /// 把纵向的多行明细（Strb_Log 内容）解析为横向的一行。
        /// 解析不到的字段留空，不抛异常；无法解析时整段原文塞进「返回信息」列，保证信息不丢。
        /// 列顺序：调用接口,开始时间,结束时间,耗时ms,上传参数,返回参数,返回代码,返回信息
        /// </summary>
        private static string BuildHorizontalRow(string interfaceName, string content)
        {
            string startTime = "";
            string endTime = "";
            string costMs = "";
            string request = "";
            string response = "";
            string retCode = "";
            string retMsg = "";

            if (!string.IsNullOrEmpty(content))
            {
                string[] lines = content.Replace("\r\n", "\n").Split('\n');

                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;

                    // 1) 开始调用行：时间,开始调用,模组号:,SFC
                    if (line.Contains("开始调用"))
                    {
                        startTime = TakeFirstField(line);
                        continue;
                    }

                    // 2) 结束行：时间,调用结束
                    if (line.Contains("调用结束") || line.Contains("MES接口调用结束"))
                    {
                        string first = TakeFirstField(line);
                        if (LooksLikeTime(first)) endTime = first;
                        continue;
                    }

                    // 3) 结束时间: xxx / 总耗时: xxxms （MHRGetUser 等键值格式）
                    if (line.StartsWith("结束时间"))
                    {
                        endTime = TakeValueAfterColon(line);
                        continue;
                    }
                    if (line.StartsWith("总耗时") || line.StartsWith("耗时"))
                    {
                        string v = TakeValueAfterFirstSeparator(line).Replace("ms", "").Trim().TrimStart(',', ' ', ':');
                        double t;
                        if (double.TryParse(v, out t)) costMs = v;
                        continue;
                    }

                    // 4) 上传参数 / 返回参数
                    if (line.StartsWith("上传参数"))
                    {
                        request = TakeValueAfterFirstSeparator(line);
                        continue;
                    }
                    if (line.StartsWith("返回参数"))
                    {
                        response = TakeValueAfterFirstSeparator(line);
                        continue;
                    }

                    // 5) 返回代码,xxx,返回信息,yyy  （绝大多数接口 finally 里的固定行）
                    if (line.StartsWith("返回代码"))
                    {
                        string[] parts = line.Split(',');
                        if (parts.Length >= 2) retCode = parts[1].Trim();
                        for (int i = 2; i < parts.Length; i++)
                        {
                            if (parts[i].Trim() == "返回信息" && i + 1 < parts.Length)
                            {
                                retMsg = string.Join(",", parts, i + 1, parts.Length - i - 1).Trim();
                                break;
                            }
                        }
                        continue;
                    }

                    // 6) 返回结果: [0] 成功 （MHRGetUser 等键值格式）
                    if (line.StartsWith("返回结果"))
                    {
                        string v = TakeValueAfterColon(line);
                        if (v.StartsWith("["))
                        {
                            int close = v.IndexOf(']');
                            if (close > 0)
                            {
                                retCode = v.Substring(1, close - 1).Trim();
                                retMsg = v.Substring(close + 1).Trim();
                            }
                        }
                        else
                        {
                            retMsg = v;
                        }
                        continue;
                    }

                    // 7) 耗时: xxxms（纵向格式里的独立耗时行）
                    int msIdx = line.IndexOf("耗时:");
                    if (msIdx >= 0)
                    {
                        string v = line.Substring(msIdx + 3).Replace("ms", "").Trim();
                        double t;
                        if (double.TryParse(v, out t)) costMs = v;
                    }
                }
            }

            // 若开始/结束时间缺失但有耗时，用当前时间反推，避免横行为空
            if (startTime.Length == 0 && endTime.Length > 0) startTime = endTime;
            if (endTime.Length == 0 && startTime.Length > 0) endTime = startTime;

            // 完全解析不出返回信息时，把整段原文放到返回信息列，保证不丢数据
            if (retMsg.Length == 0 && retCode.Length == 0)
                retMsg = content == null ? "" : content.Replace("\r\n", " ").Replace("\n", " ").Trim();

            // CSV 转义：含分隔符/换行/引号的字段加引号
            return string.Join(",", new[]
            {
                CsvEscape(interfaceName),
                CsvEscape(startTime),
                CsvEscape(endTime),
                CsvEscape(costMs),
                CsvEscape(request),
                CsvEscape(response),
                CsvEscape(retCode),
                CsvEscape(retMsg)
            });
        }

        /// <summary>取第一个逗号前的字段（时间列）。</summary>
        private static string TakeFirstField(string line)
        {
            int idx = line.IndexOf(',');
            return idx < 0 ? line : line.Substring(0, idx).Trim();
        }

        /// <summary>取「键: 值」冒号后的内容。</summary>
        private static string TakeValueAfterColon(string line)
        {
            int idx = line.IndexOf(':');
            if (idx < 0) idx = line.IndexOf('：');
            return idx < 0 ? "" : line.Substring(idx + 1).Trim();
        }

        /// <summary>
        /// 取「键:,值」第一个分隔符后的内容（纵向格式形如「上传参数:,{...}」）。
        /// 同时兼容「上传参数: {...}」冒号写法。
        /// </summary>
        private static string TakeValueAfterFirstSeparator(string line)
        {
            int colon = line.IndexOf(':');
            int colonCn = line.IndexOf('：');
            if (colon < 0 || (colonCn >= 0 && colonCn < colon)) colon = colonCn;
            int comma = line.IndexOf(',');
            int sep = Math.Max(colon, comma);
            return sep < 0 ? "" : line.Substring(sep + 1).Trim();
        }

        private static bool LooksLikeTime(string s)
        {
            return !string.IsNullOrEmpty(s) && s.Length > 4 && (s.Contains(":") || s.Contains("/") || s.Contains("-"));
        }

        private static string CsvEscape(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            if (v.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>
        /// 读取文件
        /// </summary>
        /// <param name="filePath"></param>
        /// <param name="content"></param>
        /// <returns></returns>
        public string ReadFile(string filePath)
        {
            try
            {
                var encoding = DetectEncoding(filePath);
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read,FileShare.ReadWrite))
                {
                    using (StreamReader sr = new StreamReader(fs, encoding))
                    {
                        return sr.ReadToEnd();
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex.Message);
                return string.Empty;
            }
            finally
            {
                //readerWriterLock.EnterReadLock();
            }
        }

        /// <summary>
        /// 检查文件目录是否存在,不存在则创建
        /// </summary>
        /// <param name="path"></param>
        public static void ExistsPath(string path)
        {
            TxtFile.folder = path;
            string filePath = Path.Combine(TxtFile.rootPath, folder);
            if (!Directory.Exists(filePath))
            {
                Directory.CreateDirectory(filePath);
            }
        }

        private static Encoding DetectEncoding(string filePath)
        {
            byte[] bom = new byte[4];
            int read;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                read = fs.Read(bom, 0, 4);
            }
            if (read >= 3 && bom[0] == 0xEF && bom[1] == 0xBB && bom[2] == 0xBF)
                return new UTF8Encoding(true);
            if (read >= 2 && bom[0] == 0xFF && bom[1] == 0xFE)
                return Encoding.Unicode;
            if (read >= 2 && bom[0] == 0xFE && bom[1] == 0xFF)
                return Encoding.BigEndianUnicode;
            try
            {
                File.ReadAllText(filePath, new UTF8Encoding(false, true));
                return new UTF8Encoding(false);
            }
            catch
            {
                return Encoding.GetEncoding("GBK");
            }
        }
    }
}
