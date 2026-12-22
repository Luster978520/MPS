using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Prism.Events;
using MPS.Common.Models;

namespace MPS.Common
{
    public class LogMessage:PubSubEvent<LogModel>
    {

    }
}
