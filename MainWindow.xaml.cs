using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace wpf_project
{
    public partial class MainWindow : Window
    {
        // 본인 MySQL 환경에 맞게 비밀번호만 수정해 주세요.
        private const string ConnectionString =
            "Server=localhost;Port=3306;Database=budget_db;Uid=root;Pwd=4179;Charset=utf8mb4;";

        private readonly MySqlBudgetRepository _repo;
        private readonly DailyLedgerBook _ledger = new DailyLedgerBook();
        private List<FinancialRecordBase> _currentMonthRecords = new List<FinancialRecordBase>();
        private BudgetSummary _currentSummary = new BudgetSummary();

        private DateTime _viewingMonth; // 현재 캘린더가 보고 있는 연·월 (실시간 오늘 기준 시작)
        private DateTime _selectedDate; // 현재 선택된 정확한 날짜

        public MainWindow()
        {
            InitializeComponent();

            // 1. 실시간 현재 날짜로 초기화 (6월 고정 해제)
            DateTime today = DateTime.Today;
            _viewingMonth = new DateTime(today.Year, today.Month, 1);
            _selectedDate = today;

            HeaderTodayText.Text = today.ToString("yyyy년 M월 d일 dddd", new CultureInfo("ko-KR"));

            // 2. Repository 초기화 및 델리게이트 이벤트 구독
            _repo = new MySqlBudgetRepository(ConnectionString);
            _repo.OnLedgerUpdated += (msg) =>
            {
                Title = $"오늘의 여유 - {msg}";
            };

            LoadMonthFromDatabase();
        }

        // MySQL에서 해당 월 데이터를 읽어 캘린더·월급·안전소비한도·상세목록을 전부 실시간 갱신
        private void LoadMonthFromDatabase()
        {
            try
            {
                _currentMonthRecords = _repo.GetMonthlyRecords(_viewingMonth.Year, _viewingMonth.Month);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "DB 연결 확인", MessageBoxButton.OK, MessageBoxImage.Warning);
                _currentMonthRecords = new List<FinancialRecordBase>();
            }

            _ledger.Clear();
            foreach (var rec in _currentMonthRecords)
            {
                _ledger[rec.Date.Day].Add(rec);
            }

            RecalculateBudgetAndHero();
            BuildCalendarGrid();
            RefreshSelectedDatePanel();
        }

        // 월급 및 지출을 합산하여 오늘 안전 소비 한도와 예산 사용률 게이지를 실시간 계산
        private void RecalculateBudgetAndHero()
        {
            int totalIncome = _repo.FilterRecords<IncomeRecord>(_currentMonthRecords, _ => true)
                                   .Sum(x => x.Amount);

            var expenses = _repo.FilterRecords<ExpenseRecord>(_currentMonthRecords, _ => true);
            int confirmedSpent = expenses.Where(x => !x.IsFuturePlan).Sum(x => x.Amount);
            int plannedSpent = expenses.Where(x => x.IsFuturePlan).Sum(x => x.Amount);

            DateTime today = DateTime.Today;
            int daysInMonth = DateTime.DaysInMonth(_viewingMonth.Year, _viewingMonth.Month);
            int remainingDays = (_viewingMonth.Year == today.Year && _viewingMonth.Month == today.Month)
                ? Math.Max(1, daysInMonth - today.Day + 1)
                : daysInMonth;

            _currentSummary = new BudgetSummary
            {
                TotalIncome = totalIncome,
                TotalSpent = confirmedSpent + plannedSpent,
                PlannedSpent = plannedSpent,
                RemainingDays = remainingDays
            };

            // 상단 히어로 배너 & 좌측 월급 카드 UI 실시간 반영
            HeroMonthBadgeText.Text = $"{_viewingMonth:yyyy년 M월} REALTIME BUDGET";
            SidebarIncomeText.Text = $"{_currentSummary.TotalIncome:N0}원";
            SidebarUsableText.Text = $"가용 예산(70%): {_currentSummary.UsableMonthlyBudget:N0}원";

            HeroSafeLimitText.Text = $"{_currentSummary.SafeDailyLimit:N0}원";
            HeroUsedPercentText.Text = $"{_currentSummary.UsedPercent:0.0}% 사용";
            HeroBudgetProgress.Value = _currentSummary.UsedPercent;
            HeroSpentSummaryText.Text = $"총 지출(예정포함): {_currentSummary.TotalSpent:N0}원";
            HeroRemainingBudgetText.Text = $"남은 가용예산: {_currentSummary.RemainingBudget:N0}원";

            HeroGuideText.Text = totalIncome > 0
                ? $"월급 {totalIncome:N0}원 기준, 남은 {remainingDays}일 동안 하루 {_currentSummary.SafeDailyLimit:N0}원 이내로 쓰면 목표 저축률을 지킬 수 있어요."
                : "상단 '+ 월급 입력' 버튼으로 이번 달 월급을 등록하면 안전 소비 한도가 자동 계산돼요.";
        }

        // 42칸(6주 x 7일) 실시간 월 캘린더 생성
        private void BuildCalendarGrid()
        {
            CalendarGrid.Children.Clear();
            CalendarHeaderYmText.Text = $"{_viewingMonth:yyyy. MM}";
            CalendarTitleText.Text = $"{_viewingMonth.Month}월 소비 · 수입 캘린더";

            int year = _viewingMonth.Year;
            int month = _viewingMonth.Month;
            int daysInMonth = DateTime.DaysInMonth(year, month);
            int startDayOfWeek = (int)_viewingMonth.DayOfWeek; // 일요일=0 ~ 토요일=6

            DateTime prevMonth = _viewingMonth.AddMonths(-1);
            int daysInPrev = DateTime.DaysInMonth(prevMonth.Year, prevMonth.Month);
            int nextDay = 1;

            for (int i = 0; i < 42; i++)
            {
                int dayNum;
                bool isCurrentMonth;

                if (i < startDayOfWeek)
                {
                    dayNum = daysInPrev - (startDayOfWeek - 1 - i);
                    isCurrentMonth = false;
                }
                else if (i < startDayOfWeek + daysInMonth)
                {
                    dayNum = i - startDayOfWeek + 1;
                    isCurrentMonth = true;
                }
                else
                {
                    dayNum = nextDay++;
                    isCurrentMonth = false;
                }

                string cellText = $"{dayNum}";
                bool isSelected = isCurrentMonth &&
                                  _selectedDate.Year == year &&
                                  _selectedDate.Month == month &&
                                  _selectedDate.Day == dayNum;
                bool isToday = isCurrentMonth &&
                               DateTime.Today.Year == year &&
                               DateTime.Today.Month == month &&
                               DateTime.Today.Day == dayNum;

                if (isCurrentMonth)
                {
                    var items = _ledger[dayNum];
                    int dayIncome = items.OfType<IncomeRecord>().Sum(x => x.Amount);
                    int dayExpense = items.OfType<ExpenseRecord>().Sum(x => x.Amount);

                    if (dayIncome > 0)
                        cellText += $"\n+{dayIncome / 10000.0:0.#}만";
                    if (dayExpense > 0)
                        cellText += $"\n-{dayExpense / 10000.0:0.#}만";
                }

                var btn = new Button
                {
                    Content = cellText,
                    Tag = isCurrentMonth ? (DateTime?)new DateTime(year, month, dayNum) : null,
                    Margin = new Thickness(2.5),
                    Padding = new Thickness(3, 5, 3, 5),
                    FontSize = 11,
                    IsEnabled = isCurrentMonth,
                    Background = isSelected
                        ? new SolidColorBrush(Color.FromRgb(37, 99, 235))
                        : (isToday ? new SolidColorBrush(Color.FromRgb(239, 246, 255)) : Brushes.White),
                    Foreground = isSelected ? Brushes.White : Brushes.Black,
                    BorderBrush = isToday
                        ? new SolidColorBrush(Color.FromRgb(37, 99, 235))
                        : new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                    BorderThickness = new Thickness(isToday ? 1.8 : 1)
                };
                btn.Click += CalendarDay_Click;
                CalendarGrid.Children.Add(btn);
            }
        }

        private void CalendarDay_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is DateTime clickedDate)
            {
                _selectedDate = clickedDate;
                BuildCalendarGrid();
                RefreshSelectedDatePanel();

                // 오늘보다 미래 날짜를 누르면 미래 지출 계획 창 오픈
                if (clickedDate.Date > DateTime.Today)
                {
                    OpenFuturePlanWindow(clickedDate);
                }
            }
        }

        // 우측 상세 패널 갱신 (검색어 필터 반영)
        private void RefreshSelectedDatePanel()
        {
            var items = _ledger[_selectedDate.Day].ToList();
            string keyword = SearchKeywordBox?.Text?.Trim() ?? "";

            if (!string.IsNullOrEmpty(keyword))
            {
                items = items.Where(x =>
                    x.Title.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    x.Category.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            }

            DetailTransactionList.ItemsSource = items;
            DetailDateText.Text = _selectedDate.ToString("M월 d일 dddd", new CultureInfo("ko-KR"));
            DetailBadgeText.Text = $"{items.Count}건";

            int daySpent = items.OfType<ExpenseRecord>().Sum(x => x.Amount);
            int limit = _currentSummary.SafeDailyLimit;

            DetailSpentText.Text = $"{daySpent:N0}원";
            DetailLimitText.Text = daySpent > limit
                ? $"일일 안전 한도({limit:N0}원) 초과!"
                : $"안전 한도까지 {Math.Max(0, limit - daySpent):N0}원 여유";
            DetailLimitText.Foreground = daySpent > limit ? Brushes.Crimson : Brushes.SeaGreen;
        }

        // --- 창 2: 지출 및 영수증 OCR 등록/수정 창 열기 ---
        private void OpenExpenseWindow_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ExpenseEditorForm(ConnectionString, _selectedDate, null) { Owner = this };
            if (dlg.ShowDialog() == true && dlg.IsSaved)
            {
                LoadMonthFromDatabase();
            }
        }

        // --- 창 3: 월급 / 수입 등록 창 열기 ---
        private void OpenIncomeWindow_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new IncomeEditorWindow(_repo, _selectedDate) { Owner = this };
            if (dlg.ShowDialog() == true && dlg.IsSaved)
            {
                LoadMonthFromDatabase();
            }
        }

        // --- 창 4: 미래 일정 예상 지출 계획 창 열기 ---
        private void OpenFuturePlanWindow_Click(object sender, RoutedEventArgs e) =>
            OpenFuturePlanWindow(_selectedDate > DateTime.Today ? _selectedDate : DateTime.Today.AddDays(1));

        private void OpenFuturePlanWindow(DateTime targetDate)
        {
            int limit = _currentSummary.SafeDailyLimit > 0 ? _currentSummary.SafeDailyLimit : 18000;
            var dlg = new FuturePlanForm(ConnectionString, targetDate, limit) { Owner = this };
            if (dlg.ShowDialog() == true && dlg.IsPlanSaved)
            {
                LoadMonthFromDatabase();
            }
        }

        // --- 창 5: 원형 그래프 소비 리포트 창 열기 ---
        private void OpenReportWindow_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ReportForm(ConnectionString, _viewingMonth) { Owner = this };
            dlg.ShowDialog();
        }

        // --- 메뉴: 수정 / 삭제 / 정렬 / 검색 / 월 이동 ---
        private void EditSelectedRecord_Click(object sender, RoutedEventArgs e)
        {
            if (DetailTransactionList.SelectedItem is FinancialRecordBase selected)
            {
                var dlg = new ExpenseEditorForm(ConnectionString, selected.Date, selected.Id) { Owner = this };
                if (dlg.ShowDialog() == true && dlg.IsSaved)
                {
                    LoadMonthFromDatabase();
                }
            }
            else
            {
                MessageBox.Show("수정할 내역을 오른쪽 목록에서 먼저 선택해 주세요.", "안내");
            }
        }

        private void DeleteSelectedRecord_Click(object sender, RoutedEventArgs e)
        {
            if (DetailTransactionList.SelectedItem is FinancialRecordBase selected)
            {
                if (MessageBox.Show($"'{selected.Title}' 내역을 삭제할까요?", "삭제 확인",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _repo.DeleteRecord(selected.Id);
                    LoadMonthFromDatabase();
                }
            }
            else
            {
                MessageBox.Show("삭제할 내역을 오른쪽 목록에서 먼저 선택해 주세요.", "안내");
            }
        }

        private void SortAmountDesc_Click(object sender, RoutedEventArgs e)
        {
            DetailTransactionList.ItemsSource = _ledger[_selectedDate.Day]
                .OrderByDescending(x => x.Amount).ToList();
        }

        private void SortAmountAsc_Click(object sender, RoutedEventArgs e)
        {
            DetailTransactionList.ItemsSource = _ledger[_selectedDate.Day]
                .OrderBy(x => x.Amount).ToList();
        }

        private void SortTime_Click(object sender, RoutedEventArgs e) => RefreshSelectedDatePanel();

        private void SearchButton_Click(object sender, RoutedEventArgs e) => RefreshSelectedDatePanel();
        private void SearchKeywordBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshSelectedDatePanel();
        private void FocusSearchBox_Click(object sender, RoutedEventArgs e) => SearchKeywordBox.Focus();

        private void PrevMonth_Click(object sender, RoutedEventArgs e)
        {
            _viewingMonth = _viewingMonth.AddMonths(-1);
            _selectedDate = new DateTime(_viewingMonth.Year, _viewingMonth.Month, 1);
            LoadMonthFromDatabase();
        }

        private void NextMonth_Click(object sender, RoutedEventArgs e)
        {
            _viewingMonth = _viewingMonth.AddMonths(1);
            _selectedDate = new DateTime(_viewingMonth.Year, _viewingMonth.Month, 1);
            LoadMonthFromDatabase();
        }

        private void JumpToday_Click(object sender, RoutedEventArgs e)
        {
            DateTime today = DateTime.Today;
            _viewingMonth = new DateTime(today.Year, today.Month, 1);
            _selectedDate = today;
            LoadMonthFromDatabase();
        }

        private void RefreshAll_Click(object sender, RoutedEventArgs e) => LoadMonthFromDatabase();
    }
}