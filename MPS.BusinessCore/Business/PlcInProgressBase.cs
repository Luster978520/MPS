using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MPS.Tool;
using System.IO;
using System.Configuration;
using MPS.Common;

namespace MPS.BusinessCore.Business
{
    /// <summary>
    /// 工序业务逻辑基类。**必须保持 abstract**：
    /// 插件扫描按「实现 IPlcInProcess 且非接口非抽象」挑选业务类，
    /// 若本类不是抽象类，它自己会被当成一个可选工序注册进下拉列表，
    /// 一旦被选中就会用基类实例跑流程，行为不可预期。
    /// </summary>
    public abstract class PlcInProgressBase : IPlcInProcess
    {
        public Group PlcGroup { get; set; }

    
        public Action<string, string> ErrorOccured { get; set; }

        public Action<string, string> ActionChanged { get; set; }

        public string MesInterfaceName { get; protected set; }

        /// <summary>
        /// 本业务类是否调用 MES 接口。默认 true；
        /// 不调用 MES 的业务类（如加热过程采集）覆盖为 false，
        /// 使其在系统设置中无需填写 MES 类库/函数名/调用顺序。
        /// </summary>
        public virtual bool RequiresMes => true;

        /// <summary>按调用顺序从配置取 MES 接口函数名（通过 groupName + Step 定位配置行）。</summary>
        protected string GetInterfaceName(string groupName, int step)
        {
            var row = SystemConfigManager.Instance.Config.BusinessConfigs
                .FirstOrDefault(r => string.Equals(r.ConfigFile, groupName, StringComparison.OrdinalIgnoreCase)
                                  && r.Step == step);
            return row?.FunctionName ?? "";
        }

        /// <summary>按调用顺序从配置取 MES 接口 Section 名（MesInterfaceLib_FunctionName），
        /// 用于落库记录，保证一个接口类可对应多个功能说明时也能唯一定位。</summary>
        protected string GetInterfaceSection(string groupName, int step)
        {
            var row = SystemConfigManager.Instance.Config.BusinessConfigs
                .FirstOrDefault(r => string.Equals(r.ConfigFile, groupName, StringComparison.OrdinalIgnoreCase)
                                  && r.Step == step);
            return row?.SectionName ?? "";
        }

        public PlcInProgressBase(string groupName, string mesInterfaceName)
        {
            MesInterfaceName = mesInterfaceName;
        }
        public virtual void Execute(Group group)
        {
            this.PlcGroup = group;
        }
        protected void OnTagNullError(string tagName, string groupName)
        {        
            DbContext.ErrorK(tagName, "Log_PlcVarMissing", 9999, PlcGroup.GroupName, tagName, groupName);
        }
        protected string WriteTag(string key, object result)
        {
            if (PlcGroup.TagsDictionary?.ContainsKey(key) == false)
            {
                OnTagNullError(key, PlcGroup.GroupName);
            }
            else
            {
                PlcGroup.GetTag(key).WriteValue(result);
            }
            return $"{key}:{result?.ToString() ?? ""},";
        }       
    }
}
