using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using miReleaseSfcByOrder.miReleaseSfcWithActivityByShoporder;
using System.Net;
using System.Configuration;
using System.Threading;

namespace miReleaseSfcByOrder
{
    public class MesInvoke:MesInvokeBase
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
            string modCode = string.Empty;
            Strb_Log = new StringBuilder();
            int qty = 0;
            string order = string.Empty;
            if (objs != null && objs.Count == 2)
            {
                qty = int.Parse(objs[0].ToString());
                order = objs[1].ToString();
            }
            else
            {
                txtFile.WriteFile(SectionNamePath,"Invalid input params");
                return null;
            }
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;
            MiReleaseSfcWithActivityServiceService webservice = new MiReleaseSfcWithActivityServiceService();
            ICredentials credentials = new NetworkCredential(model.UserName, model.PassWord);
            webservice.Url = model.Url;
            webservice.Timeout = model.TimeOut;
            webservice.Credentials = credentials;

            releaseSfcWithActivityRequest Request = new releaseSfcWithActivityRequest();
            Request.site = model.SiteField;
            Request.operation = model.OperationField;
            Request.operationRevision = model.OperationRevisionField;
            Request.resource = model.ResourceField;
            Request.user = model.UserField;
            Request.activity = model.ActivityField;
            Request.isCarrierType = model.IsCarrierTypeField;
            Request.modeProcessSFC = model.ReleaseSfcByOrderModeProcessSFCField;

            Request.sfcQty = qty;
            Request.shopOrder = order;
            miReleaseSfcWithActivityByShoporder.miReleaseSfcWithActivityByShoporder  Request1 = new miReleaseSfcWithActivityByShoporder.miReleaseSfcWithActivityByShoporder();
            Request1.ReleaseSfcWithActivityRequest = Request;
            int retCode = 111;
            string errMsg = string.Empty;
            List<string> sfcs = new List<string>();
            for (int i = 0; i < qty; i++)
            {
                sfcs.Add(string.Empty);
            }
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("sfcQty:").Append(",").Append(Request.sfcQty).Append("\r\n");


                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");
                miReleaseSfcWithActivityByShoporderResponse response = webservice.miReleaseSfcWithActivityByShoporder(Request1);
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
                            if (string.IsNullOrEmpty(errMsg))
                            {
                                errMsg = response.@return.message;
                            }
                            else
                            {
                                //将中英文均显示
                                errMsg += "\r\n";
                                errMsg += response.@return.message;
                            }
                        }
                        else
                        {
                            //modCode = response.@return.sfcArray[0].sfc;
                            for (int i = 0; i < qty; i++)
                            {
                                sfcs[i] = response.@return.sfcArray[i].sfc;
                            }
                            errMsg = "释放模组号成功";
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
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append("SFC").Append(sfcs[0]).Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);
                ReturnResult.Add(sfcs);
            }
            try
            {
                txtFile.WriteFile(SectionNamePath,Strb_Log.ToString());
            }
            catch (Exception)
            {
                throw;
            }
            return ReturnResult;
        }

        public override List<object> GetResultSimulation(List<object> objs)
        {
            Strb_Log = new StringBuilder();
            int qty = 1;
            string order = string.Empty;
            if (objs != null && objs.Count == 2)
            {
                qty = int.Parse(objs[0].ToString());
                order = objs[1].ToString();
            }
            else
            {
                txtFile.WriteFile(SectionNamePath,"Invalid input params");
                return null;
            }
            qty = 1;
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;
            MiReleaseSfcWithActivityServiceService webservice = new MiReleaseSfcWithActivityServiceService();
            ICredentials credentials = new NetworkCredential(model.UserName, model.PassWord);
            webservice.Url = model.Url;
            webservice.Timeout = model.TimeOut;
            webservice.Credentials = credentials;

            releaseSfcWithActivityRequest Request = new releaseSfcWithActivityRequest();
            Request.site = model.SiteField;
            Request.operation = model.OperationField;
            Request.operationRevision = model.OperationRevisionField;
            Request.resource = model.ResourceField;
            Request.user = model.UserField;
            Request.activity = model.ActivityField;
            Request.isCarrierType = model.IsCarrierTypeField;
            Request.modeProcessSFC = model.ReleaseSfcByOrderModeProcessSFCField;
            Request.ColumnOrRowFirstSpecified = false;

            Request.sfcQty = qty;

            Request.shopOrder = order;

            miReleaseSfcWithActivityByShoporder.miReleaseSfcWithActivityByShoporder Request1 = new miReleaseSfcWithActivityByShoporder.miReleaseSfcWithActivityByShoporder();
            Request1.ReleaseSfcWithActivityRequest = Request;
            int retCode = 111;
            List<string> SfcArr = new List<string>();
            string moddCode = string.Empty;
            string errMsg = string.Empty;
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("sfcQty:").Append(",").Append(Request.sfcQty).Append("\r\n");
                Strb_Log.Append(ParameterLog(Request)).Append("\r\n");
                //miReleaseSfcWithActivity.miReleaseSfcWithActivityResponse response = webservice.miReleaseSfcWithActivity(Request1);
                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");
                var verdict = SimulateVerdict();
                retCode = verdict.code;
                errMsg = verdict.msg;


                moddCode = "SFC" + DateTime.Now.ToString("yyyyMMddhhmmss");
                SfcArr.Add(moddCode);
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
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);
                ReturnResult.Add(SfcArr);
            }
            try
            {
                txtFile.WriteFile(SectionNamePath,Strb_Log.ToString());
            }
            catch (Exception)
            {
                throw;
            }
            return ReturnResult;
        }
        protected StringBuilder ParameterLog(releaseSfcWithActivityRequest request)//数据收集参数
        {
            StringBuilder temp = new StringBuilder();
            temp.Append("调用传参:").Append(",");
            temp.Append("site=").Append(request.site.ToString()).Append("; operation=").Append(request.operation.ToString()).Append("; operationRevision=").Append(request.operationRevision).Append("; ");
            temp.Append("resource=").Append(request.resource.ToString()).Append("; user=").Append(request.user.ToString()).Append("; ");
            temp.Append("activity=").Append(request.activity.ToString()).Append("; isCarrierType=").Append(request.isCarrierType.ToString()).Append("; modeProcessSFC=").Append(request.modeProcessSFC.ToString()).Append("; ");
            temp.Append("ShopOrder=").Append(request.shopOrder.ToString()).Append("ColumnOrRowFirst=").Append(request.ColumnOrRowFirstSpecified);
            return temp;
        }
    }
}
