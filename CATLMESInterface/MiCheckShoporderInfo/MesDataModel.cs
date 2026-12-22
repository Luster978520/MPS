using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using MiCheckShoporderInfo.MiCheckShoporderInfo;

namespace MiCheckShoporderInfo
{
    class MesDataModel : MesModel
    {
        public MesDataModel(string FileName, string SectionName) : base(FileName, SectionName)
        {
            Initialize();
            ReadConfig();
        }
        public override void ReadConfig()
        {
            UserName = IniFileHelper.ReadValue(SectionName, "UserName", FileName);
            PassWord = IniFileHelper.ReadValue(SectionName, "PassWord", FileName);
            SiteField = IniFileHelper.ReadValue(SectionName, "Site", FileName);
            ResourceField = IniFileHelper.ReadValue(SectionName, " Resource", FileName);
            Url = IniFileHelper.ReadValue(SectionName, "Url", FileName);
            // 返回项（仿真用，GetResultSimulation 读取）
            ParentOrder = IniFileHelper.ReadValue(SectionName, "parentOrder", FileName);
            PlannedItem = IniFileHelper.ReadValue(SectionName, "plannedItem", FileName);
            ShopOrder = IniFileHelper.ReadValue(SectionName, "shopOrder", FileName);
            QtyOrder = IniFileHelper.ReadValue(SectionName, "qtyOrder", FileName);
            PlanItem = IniFileHelper.ReadValue(SectionName, "planItem", FileName);
            string value = IniFileHelper.ReadValue(SectionName, "timeOut", FileName);
            if (Int32.TryParse(value, out timeOut))
            {

            }
            else
            {
                timeOut = 30000;
            }

        }


        private string url;
        private int timeOut;
        private string userName;
        private string passWord;
        private string siteField;
        private string resourceField;
        private string parentOrder;
        private string plannedItem;
        private string shopOrder;
        private string qtyOrder;
        private string planItem;
  

        public string UserName
        {
            get
            {
                return userName;
            }

            set
            {
                userName = value;
            }
        }

        public string PassWord
        {
            get
            {
                return passWord;
            }

            set
            {
                passWord = value;
            }
        }

        public string SiteField
        {
            get
            {
                return siteField;
            }

            set
            {
                siteField = value;
            }
        }



        public string ResourceField
        {
            get
            {
                return resourceField;
            }

            set
            {
                resourceField = value;
            }
        }


        public string Url
        {
            get
            {
                return url;
            }

            set
            {
                url = value;
            }
        }

        public int TimeOut
        {
            get
            {
                return timeOut;
            }

            set
            {
                timeOut = value;
            }
        }

        // 返回项（仿真 GetResultSimulation 从 MESCFG.ini 读取）
        public string ParentOrder
        {
            get { return parentOrder; }
            set { parentOrder = value; }
        }

        public string PlannedItem
        {
            get { return plannedItem; }
            set { plannedItem = value; }
        }

        public string ShopOrder
        {
            get { return shopOrder; }
            set { shopOrder = value; }
        }

        public string QtyOrder
        {
            get { return qtyOrder; }
            set { qtyOrder = value; }
        }

        public string PlanItem
        {
            get { return planItem; }
            set { planItem = value; }
        }



    }
}
