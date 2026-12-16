using Microsoft.Win32;
using MySql.Data.MySqlClient;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Tesseract;

namespace wpf_project
{
    public partial class ExpenseEditorForm : Window
    {
        private readonly string _connectionString;
        private readonly DateTime _targetDate;
        private readonly int? _editingExpenseId;
        private string _selectedImagePath = "";
        private bool _isModal = false;

        public bool IsSaved { get; private set; }

        public ExpenseEditorForm(string connectionString, DateTime targetDate, int? editingExpenseId = null)
        {
            InitializeComponent();
            _connectionString = connectionString;
            _targetDate = targetDate;
            _editingExpenseId = editingExpenseId;

            Title = _editingExpenseId.HasValue ? "지출 내역 수정" : "지출 · 영수증 등록";
            TargetDateLabel.Text = $"대상 날짜: {_targetDate:yyyy-MM-dd}";

            if (_editingExpenseId.HasValue)
            {
                LoadExistingExpense(_editingExpenseId.Value);
            }
            else
            {
                TimeBox.Text = DateTime.Now.ToString("HH:mm");
            }
        }

        public new bool? ShowDialog()
        {
            _isModal = true;
            return base.ShowDialog();
        }

        private void LoadExistingExpense(int expenseId)
        {
            const string sql = @"
                SELECT title, category, amount, tx_time, icon, receipt_path
                FROM transactions
                WHERE id = @id;";

            try
            {
                using (var conn = new MySqlConnection(_connectionString))
                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@id", expenseId);
                    conn.Open();

                    using (var reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            StoreBox.Text = reader["title"]?.ToString() ?? "";
                            AmountBox.Text = reader["amount"]?.ToString() ?? "";
                            TimeBox.Text = reader["tx_time"]?.ToString() ?? "";
                            SelectCategoryByText(reader["category"]?.ToString() ?? "기타");
                            IconBox.Text = reader["icon"]?.ToString() ?? "🧾";
                            _selectedImagePath = reader["receipt_path"]?.ToString() ?? "";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"기존 내역 조회 오류:\n{ex.Message}", "DB 오류");
            }
        }

        private void SelectCategoryByText(string category)
        {
            for (int i = 0; i < CategoryBox.Items.Count; i++)
            {
                if (CategoryBox.Items[i] is ComboBoxItem item &&
                    item.Content?.ToString() == category)
                {
                    CategoryBox.SelectedIndex = i;
                    return;
                }
            }
            CategoryBox.SelectedIndex = 0;
        }

        private void SwitchInputMode_Click(object sender, RoutedEventArgs e)
        {
            bool isManual = ReferenceEquals(sender, ManualModeButton);
            OcrPanel.Visibility = isManual ? Visibility.Collapsed : Visibility.Visible;
            ScanStatusText.Text = isManual
                ? "수동 입력 모드입니다. 상호명과 금액을 직접 입력하세요."
                : "영수증 이미지를 선택하면 글자와 결제 금액을 자동으로 추출합니다.";
        }

        private async void PickReceiptImage_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "이미지 파일 (*.png;*.jpg;*.jpeg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp"
            };

            if (dialog.ShowDialog() != true) return;

            _selectedImagePath = dialog.FileName;
            var sourceBtn = sender as Button;
            if (sourceBtn != null) sourceBtn.IsEnabled = false;

            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(_selectedImagePath);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                ReceiptPreviewImage.Source = bitmap;

                ScanStatusText.Text = "영수증 OCR 텍스트 인식 중...";

                string ocrText = await Task.Run(() => RecognizeReceiptText(_selectedImagePath));

