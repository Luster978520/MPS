using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CatlMesBase
{
    public static class IniFileHelper
    {
        public static int capacity = 1024;

        /// <summary>
        /// 是否敏感配置项（需要加密存储）。当前仅 PassWord，大小写不敏感。
        /// </summary>
        public static bool IsSensitiveKey(string key)
        {
            return !string.IsNullOrEmpty(key) && key.Equals("PassWord", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 检测文件编码。带 BOM 用 BOM 判定；无 BOM 时尝试 UTF-8，失败则回退系统默认(ANSI)。
        /// 文件不存在则默认返回 UTF-8。
        /// </summary>
        public static Encoding DetectFileEncoding(string filePath)
        {
            if (!File.Exists(filePath))
                return new UTF8Encoding(true);

            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] bom = new byte[3];
                    int read = fs.Read(bom, 0, 3);

                    if (read >= 3 && bom[0] == 0xEF && bom[1] == 0xBB && bom[2] == 0xBF)
                        return new UTF8Encoding(true);

                    fs.Position = 0;
                    byte[] bom2 = new byte[2];
                    fs.Read(bom2, 0, 2);
                    if (bom2[0] == 0xFF && bom2[1] == 0xFE)
                        return Encoding.Unicode;
                    if (bom2[0] == 0xFE && bom2[1] == 0xFF)
                        return Encoding.BigEndianUnicode;
                }

                // 无 BOM：尝试 UTF-8 严格解码
                try
                {
                    var text = File.ReadAllText(filePath, new UTF8Encoding(false, true));
                    return new UTF8Encoding(false);
                }
                catch
                {
                    return Encoding.Default;
                }
            }
            catch
            {
                return new UTF8Encoding(true);
            }
        }

        private static string[] ReadAllLines(string filePath)
        {
            if (!File.Exists(filePath))
                return new string[0];

            var encoding = DetectFileEncoding(filePath);
            var lines = File.ReadAllLines(filePath, encoding);
            // 去除可能的 BOM 残留在第一行
            if (lines.Length > 0 && lines[0].StartsWith("\uFEFF"))
            {
                lines[0] = lines[0].TrimStart('\uFEFF');
            }
            return lines;
        }

        /// <summary>
        /// 定位 section 的内容行（含该 section 名之后到下一个 section 之前的行）。
        /// 返回 null 表示无此 section 或无内容。
        /// </summary>
        private static List<string> GetSectionLines(string section, string filePath)
        {
            if (string.IsNullOrEmpty(section) || !File.Exists(filePath))
                return null;

            var lines = ReadAllLines(filePath);
            if (lines.Length == 0)
                return null;

            string target = "[" + section + "]";
            bool inSection = false;
            List<string> result = new List<string>();

            foreach (var line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    if (inSection)
                        break; // 已到下一个 section
                    if (string.Equals(trimmed, target, StringComparison.OrdinalIgnoreCase))
                        inSection = true;
                    continue;
                }
                if (inSection)
                    result.Add(line);
            }

            if (!inSection || result.Count == 0)
                return null;

            return result;
        }

        public static string ReadValue(string section, string key, string filePath, string defaultValue = "")
        {
            if (string.IsNullOrEmpty(key))
                return defaultValue;

            string result = defaultValue;
            var sectionLines = GetSectionLines(section, filePath);
            if (sectionLines != null)
            {
                foreach (var line in sectionLines)
                {
                    string trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                        continue;

                    int eqIndex = trimmed.IndexOf('=');
                    if (eqIndex < 0)
                        continue;

                    string pairKey = trimmed.Substring(0, eqIndex).Trim();
                    if (string.Equals(pairKey, key, StringComparison.OrdinalIgnoreCase))
                    {
                        result = trimmed.Substring(eqIndex + 1).Trim();
                        break;
                    }
                }
            }

            if (IsSensitiveKey(key))
            {
                if (SecureConfigHelper.IsEncrypted(result))
                {
                    try
                    {
                        return SecureConfigHelper.Decrypt(result);
                    }
                    catch
                    {
                        return result;
                    }
                }
            }

            return result;
        }

        public static string[] ReadSections(string filePath)
        {
            if (!File.Exists(filePath))
                return null;

            var lines = ReadAllLines(filePath);
            List<string> sections = new List<string>();
            foreach (var line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]") && trimmed.Length > 2)
                {
                    sections.Add(trimmed.Substring(1, trimmed.Length - 2));
                }
            }
            return sections.Count > 0 ? sections.ToArray() : null;
        }

        public static string[] ReadKeys(string section, string filePath)
        {
            var sectionLines = GetSectionLines(section, filePath);
            if (sectionLines == null)
                return null;

            List<string> keys = new List<string>();
            foreach (var line in sectionLines)
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                    continue;

                int eqIndex = trimmed.IndexOf('=');
                if (eqIndex < 0)
                    continue;

                string key = trimmed.Substring(0, eqIndex).Trim();
                if (!string.IsNullOrEmpty(key))
                    keys.Add(key);
            }
            return keys.Count > 0 ? keys.ToArray() : null;
        }

        public static string[] ReadKeyValuePairs(string section, string filePath)
        {
            string[] keys = ReadKeys(section, filePath);
            if (keys == null || keys.Length == 0)
                return null;

            List<string> pairs = new List<string>();
            foreach (var key in keys)
            {
                string value = ReadValue(section, key, filePath);
                pairs.Add(key + "=" + value);
            }
            return pairs.ToArray();
        }

        public static bool WriteValue(string section, string key, string value, string filePath)
        {
            try
            {
                if (IsSensitiveKey(key) && !string.IsNullOrEmpty(value) && !SecureConfigHelper.IsEncrypted(value))
                {
                    value = SecureConfigHelper.Encrypt(value);
                }

                if (!File.Exists(filePath))
                {
                    using (var fs = new FileStream(filePath, FileMode.Create))
                    using (var sw = new StreamWriter(fs, new UTF8Encoding(true)))
                    {
                        sw.WriteLine("[" + section + "]");
                        sw.WriteLine(key + "=" + value);
                    }
                    return true;
                }

                var encoding = DetectFileEncoding(filePath);
                var lines = ReadAllLines(filePath).ToList();
                bool sectionFound = false;
                bool keyFound = false;
                string target = "[" + section + "]";

                for (int i = 0; i < lines.Count; i++)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                    {
                        if (string.Equals(trimmed, target, StringComparison.OrdinalIgnoreCase))
                        {
                            sectionFound = true;
                            continue;
                        }
                        if (sectionFound)
                            break; // 已到下一个 section
                        continue;
                    }

                    if (sectionFound && !keyFound)
                    {
                        if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                            continue;
                        int eqIndex = trimmed.IndexOf('=');
                        if (eqIndex >= 0)
                        {
                            string pairKey = trimmed.Substring(0, eqIndex).Trim();
                            if (string.Equals(pairKey, key, StringComparison.OrdinalIgnoreCase))
                            {
                                lines[i] = key + "=" + value;
                                keyFound = true;
                            }
                        }
                    }
                }

                if (!keyFound)
                {
                    if (!sectionFound)
                    {
                        lines.Add("");
                        lines.Add("[" + section + "]");
                    }
                    lines.Add(key + "=" + value);
                }

                using (var fs = new FileStream(filePath, FileMode.Create))
                using (var sw = new StreamWriter(fs, encoding))
                {
                    foreach (var line in lines)
                        sw.WriteLine(line);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool DeleteKey(string section, string key, string filepath)
        {
            try
            {
                if (!File.Exists(filepath))
                    return true;

                var encoding = DetectFileEncoding(filepath);
                var lines = ReadAllLines(filepath).ToList();
                string target = "[" + section + "]";
                bool sectionFound = false;
                List<int> removeIndices = new List<int>();

                for (int i = 0; i < lines.Count; i++)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                    {
                        if (string.Equals(trimmed, target, StringComparison.OrdinalIgnoreCase))
                        {
                            sectionFound = true;
                            continue;
                        }
                        if (sectionFound)
                            break;
                        continue;
                    }

                    if (sectionFound)
                    {
                        int eqIndex = trimmed.IndexOf('=');
                        if (eqIndex >= 0)
                        {
                            string pairKey = trimmed.Substring(0, eqIndex).Trim();
                            if (string.Equals(pairKey, key, StringComparison.OrdinalIgnoreCase))
                                removeIndices.Add(i);
                        }
                    }
                }

                foreach (var idx in removeIndices.OrderByDescending(i => i))
                    lines.RemoveAt(idx);

                using (var fs = new FileStream(filepath, FileMode.Create))
                using (var sw = new StreamWriter(fs, encoding))
                {
                    foreach (var line in lines)
                        sw.WriteLine(line);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool DeleteSection(string section, string filepath)
        {
            try
            {
                if (!File.Exists(filepath))
                    return true;

                var encoding = DetectFileEncoding(filepath);
                var lines = ReadAllLines(filepath).ToList();
                string target = "[" + section + "]";
                bool sectionFound = false;
                List<int> removeIndices = new List<int>();

                for (int i = 0; i < lines.Count; i++)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                    {
                        if (string.Equals(trimmed, target, StringComparison.OrdinalIgnoreCase))
                        {
                            sectionFound = true;
                            removeIndices.Add(i);
                            continue;
                        }
                        if (sectionFound)
                            break;
                        continue;
                    }

                    if (sectionFound)
                        removeIndices.Add(i);
                }

                foreach (var idx in removeIndices.OrderByDescending(i => i))
                    lines.RemoveAt(idx);

                using (var fs = new FileStream(filepath, FileMode.Create))
                using (var sw = new StreamWriter(fs, encoding))
                {
                    foreach (var line in lines)
                        sw.WriteLine(line);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}