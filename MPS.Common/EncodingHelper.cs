using System;
using System.IO;
using System.Text;

namespace MPS.Common
{
    public static class EncodingHelper
    {
        public static readonly Encoding Utf8WithBom = new UTF8Encoding(true);
        public static readonly Encoding Utf8 = new UTF8Encoding(false);
        public static readonly Encoding Gbk = Encoding.GetEncoding("GBK");

        public static Encoding DetectEncoding(string filePath)
        {
            byte[] bom = new byte[4];
            int read;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                read = fs.Read(bom, 0, 4);
            }

            if (read >= 3 && bom[0] == 0xEF && bom[1] == 0xBB && bom[2] == 0xBF)
                return Utf8WithBom;
            if (read >= 2 && bom[0] == 0xFF && bom[1] == 0xFE)
                return Encoding.Unicode;
            if (read >= 2 && bom[0] == 0xFE && bom[1] == 0xFF)
                return Encoding.BigEndianUnicode;

            // 无 BOM：先尝试 UTF-8 宽松读取，检测是否有替换字符
            try
            {
                string content;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, new UTF8Encoding(false, false)))
                {
                    content = sr.ReadToEnd();
                }
                // 无替换字符说明是合法 UTF-8
                if (!content.Contains("\uFFFD"))
                    return Utf8;
            }
            catch { }
            // 包含替换字符或读取失败，回退 GBK 兼容旧文件
            return Gbk;
        }

        public static string ReadAllText(string filePath)
        {
            var encoding = DetectEncoding(filePath);
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs, encoding))
            {
                return sr.ReadToEnd();
            }
        }

        public static string[] ReadAllLines(string filePath)
        {
            return ReadAllText(filePath).Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
