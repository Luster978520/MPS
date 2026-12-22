using Prism.Commands;
using Prism.Mvvm;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using Prism.Services.Dialogs;
using Microsoft.Win32;
using System.IO;
using System.Text;

namespace MPS.Apps.ViewModels
{
    public class TranslationEditorViewModel : BindableBase, IDialogAware
    {
        private readonly IDialogService _dialogService;

        public string Title => LanguageManager.Instance["TransEditor_Title"];

        public event Action<IDialogResult> RequestClose;

        public TranslationEditorViewModel(IDialogService dialogService)
        {
            _dialogService = dialogService;

            SaveCommand = new DelegateCommand(Save);
            CloseCommand = new DelegateCommand(Close);
            ImportCommand = new DelegateCommand(Import);
            ExportCommand = new DelegateCommand(Export);

            Languages = new ObservableCollection<LanguageManager.LanguageInfo>(LanguageManager.Instance.SupportedLanguages);

            // 默认：左=当前语言，右=英文
            _leftLanguage = Languages.FirstOrDefault(l => l.Code == LanguageManager.Instance.CurrentLanguage) ?? Languages.FirstOrDefault();
            _rightLanguage = Languages.FirstOrDefault(l => l.Code == "en-US") ?? Languages.FirstOrDefault();
        }

        private ObservableCollection<LanguageManager.LanguageInfo> _languages;
        public ObservableCollection<LanguageManager.LanguageInfo> Languages
        {
            get => _languages;
            set => SetProperty(ref _languages, value);
        }

        private LanguageManager.LanguageInfo _leftLanguage;
        public LanguageManager.LanguageInfo LeftLanguage
        {
            get => _leftLanguage;
            set
            {
                if (SetProperty(ref _leftLanguage, value) && value != null)
                    LoadRows();
            }
        }

        private LanguageManager.LanguageInfo _rightLanguage;
        public LanguageManager.LanguageInfo RightLanguage
        {
            get => _rightLanguage;
            set
            {
                if (SetProperty(ref _rightLanguage, value) && value != null)
                    LoadRows();
            }
        }

        private ObservableCollection<TranslationRow> _rows;
        public ObservableCollection<TranslationRow> Rows
        {
            get => _rows;
            set => SetProperty(ref _rows, value);
        }

        public DelegateCommand SaveCommand { get; }
        public DelegateCommand CloseCommand { get; }
        public DelegateCommand ImportCommand { get; }
        public DelegateCommand ExportCommand { get; }

        /// <summary>一行：一个 key + 左侧语言值 + 右侧语言值</summary>
        public class TranslationRow : BindableBase
        {
            public string Key { get; set; }
            private string _leftValue;
            public string LeftValue
            {
                get => _leftValue;
                set => SetProperty(ref _leftValue, value);
            }
            private string _rightValue;
            public string RightValue
            {
                get => _rightValue;
                set => SetProperty(ref _rightValue, value);
            }
        }

        public void OnDialogOpened(IDialogParameters parameters)
        {
            LoadRows();
        }

        private void LoadRows()
        {
            if (LeftLanguage == null || RightLanguage == null) return;
            var lang = LanguageManager.Instance;
            string leftCode = LeftLanguage.Code;
            string rightCode = RightLanguage.Code;
            var rows = new ObservableCollection<TranslationRow>();
            foreach (var key in lang.AllKeys)
            {
                rows.Add(new TranslationRow
                {
                    Key = key,
                    LeftValue = lang.Get(key, leftCode) ?? key,
                    RightValue = lang.Get(key, rightCode) ?? key
                });
            }
            Rows = rows;
        }

        private void Save()
        {
            if (LeftLanguage == null || RightLanguage == null) return;
            var lang = LanguageManager.Instance;
            string leftCode = LeftLanguage.Code;
            string rightCode = RightLanguage.Code;
            int changed = 0;
            List<string> errors = null;
            foreach (var row in Rows)
            {
                try
                {
                    if (row.LeftValue != (lang.Get(row.Key, leftCode) ?? row.Key))
                    {
                        lang.SetTranslation(row.Key, leftCode, row.LeftValue);
                        changed++;
                    }
                    if (row.RightValue != (lang.Get(row.Key, rightCode) ?? row.Key))
                    {
                        lang.SetTranslation(row.Key, rightCode, row.RightValue);
                        changed++;
                    }
                }
                catch (Exception ex)
                {
                    if (errors == null) errors = new List<string>();
                    errors.Add($"{row.Key}: {ex.Message}");
                }
            }

            if (errors != null && errors.Count > 0)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"],
                    "保存失败，以下 Key 写入出错：\n" + string.Join("\n", errors.Take(5)));
                return;
            }

