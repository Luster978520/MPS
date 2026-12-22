using System;
using System.ComponentModel;
using SqlSugar;

namespace MPS.Common.AuthService.Model
{
    [SugarTable("MesTagConfig")]
    public class MesTagConfig : INotifyPropertyChanged
    {
        [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
        public int Id { get; set; }

        [SugarColumn(IsNullable = false, Length = 50)]
        public string Pn { get; set; }

        [SugarColumn(IsNullable = false, Length = 100)]
        public string GroupName { get; set; }

        [SugarColumn(IsNullable = false, Length = 100)]
        public string TagName { get; set; }

        [SugarColumn(IsNullable = true, Length = 100)]
        public string MesName { get; set; }

        [SugarColumn(IsNullable = true)]
        public int MesDataType { get; set; }

        [SugarColumn(IsNullable = false, DefaultValue = "0")]
        public double LowerLimit { get; set; }

        [SugarColumn(IsNullable = false, DefaultValue = "0")]
        public double UpperLimit { get; set; }

        [SugarColumn(IsNullable = false, DefaultValue = "false")]
        public bool IsChecked { get; set; }

        [SugarColumn(IsNullable = false, DefaultValue = "false")]
        public bool IsUpload { get; set; }

        [SugarColumn(IsNullable = true, Length = 50)]
        public string DataGroup { get; set; } = "";

        [SugarColumn(DefaultValue = "CURRENT_TIMESTAMP")]
        public DateTime CreatedTime { get; set; }

        /// <summary>变量最新值（非持久化，UI 实时显示用）。</summary>
        [SugarColumn(IsIgnore = true)]
        public string CurrentValue
        {
            get => _currentValue;
            set { _currentValue = value; OnPropertyChanged(nameof(CurrentValue)); }
        }
        private string _currentValue;

        /// <summary>是否超出上下限范围（非持久化，开启校验时生效）。</summary>
        [SugarColumn(IsIgnore = true)]
        public bool IsOutOfRange
        {
            get => _isOutOfRange;
            set { _isOutOfRange = value; OnPropertyChanged(nameof(IsOutOfRange)); }
        }
        private bool _isOutOfRange;

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
