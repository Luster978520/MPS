using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using MiCheckShoporderInfo.MiCheckShoporderInfo;
using System.Net;
using System.Configuration;

namespace MiCheckShoporderInfo
{
    public class MesInvoke : MesInvokeBase
    {
        public string SectionNamePath;
        public StringBuilder Strb_Log { get; private set; }
        public MesInvoke(string configfile, string SectionName, string interfaceName, string paramsConfigFile = "") : base(configfile, SectionName, interfaceName, paramsConfigFile)
        {
            Model = new MesDataModel(configfile, SectionName);
            TxtFile.ExistsPath(SectionName);
            SectionNamePath = SectionName;
        }
        public override List<object> GetResult(List<object> objs)
        {
            Strb_Log = new StringBuilder();
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;
            MiCheckShoporderInfoServiceService webservice = new MiCheckShoporderInfoServiceService();
            ICredentials credentials = new NetworkCredential(model.UserName, model.PassWord);
            webservice.Url = model.Url;
            webservice.Timeout = model.TimeOut;
            webservice.Credentials = credentials;
            webservice.PreAuthenticate = true;
            miCheckShoporderInfoRequest Request = new miCheckShoporderInfoRequest();
            Request.site = model.SiteField;
            Request.resource = model.ResourceField;

            miCheckShoporder Request1 = new miCheckShoporder();
            Request1.Request = Request;
            int retCode = 111;
            string errMsg = string.Empty;
            string parentOrderField = string.Empty;
            string plannedItemField = string.Empty;
            List<subShopOrderDataArray> subShopOrderDataArrayField = new List<subShopOrderDataArray>();
            try
            {

                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("\r\n");
                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");
                miCheckShoporderResponse response = webservice.miCheckShoporder(Request1);
                Strb_Log.Append("返回参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(response).Replace(",", ";")).Append("\r\n");

                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");
                if (response != null)
                {
                    //ok
                    if (response.@return != null)
                    {
                        retCode = response.@return.code;
                        //当返回代码大于0时查询
                        if (retCode > 0)
                        {

                            errMsg = response.@return.message;
                            parentOrderField = response.@return.parentOrder;
                            plannedItemField = response.@return.plannedItem;
                            subShopOrderDataArrayField = response.@return.subShopOrderDataArray.ToList();

                        }
                        else
                        {
                            errMsg = "校验成功";
                            parentOrderField = response.@return.parentOrder;
                            plannedItemField = response.@return.plannedItem;
                            subShopOrderDataArrayField = response.@return.subShopOrderDataArray.ToList();
                        }

                    }//end if (response.@return)
                    else
                    {
                        retCode = 201;
                        errMsg = "接口response.@return返回值为空";
                    }
                }
                else
                {
                    retCode = 211;
                    errMsg = "接口返回值为空";
                }
            }
            catch (WebException ex)
            {
                retCode = 221;
                errMsg = ex.Message;
            }
            catch (Exception ex)
            {
                retCode = 231;
                errMsg = ex.Message;
            }
            finally
            {
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append(",").Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);
                ReturnResult.Add(plannedItemField);
                ReturnResult.Add(parentOrderField);
                ReturnResult.Add(subShopOrderDataArrayField);
            }
            try
            {
                txtFile.WriteFile(SectionNamePath, Strb_Log.ToString());
            }
            catch (Exception)
            {
                throw;
            }
            return ReturnResult;
        }

        public override List<object> GetResultSimulation(List<object> objs)
        {
            // 与 GetResult 处理逻辑一致（参考 dataCollectForSfcEx）：打印相同的调用日志，仅不调用真实接口。
            StringBuilder Strb_Log = new StringBuilder();
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;

            miCheckShoporderInfoRequest Request = new miCheckShoporderInfoRequest();
            Request.site = model.SiteField;
            Request.resource = model.ResourceField;
            miCheckShoporder Request1 = new miCheckShoporder();
            Request1.Request = Request;

            int retCode = 111;
            string errMsg = string.Empty;
            string parentOrderField = string.Empty;
            string plannedItemField = string.Empty;
            List<subShopOrderDataArray> subShopOrderDataArrayField = new List<subShopOrderDataArray>();
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("\r\n");
                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");

                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");

                // 模拟判定：取代真实接口返回(response.@return.code/message/字段)
                var (simCode, simMsg) = SimulateVerdict();
                retCode = simCode;
                errMsg = simMsg;
                if (retCode == 0)
                {
                    // 从 MesDataModel(MESCFG.ini 返回项)读取仿真返回值；为空则返回空
                    parentOrderField = model.ParentOrder;
                    plannedItemField = model.PlannedItem;
                    if (!string.IsNullOrEmpty(model.ShopOrder))
                    {
                        subShopOrderDataArrayField.Add(new subShopOrderDataArray
                        {
                            shopOrder = model.ShopOrder,
                            qtyOrder = model.QtyOrder,
                            planItem = model.PlanItem
                        });
                    }
                    else if (errMsg == "模拟OK" || errMsg == "随机模拟OK")
                    {
                        errMsg = "校验成功";
                    }
                }
            }
            catch (WebException ex)
            {
                retCode = 221;
                errMsg = ex.Message;
            }
            catch (Exception ex)
            {
                retCode = 231;
                errMsg = ex.Message;
            }
            finally
            {
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append(",").Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);
                ReturnResult.Add(plannedItemField);
                ReturnResult.Add(parentOrderField);
                ReturnResult.Add(subShopOrderDataArrayField);
            }
            try
            {
                txtFile.WriteFile(SectionNamePath, Strb_Log.ToString());
            }
            catch (Exception)
            {
                throw;
            }
            return ReturnResult;
        }

    }
}