            // 若编辑涉及当前语言，刷新界面绑定
            if (leftCode == lang.CurrentLanguage || rightCode == lang.CurrentLanguage)
                lang.ReloadAndRefresh();

            if (changed > 0)
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                    LanguageManager.Instance.L("TransEditor_Saved", changed));
            else
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"],
                    "没有检测到需要保存的变更");
        }

        private void Close()
        {
            RequestClose?.Invoke(new DialogResult(ButtonResult.OK));
        }

        private void Import()
        {
            var dlg = new OpenFileDialog
            {
                Filter = LanguageManager.Instance["File_CsvFilter"],
                Title = LanguageManager.Instance["TransEditor_ImportTitle"]
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var lines = File.ReadAllLines(dlg.FileName, Encoding.UTF8);
                if (lines.Length < 2) return;
                var header = SplitCsvLine(lines[0]);
                int keyIdx = header.FindIndex(h => EqualsIgnoreCase(h, "Key"));
                if (keyIdx < 0) return;

                // 建立 语言列索引（Header 为语言码）
                var colIndex = new Dictionary<string, int>();
                for (int i = 0; i < header.Count; i++)
                {
                    string h = header[i].Trim();
                    if (!string.IsNullOrEmpty(h) && !string.IsNullOrEmpty(h) && !EqualsIgnoreCase(h, "Key"))
                        colIndex[h] = i;
                }

                foreach (var line in lines.Skip(1))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var cols = SplitCsvLine(line);
                    if (cols.Count <= keyIdx) continue;
                    string key = cols[keyIdx].Trim();
                    if (string.IsNullOrEmpty(key)) continue;

                    var row = Rows.FirstOrDefault(r => r.Key == key);
                    if (row != null)
                    {
                        if (LeftLanguage != null && colIndex.ContainsKey(LeftLanguage.Code))
                            row.LeftValue = cols[colIndex[LeftLanguage.Code]];
                        if (RightLanguage != null && colIndex.ContainsKey(RightLanguage.Code))
                            row.RightValue = cols[colIndex[RightLanguage.Code]];
                    }
                    else
                    {
                        string lv = LeftLanguage != null && colIndex.ContainsKey(LeftLanguage.Code) ? cols[colIndex[LeftLanguage.Code]] : "";
                        string rv = RightLanguage != null && colIndex.ContainsKey(RightLanguage.Code) ? cols[colIndex[RightLanguage.Code]] : "";
                        Rows.Add(new TranslationRow { Key = key, LeftValue = lv, RightValue = rv });
                    }
                }
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["TransEditor_Imported"]);
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("TransEditor_ImportFail", ex.Message));
            }
        }

        private void Export()
        {
            var dlg = new SaveFileDialog
            {
                Filter = LanguageManager.Instance["File_CsvOnlyFilter"],
                FileName = LanguageManager.Instance["TransEditor_ExportFileName"],
                Title = LanguageManager.Instance["TransEditor_ExportTitle"]
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var lang = LanguageManager.Instance;
                // 导出所有语言列
                var codes = lang.LoadedLanguages.ToList();
                var sb = new StringBuilder();
                sb.AppendLine("Key," + string.Join(",", codes));
                foreach (var row in Rows)
                {
                    var vals = codes.Select(c => lang.Get(row.Key, c) ?? "").ToList();
                    sb.AppendLine(EscapeCsv(row.Key) + "," + string.Join(",", vals.Select(v => EscapeCsv(v))));
                }
                File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Toast"], LanguageManager.Instance["TransEditor_Exported"]);
            }
            catch (Exception ex)
            {
                _dialogService.ShowNotification(LanguageManager.Instance["Common_Error"], LanguageManager.Instance.L("TransEditor_ExportFail", ex.Message));
            }
        }

        private static bool EqualsIgnoreCase(string a, string b) =>
            string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);

        private static string EscapeCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Contains(",") || s.Contains("\"") || s.Contains("\n") || s.Contains("\r"))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private static List<string> SplitCsvLine(string line)
        {
            var matches = System.Text.RegularExpressions.Regex.Matches(line,
                "(?:^|,)(?:\"(?<val>(?:[^\"]|\"\")*)\"|(?<val>[^,]*))",
                System.Text.RegularExpressions.RegexOptions.Compiled);
            var result = new List<string>(matches.Count);
            foreach (System.Text.RegularExpressions.Match m in matches)
            {
                var val = m.Groups["val"].Value;
                if (val != null && val.Contains("\"\""))
                    val = val.Replace("\"\"", "\"");
                result.Add(val);
            }
            return result;
        }

        public bool CanCloseDialog() => true;

        public void OnDialogClosed() { }
    }
}