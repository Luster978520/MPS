using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Reflection;
using CatlMesBase;

namespace ReleaseSimulationSFC
{
    class MesDataModel:MesModel
    {
        public MesDataModel(string FileName, string SectionName) : base(FileName, SectionName)
        {
            Initialize();
            ReadConfig();

        }
        public override void ReadConfig()
        {
            OperationField = IniFileHelper.ReadValue(SectionName, "Operation", FileName);
        }
       
        private string operationField;
        public string OperationField
        {
            get
            {
                return operationField;
            }

            set
            {
                operationField = value;
            }
        }

    }
}
