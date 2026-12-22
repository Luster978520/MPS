using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using MPS.Apps.ViewModels;

namespace MPS.Apps.Views
{
    /// <summary>
    /// CardLoginDialog.xaml 的交互逻辑
    /// </summary>
    public partial class CardLoginDialog : UserControl
    {
        CardLoginDialogViewModel vm;
        private DispatcherTimer _inputTimer;
        private StringBuilder _inputBuffer;
        private bool _isCardMode = false;
        private int _cardTimeInterval = 150;

        public CardLoginDialog()
        {
            InitializeComponent();

            _inputBuffer = new StringBuilder();

            Loaded += (s, e) =>
            {
                vm = (CardLoginDialogViewModel)this.DataContext;

                // 检查是否启用刷卡模式
                string loginByCard = ConfigurationManager.AppSettings["LoginByCard"];
                if (bool.TryParse(loginByCard, out _isCardMode) && _isCardMode)
                {
                    string cardTimeString = ConfigurationManager.AppSettings["CardTime"] ?? "400";
                    if (!int.TryParse(cardTimeString, out _cardTimeInterval))
                    {
                        _cardTimeInterval = 150;
                    }
                }

                tbx_CardNum.Focus();
            };
        }

        private void PreviewKeyDownLogin(object sender, KeyEventArgs e)
        {

            if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                return;
            }

            if (!_isCardMode)
            {
                if (e.Key == Key.Enter)
                {
                    vm.OnCardRead(vm.CardNumber);
                }

                return;
            }


            if (e.Key == Key.Enter)
            {
                StopInputTimer();
                string cardNumber = _inputBuffer.ToString();
                if (!string.IsNullOrWhiteSpace(cardNumber))
                {
                    vm.CardNumber = cardNumber;
                    vm.OnCardRead(cardNumber);
                }
                _inputBuffer.Clear();
                e.Handled = true;
                return;
            }


            string inputChar = GetCharFromKey(e.Key);
            if (!string.IsNullOrEmpty(inputChar))
            {
                _inputBuffer.Append(inputChar);

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    tbx_CardNum.Clear();
                }), DispatcherPriority.Render);

                RestartInputTimer();
            }

            e.Handled = true;
        }

        /// <summary>
        /// 重启输入定时器
        /// </summary>
        private void RestartInputTimer()
        {
            StopInputTimer();

            _inputTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(_cardTimeInterval),
                DispatcherPriority.Normal,
                OnInputTimeout,
                Dispatcher);
            _inputTimer.Start();
        }

        /// <summary>
        /// 停止输入定时器
        /// </summary>
        private void StopInputTimer()
        {
            if (_inputTimer != null)
            {
                _inputTimer.Stop();
                _inputTimer = null;
            }
        }

        /// <summary>
        /// 输入超时：说明是人工输入，清空缓存
        /// </summary>
        private void OnInputTimeout(object sender, EventArgs e)
        {
            StopInputTimer();
            _inputBuffer.Clear();
        }

        /// <summary>
        /// 将Key转换为对应的字符
        /// </summary>
        private string GetCharFromKey(Key key)
        {
            // 数字键
            if (key >= Key.D0 && key <= Key.D9)
            {
                return (key - Key.D0).ToString();
            }

            // 数字小键盘
            if (key >= Key.NumPad0 && key <= Key.NumPad9)
            {
                return (key - Key.NumPad0).ToString();
            }

            // 字母键
            if (key >= Key.A && key <= Key.Z)
            {
                return key.ToString().ToLower();
            }

            // 其他常用字符
            switch (key)
            {
                case Key.Space:
                    return " ";
                case Key.OemMinus:
                case Key.Subtract:
                    return "-";
                case Key.OemPlus:
                case Key.Add:
                    return "+";
                case Key.Decimal:
                case Key.OemPeriod:
                    return ".";
                case Key.OemComma:
                    return ",";
                case Key.Divide:
                    return "/";
                case Key.Multiply:
                    return "*";
                default:
                    return string.Empty;
            }
        }
    }
}
