using MySql.Data.MySqlClient;
using System;
using System.Windows;

namespace wpf_project
{
    public partial class IncomeEditorWindow : Window
    {
        private readonly MySqlBudgetRepository _repo;
        private readonly DateTime _targetDate;

        public bool IsSaved { get; private set; }

        public IncomeEditorWindow(MySqlBudgetRepository repo, DateTime targetDate)
        {
            InitializeComponent();
            _repo = repo;
            _targetDate = targetDate;
            IncomeDateText.Text = $"입금일: {_targetDate:yyyy-MM-dd}";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(IncomeTitleBox.Text) ||
                !int.TryParse(IncomeAmountBox.Text.Replace(",", "").Trim(), out int amount) || amount <= 0)
            {
                MessageBox.Show("항목명과 0보다 큰 금액을 입력해 주세요.", "입력 확인");
                return;
            }

            // [선택조건: 메소드 중복(Overloading)] 월급 전용 오버로드 호출
            _repo.InsertRecord(_targetDate, IncomeTitleBox.Text.Trim(), amount);
            IsSaved = true;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}