using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MPS.Tool;

namespace MPS.BusinessCore.Business
{
    public interface IPlcInProcess
    {
        Group PlcGroup { get; set; }

        //任务开始
        Action<string,string> ActionChanged { get; set; }
        Action<string,string> ErrorOccured { get; set; }

        /// <summary>
        /// 本业务类是否调用 MES 接口。
        /// false 时：系统设置里「MES接口类库 / 函数名 / 调用顺序」三列可留空，
        ///          且不为该配置行生成 MESCFG.ini 段（避免留下全空的无效段）。
        /// 默认 true：只有明确不调 MES 的业务类才显式覆盖为 false。
        /// </summary>
        bool RequiresMes { get; }

        void Execute(Group group);
    }
}
