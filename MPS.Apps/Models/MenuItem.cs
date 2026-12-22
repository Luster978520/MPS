using System.ComponentModel;

namespace MPS.Apps
{
    public class MenuItem : INotifyPropertyChanged
    {
        private string _title;
        public string Title
        {
            get { return _title; }
            set
            {
                if (_title != value)
                {
                    _title = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
                }
            }
        }
        public string Icon { get; set; }
        /// <summary>用于标识"全部日志"等特殊项，避免依赖本地化的显示标题做逻辑判断</summary>
        public bool IsAllLogs { get; set; }
        public event PropertyChangedEventHandler PropertyChanged;
    }
}