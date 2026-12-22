using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using MiAssembleAndCollectDataForSfc.miAssmebleAndCollectDataForSfc;
using System.Net;
using System.Configuration;
using System.Data;

namespace MiAssembleAndCollectDataForSfc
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
            MiAssembleAndCollectDataForSfcServiceService webservice = new MiAssembleAndCollectDataForSfcServiceService();
            ICredentials credentials = new NetworkCredential(model.UserName, model.PassWord);
            webservice.Url = model.Url;
            webservice.Timeout = model.TimeOut;
            webservice.Credentials = credentials;
            assembleAndCollectDataForSfcRequest Request = new assembleAndCollectDataForSfcRequest();
            Request.site = model.SiteField;
            Request.dcGroup = model.DcGroupField;
            Request.user = model.UserField;
            Request.dcGroupRevision = model.DcGroupRevisionField;
            Request.operation = model.OperationField;
            Request.operationRevision = "#";
            Request.resource = model.ResourceField;
            miAssmebleAndCollectDataForSfc.miAssmebleAndCollectDataForSfc Request1 = new miAssmebleAndCollectDataForSfc.miAssmebleAndCollectDataForSfc();
            Request1.AssembleAndCollectDataForSfcRequest = Request;
            Request.activityId = model.ActivityIdField;
            Request.modeProcessSFC = model.AssembleAndCollectDataForSfcModeProcessSfcField;
            string sfc = string.Empty;
            List<miInventoryData> invDatas = new List<miInventoryData>();
            if (objs != null && objs.Count >= 2)
            {
                sfc = (string)objs[0];
                invDatas = (List<miInventoryData>)objs[1];
            }
            else
            {
                txtFile.WriteFile(SectionNamePath, "Invalid input params");
                return null;
            }
            Request.inventoryArray = invDatas.ToArray();
            if (objs.Count >= 3)
            {

                List<machineIntegrationParametricData> datas = new List<machineIntegrationParametricData>();
                datas = (List<machineIntegrationParametricData>)objs[2];

                Request.sfc = sfc;
                Request.parametricDataArray = datas.ToArray();
            }
            Request.sfc = sfc;
            int retCode = 111;
            string errMsg = string.Empty;
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("模组号:").Append(",").Append(Request.sfc).Append("\r\n");

                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");
                miAssmebleAndCollectDataForSfcResponse response = webservice.miAssmebleAndCollectDataForSfc(Request1);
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
                            errMsg = "校验成功";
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
                Strb_Log.Append("返回代码").Append(",").Append(retCode).Append(",").Append("返回信息").Append(",").Append(errMsg).Append("\r\n");
                ReturnResult.Add(retCode);
                ReturnResult.Add(errMsg);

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
            Strb_Log = new StringBuilder();
            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;
            MiAssembleAndCollectDataForSfcServiceService webservice = new MiAssembleAndCollectDataForSfcServiceService();
            ICredentials credentials = new NetworkCredential(model.UserName, model.PassWord);
            webservice.Url = model.Url;
            webservice.Timeout = model.TimeOut;
            webservice.Credentials = credentials;
            assembleAndCollectDataForSfcRequest Request = new assembleAndCollectDataForSfcRequest();
            Request.site = model.SiteField;
            Request.dcGroup = model.DcGroupField;
            Request.user = model.UserField;
            Request.dcGroupRevision = model.DcGroupRevisionField;
            Request.operation = model.OperationField;
            Request.operationRevision = "#";
            Request.resource = model.ResourceField;
            miAssmebleAndCollectDataForSfc.miAssmebleAndCollectDataForSfc Request1 = new miAssmebleAndCollectDataForSfc.miAssmebleAndCollectDataForSfc();
            Request1.AssembleAndCollectDataForSfcRequest = Request;
            Request.activityId = model.ActivityIdField;
            Request.modeProcessSFC = model.AssembleAndCollectDataForSfcModeProcessSfcField;
            string sfc = (string)objs[0];
            //  List<object> invs = (List<object>)objs[1];
            List<miInventoryData> invDatas = new List<miInventoryData>();
            invDatas = (List<miInventoryData>)objs[1];
            //miInventoryData[] invDatas = new miInventoryData[invs.Count];
            //for (int i = 0; i < invs.Count; i++)
            //{
            //    miInventoryData data = new miInventoryData();
            //    data.qty = "1";
            //    data.inventory = invs[i].ToString();
            //    invDatas[i] = data;

            //}
            Request.inventoryArray = invDatas.ToArray();

            if (objs.Count >= 3)
            {
                //数据收集
                //  List<object> values = (List<object>)objs[2];
                List<machineIntegrationParametricData> datas = new List<machineIntegrationParametricData>();
                datas = (List<machineIntegrationParametricData>)objs[2];
                //for (int i = 0; i < values.Count; i++)
                //{
                //    machineIntegrationParametricData data = new machineIntegrationParametricData();
                //    data.value = (string)values[i];
                //    data.name = paramsDic[i].Key;
                //    data.dataType = (ParameterDataType)Enum.Parse((typeof(ParameterDataType)), paramsDic[i].Value);
                //    datas.Add(data);
                //}
                Request.sfc = sfc;
                Request.parametricDataArray = datas.ToArray();
            }
            Request.sfc = sfc;
            int retCode = 111;
            string errMsg = string.Empty;
            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("模组号:").Append(",").Append(Request.sfc).Append("\r\n");
                //Strb_Log.Append("电芯码:").Append(",");
                //foreach (var item in Request.inventoryArray)
                //{
                //    Strb_Log.Append($"{item.inventory}").Append(",");
                //}
                //Strb_Log.Append("\r\n");
                //Strb_Log.Append(ParameterLog(Request)).Append("\r\n");

                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");
                // miAssmebleAndCollectDataForSfcResponse response = webservice.miAssmebleAndCollectDataForSfc(Request1);
                //miAssmebleAndCollectDataForSfcResponse response = new miAssmebleAndCollectDataForSfcResponse();

                //Strb_Log.Append("返回参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(response).Replace(",", ";")).Append("\r\n");

                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");
                var verdict = SimulateVerdict();
                retCode = verdict.code;
                errMsg = verdict.msg;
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