                if (!string.IsNullOrWhiteSpace(ocrText))
                {
                    var lines = ocrText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                       .Select(l => l.Trim())
                                       .Where(l => l.Length >= 2)
                                       .ToList();

                    if (lines.Count > 0)
                    {
                        StoreBox.Text = lines[0];
                    }

                    int detectedAmount = ParseReceiptAmount(ocrText);
                    if (detectedAmount > 0)
                    {
                        AmountBox.Text = detectedAmount.ToString();
                    }

                    AutoClassifyCategory(ocrText);
                    ScanStatusText.Text = detectedAmount > 0
                        ? $"OCR 완료! 추출 금액: {detectedAmount:N0}원 (확인 후 저장하세요)"
                        : "OCR 완료 — 금액 칸만 확인 후 저장하세요.";
                }
                else
                {
                    StoreBox.Text = System.IO.Path.GetFileNameWithoutExtension(_selectedImagePath);
                    ScanStatusText.Text = "텍스트를 찾지 못했습니다. 금액을 직접 입력해 주세요.";
                }
            }
            catch (Exception ex)
            {
                ScanStatusText.Text = "OCR 처리 중 오류가 발생했습니다. 금액을 직접 입력해 주세요.";
                MessageBox.Show($"영수증 인식 오류:\n{ex.Message}", "OCR 안내");
            }
            finally
            {
                if (sourceBtn != null) sourceBtn.IsEnabled = true;
            }
        }

        private static string RecognizeReceiptText(string imagePath)
        {
            string tessDataPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tessdata");
            if (!Directory.Exists(tessDataPath))
            {
                throw new DirectoryNotFoundException($"tessdata 폴더를 찾을 수 없습니다: {tessDataPath}");
            }

            using (var engine = new TesseractEngine(tessDataPath, "kor+eng", EngineMode.Default))
            using (var img = Pix.LoadFromFile(imagePath))
            using (var page = engine.Process(img))
            {
                return page.GetText() ?? "";
            }
        }

        private static int ParseReceiptAmount(string text)
        {
            var keywordMatch = Regex.Match(text, @"(합계|총액|결제금액|승인금액|받을금액)[^\d]{0,10}([\d,]{3,12})");
            if (keywordMatch.Success &&
                int.TryParse(keywordMatch.Groups[2].Value.Replace(",", ""), out int kwAmount) &&
                kwAmount >= 100)
            {
                return kwAmount;
            }

            var commaMatches = Regex.Matches(text, @"\b\d{1,3}(,\d{3})+\b");
            int maxAmount = 0;
            foreach (Match m in commaMatches)
            {
                if (int.TryParse(m.Value.Replace(",", ""), out int val) && val > maxAmount && val < 50000000)
                {
                    maxAmount = val;
                }
            }
            return maxAmount;
        }

        private void AutoClassifyCategory(string text)
        {
            if (text.Contains("커피") || text.Contains("카페") || text.Contains("스타벅스") || text.Contains("메가"))
            {
                SelectCategoryByText("카페/간식");
                IconBox.Text = "☕";
            }
            else if (text.Contains("마트") || text.Contains("식당") || text.Contains("베이커리") || text.Contains("김밥"))
            {
                SelectCategoryByText("식비/장보기");
                IconBox.Text = "🍽️";
            }
            else if (text.Contains("버스") || text.Contains("택시") || text.Contains("지하철") || text.Contains("주유"))
            {
                SelectCategoryByText("교통");
                IconBox.Text = "🚌";
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(StoreBox.Text))
            {
                MessageBox.Show("상호명을 입력해 주세요.", "입력 확인");
                return;
            }

            if (!int.TryParse(AmountBox.Text.Replace(",", "").Trim(), out int amount) || amount <= 0)
            {
                MessageBox.Show("0보다 큰 금액을 숫자로 입력해 주세요.", "입력 확인");
                return;
            }

            var selectedItem = CategoryBox.SelectedItem as ComboBoxItem;
            string category = selectedItem?.Content?.ToString() ?? "기타";
            string txTime = string.IsNullOrWhiteSpace(TimeBox.Text) ? DateTime.Now.ToString("HH:mm") : TimeBox.Text.Trim();
            string icon = string.IsNullOrWhiteSpace(IconBox.Text) ? "🧾" : IconBox.Text.Trim();
            string title = StoreBox.Text.Trim();

            try
            {
                using (var conn = new MySqlConnection(_connectionString))
                {
                    conn.Open();
                    if (_editingExpenseId.HasValue)
                    {
                        const string updateSql = @"
                            UPDATE transactions
                            SET title = @title, category = @category, amount = @amount, tx_time = @tx_time, icon = @icon, receipt_path = @receipt_path
                            WHERE id = @id;";

                        using (var cmd = new MySqlCommand(updateSql, conn))
                        {
                            cmd.Parameters.AddWithValue("@title", title);
                            cmd.Parameters.AddWithValue("@category", category);
                            cmd.Parameters.AddWithValue("@amount", amount);
                            cmd.Parameters.AddWithValue("@tx_time", txTime);
                            cmd.Parameters.AddWithValue("@icon", icon);
                            cmd.Parameters.AddWithValue("@receipt_path", _selectedImagePath);
                            cmd.Parameters.AddWithValue("@id", _editingExpenseId.Value);
                            cmd.ExecuteNonQuery();
                        }
                    }
                    else
                    {
                        const string insertSql = @"
                            INSERT INTO transactions
                                (tx_date, title, category, amount, tx_time, is_income, is_future_plan, icon, receipt_path)
                            VALUES
                                (@tx_date, @title, @category, @amount, @tx_time, 0, 0, @icon, @receipt_path);";

                        using (var cmd = new MySqlCommand(insertSql, conn))
                        {
                            cmd.Parameters.AddWithValue("@tx_date", _targetDate.ToString("yyyy-MM-dd"));
                            cmd.Parameters.AddWithValue("@title", title);
                            cmd.Parameters.AddWithValue("@category", category);
                            cmd.Parameters.AddWithValue("@amount", amount);
                            cmd.Parameters.AddWithValue("@tx_time", txTime);
                            cmd.Parameters.AddWithValue("@icon", icon);
                            cmd.Parameters.AddWithValue("@receipt_path", _selectedImagePath);
                            cmd.ExecuteNonQuery();
                        }
                    }
                }

                IsSaved = true;
                if (_isModal) DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"DB 저장 오류:\n{ex.Message}", "저장 오류");
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            IsSaved = false;
            if (_isModal) DialogResult = false;
            Close();
        }
    }
}
