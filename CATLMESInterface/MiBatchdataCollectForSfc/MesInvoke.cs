using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CatlMesBase;
using MiBatchdataCollectForSfc.MiBatchdataCollectForSfc;
using System.Net;
using System.Configuration;
using System.Xml.Linq;
using System.Diagnostics.Contracts;

namespace MiBatchdataCollectForSfc
{
    public class SfcResult
    {
        public string Sfc { get; set; }
        public int Code { get; set; }
        public string Message { get; set; }
    }

    public class MesInvoke : MesInvokeBase
    {
        public string SectionNamePath;
        public MesInvoke(string configfile, string SectionName, string interfaceName, string paramsConfigFile = "") : base(configfile, SectionName, interfaceName, paramsConfigFile)
        {
            Model = new MesDataModel(configfile, SectionName);
            TxtFile.ExistsPath(SectionName);
            SectionNamePath = SectionName;
        }

        public override List<object> GetResult(List<object> objs)
        {
            StringBuilder Strb_Log = new StringBuilder();
            List<sfcObj> datas = new List<sfcObj>();

            if (objs != null && objs.Count == 1)
            {
                datas = (List<sfcObj>)objs[0];
            }
            else
            {
                txtFile.WriteFile(SectionNamePath, "Invalid input params");
                return null;
            }

            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;
            MiBatchdataCollectForSfcServiceService webservice = new MiBatchdataCollectForSfcServiceService();
            ICredentials credentials = new NetworkCredential(model.UserName, model.PassWord);
            webservice.Url = model.Url;
            webservice.Timeout = model.TimeOut;
            webservice.Credentials = credentials;
            webservice.PreAuthenticate = true;

            miBatchdataCollectForSfcRequest Request = new miBatchdataCollectForSfcRequest();
            Request.site = model.SiteField;
            Request.dcGroup = model.DcGroupField;
            Request.dcGroupRevision = model.DcGroupRevisionField;
            Request.operation = model.OperationField;
            Request.operationRevision = model.OperationRevisionField;
            Request.resource = model.ResourceField;
            Request.usageSeq = model.UsageSeqField;
            Request.user = model.UserField;
            Request.modeProcessSfc = model.BatchdataCollectForSfcModeProcessSfc;
            Request.SfcArray = datas.ToArray();

            batchdataCollect Request1 = new batchdataCollect();
            Request1.MiBatchdataCollectForSfcRequest = Request;

            int retCode = 111;
            string errMsg = string.Empty;
            List<SfcResult> sfcResults = new List<SfcResult>();

            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("模组号:").Append(",").Append(string.Join(",", Request.SfcArray.Select(item => item.sfc))).Append("\r\n");
                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");

                batchdataCollectResponse response = webservice.batchdataCollect(Request1);
                Strb_Log.Append("返回参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(response).Replace(",", ";")).Append("\r\n");

                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");

                if (response != null)
                {
                    if (response.@return != null)
                    {
                        retCode = response.@return.code;
                        errMsg = response.@return.message;

                        if (retCode != 0)
                        {
                            // 服务端报错，无sfcList
                            Strb_Log.Append("服务端报错:").Append(retCode).Append(",").Append(errMsg).Append("\r\n");
                        }
                        else
                        {
                            // 服务端成功，遍历sfcList
                            if (response.@return.sfcList != null && response.@return.sfcList.Length > 0)
                            {
                                foreach (var item in response.@return.sfcList)
                                {
                                    SfcResult sr = new SfcResult
                                    {
                                        Sfc = item.sfc,
                                        Code = item.code,
                                        Message = item.message
                                    };
                                    sfcResults.Add(sr);

                                    Strb_Log.Append(item.sfc).Append(",").Append(item.code).Append(",").Append(item.message).Append("\r\n");

                                    // 取第一个报错的SFC作为最终retCode
                                    if (item.code != 0 && retCode == 0)
                                    {
                                        retCode = item.code;
                                        errMsg = item.message;
                                    }
                                }
                            }

                            // 全部SFC成功则retCode保持0
                            if (retCode == 0)
                            {
                                errMsg = "校验成功";
                            }
                        }
                    }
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
                ReturnResult.Add(sfcResults);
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
            StringBuilder Strb_Log = new StringBuilder();
            List<sfcObj> datas = new List<sfcObj>();

            if (objs != null && objs.Count == 1)
            {
                datas = (List<sfcObj>)objs[0];
            }
            else
            {
                txtFile.WriteFile(SectionNamePath, "Invalid input params");
                return null;
            }

            List<object> ReturnResult = new List<object>();
            MesDataModel model = (MesDataModel)Model;

            miBatchdataCollectForSfcRequest Request = new miBatchdataCollectForSfcRequest();
            Request.site = model.SiteField;
            Request.dcGroup = model.DcGroupField;
            Request.dcGroupRevision = model.DcGroupRevisionField;
            Request.operation = model.OperationField;
            Request.operationRevision = model.OperationRevisionField;
            Request.resource = model.ResourceField;
            Request.usageSeq = model.UsageSeqField;
            Request.user = model.UserField;
            Request.modeProcessSfc = model.BatchdataCollectForSfcModeProcessSfc;
            Request.SfcArray = datas.ToArray();

            batchdataCollect Request1 = new batchdataCollect();
            Request1.MiBatchdataCollectForSfcRequest = Request;

            int retCode = 111;
            string errMsg = string.Empty;
            List<SfcResult> sfcResults = new List<SfcResult>();

            try
            {
                DateTime dtStartTime = DateTime.Now;
                Strb_Log.Append(dtStartTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("开始调用").Append(",").Append("模组号:").Append(",").Append(string.Join(",", Request.SfcArray.Select(item => item.sfc))).Append("\r\n");
                Strb_Log.Append("上传参数:").Append(",").Append(Newtonsoft.Json.JsonConvert.SerializeObject(Request1, new Newtonsoft.Json.JsonSerializerSettings { Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() } }).Replace(",", ";")).Append("\r\n");

                var (retCodeVerdict, errMsgVerdict) = SimulateVerdict();
                retCode = retCodeVerdict;
                errMsg = errMsgVerdict;

                DateTime dtEndTime = DateTime.Now;
                TimeSpan span = dtEndTime - dtStartTime;
                string WasteTime = span.TotalMilliseconds.ToString();
                Strb_Log.Append(dtEndTime.ToString("yyyy/MM/dd HH:mm:ss:fff")).Append(",").Append("调用结束").Append("\r\n");
                Strb_Log.Append("耗时:").Append(",").Append(WasteTime).Append("ms").Append("\r\n");

                if (retCode == 0)
                {
                    foreach (var item in datas)
                    {
                        SfcResult sr = new SfcResult
                        {
                            Sfc = item != null ? item.sfc : "",
                            Code = 0,
                            Message = "校验成功"
                        };
                        sfcResults.Add(sr);

                        Strb_Log.Append(sr.Sfc).Append(",").Append(sr.Code).Append(",").Append(sr.Message).Append("\r\n");
                    }

                    errMsg = "校验成功";
                }
                else
                {
                    Strb_Log.Append("服务端报错:").Append(retCode).Append(",").Append(errMsg).Append("\r\n");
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
                ReturnResult.Add(sfcResults);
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