using MySql.Data.MySqlClient;
using System;
using System.Windows;

namespace wpf_project
{
    /// <summary>
    /// 미래 날짜 클릭 시 여는 예상 지출 슬라이더 계획 창
    /// - MySQL transactions 테이블에서 해당 날짜의 기존 지출/예정 금액을 조회
    /// - 슬라이더 값과 합산하여 일일 안전 한도 기준 예상 지출 및 초과액 안내
    /// - 확인 시 미래 계획 지출(is_income = 0, is_future_plan = 1)로 MySQL에 저장
    /// </summary>
    public partial class FuturePlanForm : Window
    {
        private readonly string _connectionString;
        private readonly DateTime _targetDate;
        private readonly int _safeDailyLimit;
        private readonly int _existingDaySpent;
        private bool _isModal = false;

        public bool IsPlanSaved { get; private set; }

        public FuturePlanForm(string connectionString, DateTime targetDate, int safeDailyLimit = 18000)
        {
            InitializeComponent();
            _connectionString = connectionString;
            _targetDate = targetDate;
            _safeDailyLimit = safeDailyLimit;

            Title = $"{_targetDate:yyyy년 M월 d일} 미래 지출 계획";
            TargetDateText.Text = $"{_targetDate:yyyy-MM-dd} 예상 지출 시뮬레이션";
            SafeLimitText.Text = $"일일 안전 한도: {_safeDailyLimit:N0}원";

            // 해당 날짜에 이미 저장된 지출/계획 금액 조회
            _existingDaySpent = GetExistingSpentForDate(_targetDate);
            ExistingSpentText.Text = $"기존 등록 금액: {_existingDaySpent:N0}원";

            // 초기 슬라이더 계산 반영
            RecalculateEstimate();
        }

        public new bool? ShowDialog()
        {
            _isModal = true;
            return base.ShowDialog();
        }

        // 선택 날짜의 기존 지출(수입 제외) 합계를 transactions 테이블에서 조회
        private int GetExistingSpentForDate(DateTime date)
        {
            const string sql = @"
                SELECT COALESCE(SUM(amount), 0)
                FROM transactions
                WHERE tx_date = @tx_date AND is_income = 0;";

            try
            {
                using (var conn = new MySqlConnection(_connectionString))
                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@tx_date", date.ToString("yyyy-MM-dd"));
                    conn.Open();

                    object result = cmd.ExecuteScalar();
                    return result != null && result != DBNull.Value ? Convert.ToInt32(result) : 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"기존 지출 금액 조회 중 오류가 발생했습니다.\n{ex.Message}",
                    "DB 조회 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                return 0;
            }
        }

        // 슬라이더 이동 시 실시간 예상 지출 및 한도 초과 여부 계산
        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            RecalculateEstimate();
        }

        private void RecalculateEstimate()
        {
            if (FoodSlider == null || TransportSlider == null || CafeSlider == null || ShoppingSlider == null)
            {
                return;
            }

            int food = (int)FoodSlider.Value;
            int transport = (int)TransportSlider.Value;
            int cafe = (int)CafeSlider.Value;
            int shopping = (int)ShoppingSlider.Value;

            int plannedAddition = food + transport + cafe + shopping;
            int totalExpected = _existingDaySpent + plannedAddition;
            int diffFromLimit = totalExpected - _safeDailyLimit;

            FoodValueText.Text = $"{food:N0}원";
            TransportValueText.Text = $"{transport:N0}원";
            CafeValueText.Text = $"{cafe:N0}원";
            ShoppingValueText.Text = $"{shopping:N0}원";

            TotalExpectedText.Text = $"총 예상 지출: {totalExpected:N0}원";

            if (diffFromLimit > 0)
            {
                ForecastSummaryText.Text =
                    $"{_targetDate:M월 d일}에 안전 한도보다 약 {diffFromLimit:N0}원 초과가 예상됩니다.";
            }
            else
            {
                ForecastSummaryText.Text =
                    $"{_targetDate:M월 d일}에 안전 한도보다 {Math.Abs(diffFromLimit):N0}원 여유가 있습니다.";
            }
        }

        // 계획 저장: 슬라이더 금액이 0보다 큰 항목들을 미래 일정(is_income = 0, is_future_plan = 1)으로 저장
        private void SavePlanButton_Click(object sender, RoutedEventArgs e)
        {
            int food = (int)FoodSlider.Value;
            int transport = (int)TransportSlider.Value;
            int cafe = (int)CafeSlider.Value;
            int shopping = (int)ShoppingSlider.Value;

            if (food <= 0 && transport <= 0 && cafe <= 0 && shopping <= 0)
            {
                MessageBox.Show("저장할 예상 지출 금액을 1원 이상 설정해 주세요.",
                    "입력 확인", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string eventTitle = string.IsNullOrWhiteSpace(PlanTitleBox.Text)
                ? $"{_targetDate:M월 d일} 미래 일정"
                : PlanTitleBox.Text.Trim();

            const string sql = @"
                INSERT INTO transactions
                    (tx_date, title, category, amount, tx_time, is_income, is_future_plan, icon)
                VALUES
                    (@tx_date, @title, @category, @amount, @tx_time, 0, 1, @icon);";

            try
            {
                using (var conn = new MySqlConnection(_connectionString))
                {
                    conn.Open();

                    InsertPlanItem(conn, sql, eventTitle + " (식비)", "식비/장보기", "🍽️", food);
                    InsertPlanItem(conn, sql, eventTitle + " (교통)", "교통", "🚌", transport);
                    InsertPlanItem(conn, sql, eventTitle + " (카페)", "카페/간식", "☕", cafe);
                    InsertPlanItem(conn, sql, eventTitle + " (쇼핑)", "쇼핑", "🛍️", shopping);
                }

                IsPlanSaved = true;
                if (_isModal)
                {
                    DialogResult = true;
                }
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"미래 지출 계획 저장 중 오류가 발생했습니다.\n{ex.Message}",
                    "저장 오류", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // 금액이 0보다 큰 항목만 MySQL에 저장
        private void InsertPlanItem(MySqlConnection conn, string sql, string title,
            string category, string icon, int amount)
        {
            if (amount <= 0) return;

            using (var cmd = new MySqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@tx_date", _targetDate.ToString("yyyy-MM-dd"));
                cmd.Parameters.AddWithValue("@title", title);
                cmd.Parameters.AddWithValue("@category", category);
                cmd.Parameters.AddWithValue("@amount", amount);
                cmd.Parameters.AddWithValue("@tx_time", "예정");
                cmd.Parameters.AddWithValue("@icon", icon);
                cmd.ExecuteNonQuery();
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            IsPlanSaved = false;
            if (_isModal)
            {
                DialogResult = false;
            }
            Close();
        }
    }
}