using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
using System.IO;

namespace CatlMesBase
{
    public class MesModel
    {
        protected string FileName;
        protected string SectionName;
        public MesModel(string FileName, string SectionName)
        {
            this.FileName = FileName;
            this.SectionName = SectionName;
        }
        public virtual void ReadConfig()
        {

        }
        protected void Initialize()
        {
            string[] sections = null;
            if (File.Exists(FileName))
            {
                sections = IniFileHelper.ReadSections(FileName);
            }

            if (sections != null && sections.ToList().Contains(SectionName))
            {
                return;
            }

            FileMode mode = File.Exists(FileName) ? FileMode.Append : FileMode.Create;
            using (FileStream fs = new FileStream(FileName, mode))
            {
                using (StreamWriter sw = new StreamWriter(fs, new UTF8Encoding(true)))
                {
                    sw.WriteLine();
                    sw.WriteLine($"[{SectionName}]");
                    Type t = this.GetType();
                    PropertyInfo[] infos = t.GetProperties();
                    foreach (var item in infos)
                    {
                        IniFileHelper.WriteValue(SectionName, item.Name, "1", FileName);
                        string valueStr = item.Name.Replace("Field", "");
                        sw.WriteLine($"{valueStr}=");
                    }
                }
            }
        }
    }
}
