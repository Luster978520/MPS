using System;
using System.ComponentModel;


namespace MPS.Tool
{
    public class TagResult : INotifyPropertyChanged
    {

        private object _value;
        public object Value
        {
            get => _value;
            private set
            {
                _value = value;
                // 防御：关闭过程中 WPF 绑定/弱事件正在清理，PropertyChanged 可能因跨线程抛出；
                // 此处吞掉异常避免把关闭流程打断（值本身已写入，不影响其它读者）。
                try
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
                }
                catch { }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        internal void SetValue(object value) => Value = value;

        public bool Available { get; private set; }
        internal void SetAvailable(bool available)
        {
            this.Available = available;
        }
    }
}