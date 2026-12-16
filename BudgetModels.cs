using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace wpf_project
{
    // [선택조건: 인터페이스] 금액 포맷팅 및 요약 출력 규약 정의
    public interface IBudgetExportable
    {
        string GetFormattedSummary();
    }

    // [필수조건: 상속(기반 클래스) & 프로퍼티] + [선택조건: 추상 클래스]
    public abstract class FinancialRecordBase : IBudgetExportable
    {
        public int Id { get; set; }
        public DateTime Date { get; set; }
        public string Title { get; set; } = "";
        public string Category { get; set; } = "기타";
        public int Amount { get; set; }
        public string Time { get; set; } = "00:00";
        public string Icon { get; set; } = "💳";
        public string ReceiptPath { get; set; } = "";

        // 파생 클래스에서 반드시 재정의해야 하는 부호 포함 금액 문자열
        public abstract string SignedAmountText { get; }
        public abstract bool IsIncome { get; }

        public string MetaText => $"{Category} · {Time}";

        // [선택조건: 다형성 - 메소드 재정의(virtual/override)]
        public virtual string GetFormattedSummary()
        {
            return $"[{Date:MM/dd}] {Title} ({Category}) : {SignedAmountText}";
        }
    }

    // [필수조건: 상속(파생 클래스 1) & 클래스] 지출 내역 클래스
    public class ExpenseRecord : FinancialRecordBase
    {
        public bool IsFuturePlan { get; set; }

        public override bool IsIncome => false;
        public override string SignedAmountText => $"-{Amount:N0}원";

        // [선택조건: 다형성 - 메소드 재정의(override)]
        public override string GetFormattedSummary()
        {
            string tag = IsFuturePlan ? "[예정지출]" : "[지출]";
            return $"{tag} {base.GetFormattedSummary()}";
        }
    }

    // [필수조건: 상속(파생 클래스 2) & 클래스] 월급/수입 내역 클래스
    public class IncomeRecord : FinancialRecordBase
    {
        public override bool IsIncome => true;
        public override string SignedAmountText => $"+{Amount:N0}원";

        // [선택조건: 다형성 - 메소드 재정의(override)]
        public override string GetFormattedSummary()
        {
            return $"[월급/수입] {base.GetFormattedSummary()}";
        }
    }

    // [필수조건: 클래스 3] 월간 예산 및 실시간 안전 소비 한도 계산 클래스
    public class BudgetSummary
    {
        public int TotalIncome { get; set; }                  // 이번 달 총 월급/수입
        public int TotalSpent { get; set; }                   // 이번 달 총 지출(확정 + 예정)
        public int PlannedSpent { get; set; }                 // 이번 달 미래 예정 지출
        public int RemainingDays { get; set; }                // 오늘 포함 이번 달 남은 일수
        public double TargetSavingsRate { get; set; } = 0.30; // 목표 저축률 30%

        // 월급에서 목표 저축(30%)을 제외한 가용 예산
        public int UsableMonthlyBudget => (int)(TotalIncome * (1.0 - TargetSavingsRate));

        // 가용 예산에서 이미 쓴 지출을 뺀 남은 예산
        public int RemainingBudget => Math.Max(0, UsableMonthlyBudget - TotalSpent);

        // 오늘 안전 소비 한도 = 남은 가용 예산 / 이번 달 남은 일수
        public int SafeDailyLimit => RemainingDays > 0 ? Math.Max(5000, RemainingBudget / RemainingDays) : 0;

        // 이번 달 예산 사용률(%)
        public double UsedPercent => UsableMonthlyBudget > 0
            ? Math.Min(100.0, (TotalSpent * 100.0) / UsableMonthlyBudget)
            : 0.0;

        // [선택조건: 연산자 중복(+)] 두 월간 요약 데이터를 합산할 때 사용
        public static BudgetSummary operator +(BudgetSummary a, BudgetSummary b)
        {
            return new BudgetSummary
            {
                TotalIncome = a.TotalIncome + b.TotalIncome,
                TotalSpent = a.TotalSpent + b.TotalSpent,
                PlannedSpent = a.PlannedSpent + b.PlannedSpent,
                RemainingDays = Math.Max(a.RemainingDays, b.RemainingDays)
            };
        }
    }

    // [필수조건: 클래스 4] 날짜별 내역을 관리하는 컬렉션 래퍼 (인덱서 & 제네릭 활용)
    public class DailyLedgerBook
    {
        // [선택조건: 제네릭(Dictionary<int, ObservableCollection<FinancialRecordBase>>)]
        private readonly Dictionary<int, ObservableCollection<FinancialRecordBase>> _recordsByDay =
            new Dictionary<int, ObservableCollection<FinancialRecordBase>>();

        // [선택조건: 인덱서(Indexer)] ledger[15] 형태로 특정 일자의 내역 컬렉션에 직접 접근
        public ObservableCollection<FinancialRecordBase> this[int day]
        {
            get
            {
                if (!_recordsByDay.ContainsKey(day))
                {
                    _recordsByDay[day] = new ObservableCollection<FinancialRecordBase>();
                }
                return _recordsByDay[day];
            }
            set => _recordsByDay[day] = value;
        }

        public void Clear() => _recordsByDay.Clear();
    }

    // [선택조건: 델리게이트] DB 데이터 변경 시 UI 실시간 동기화 알림용 델리게이트
    public delegate void LedgerUpdatedHandler(string actionMessage);

    // [필수조건: 데이터베이스 처리 & 클래스 5] MySQL CRUD 담당 클래스
    public class MySqlBudgetRepository
    {
        private readonly string _connectionString;

        public event LedgerUpdatedHandler OnLedgerUpdated;

        public MySqlBudgetRepository(string connectionString)
        {
            _connectionString = connectionString;
        }

        // [선택조건: 제네릭 메소드] 조건에 맞는 레코드를 필터링하여 반환
        public List<T> FilterRecords<T>(IEnumerable<FinancialRecordBase> source, Func<T, bool> predicate)
            where T : FinancialRecordBase
        {
            return source.OfType<T>().Where(predicate).ToList();
        }

        // 월별 전체 수입/지출 내역 조회
        public List<FinancialRecordBase> GetMonthlyRecords(int year, int month)
        {
            var list = new List<FinancialRecordBase>();
            DateTime start = new DateTime(year, month, 1);
            DateTime end = start.AddMonths(1);

            const string sql = @"
                SELECT id, tx_date, title, category, amount, tx_time, is_income, is_future_plan, icon, receipt_path
                FROM transactions
                WHERE tx_date >= @start AND tx_date < @end
                ORDER BY tx_date ASC, id ASC;";

            // [선택조건: 예외처리(try-catch)]
            try
            {
                using (var conn = new MySqlConnection(_connectionString))
                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@start", start.ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd"));
                    conn.Open();

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            bool isIncome = Convert.ToInt32(r["is_income"]) == 1;
                            string title = r["title"]?.ToString() ?? "";
                            string category = r["category"]?.ToString() ?? "기타";
                            string txTime = r["tx_time"]?.ToString() ?? "00:00";
                            string icon = r["icon"]?.ToString() ?? (isIncome ? "💰" : "💳");

                            if (isIncome)
                            {
                                list.Add(new IncomeRecord
                                {
                                    Id = Convert.ToInt32(r["id"]),
                                    Date = Convert.ToDateTime(r["tx_date"]),
                                    Title = title,
                                    Category = category,
                                    Amount = Convert.ToInt32(r["amount"]),
                                    Time = txTime,
                                    Icon = icon
                                });
                            }
                            else
                            {
                                list.Add(new ExpenseRecord
                                {
                                    Id = Convert.ToInt32(r["id"]),
                                    Date = Convert.ToDateTime(r["tx_date"]),
                                    Title = title,
                                    Category = category,
                                    Amount = Convert.ToInt32(r["amount"]),
                                    Time = txTime,
                                    IsFuturePlan = Convert.ToInt32(r["is_future_plan"]) == 1,
                                    Icon = icon,
                                    ReceiptPath = r["receipt_path"]?.ToString() ?? ""
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"MySQL 월간 데이터 조회 실패: {ex.Message}", ex);
            }

            return list;
        }
        // BudgetSummary 클래스 안에 추가할 수 있는 집계 헬퍼 예시
        public static BudgetSummary FromRecords(IEnumerable<FinancialRecordBase> records, DateTime referenceDate, double savingsRate = 0.30)
        {
            var summary = new BudgetSummary
            {
                TargetSavingsRate = savingsRate,
                RemainingDays = DateTime.DaysInMonth(referenceDate.Year, referenceDate.Month) - referenceDate.Day + 1
            };

            foreach (var rec in records)
            {
                if (rec is IncomeRecord)
                {
                    summary.TotalIncome += rec.Amount;
                }
                else if (rec is ExpenseRecord exp)
                {
                    if (exp.IsFuturePlan)
                    {
                        summary.PlannedSpent += exp.Amount;
                    }
                    summary.TotalSpent += exp.Amount;
                }
            }

            return summary;
        }
        // [선택조건: 다형성 - 메소드 중복(Overloading) 1] 지출/수입 객체로 INSERT
        public void InsertRecord(FinancialRecordBase record)
        {
            const string sql = @"
                INSERT INTO transactions
                    (tx_date, title, category, amount, tx_time, is_income, is_future_plan, icon, receipt_path)
                VALUES
                    (@tx_date, @title, @category, @amount, @tx_time, @is_income, @is_future_plan, @icon, @receipt_path);";

            using (var conn = new MySqlConnection(_connectionString))
            using (var cmd = new MySqlCommand(sql, conn))
            {
                bool isFuture = (record is ExpenseRecord exp) && exp.IsFuturePlan;
                cmd.Parameters.AddWithValue("@tx_date", record.Date.ToString("yyyy-MM-dd"));
                cmd.Parameters.AddWithValue("@title", record.Title);
                cmd.Parameters.AddWithValue("@category", record.Category);
                cmd.Parameters.AddWithValue("@amount", record.Amount);
                cmd.Parameters.AddWithValue("@tx_time", record.Time);
                cmd.Parameters.AddWithValue("@is_income", record.IsIncome ? 1 : 0);
                cmd.Parameters.AddWithValue("@is_future_plan", isFuture ? 1 : 0);
                cmd.Parameters.AddWithValue("@icon", record.Icon);
                cmd.Parameters.AddWithValue("@receipt_path", record.ReceiptPath ?? "");
                conn.Open();
                cmd.ExecuteNonQuery();
            }

            OnLedgerUpdated?.Invoke($"'{record.Title}' 내역이 DB에 등록되었습니다.");
        }

        // [선택조건: 다형성 - 메소드 중복(Overloading) 2] 월급 빠른 등록용 오버로드
        public void InsertRecord(DateTime date, string salaryTitle, int salaryAmount)
        {
            InsertRecord(new IncomeRecord
            {
                Date = date,
                Title = salaryTitle,
                Category = "월급/수입",
                Amount = salaryAmount,
                Time = DateTime.Now.ToString("HH:mm"),
                Icon = "💰"
            });
        }

        // 수정 (UPDATE)
        public void UpdateRecord(int id, string title, string category, int amount, string txTime)
        {
            const string sql = @"
                UPDATE transactions
                SET title = @title, category = @category, amount = @amount, tx_time = @tx_time
                WHERE id = @id;";

            using (var conn = new MySqlConnection(_connectionString))
            using (var cmd = new MySqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@title", title);
                cmd.Parameters.AddWithValue("@category", category);
                cmd.Parameters.AddWithValue("@amount", amount);
                cmd.Parameters.AddWithValue("@tx_time", txTime);
                cmd.Parameters.AddWithValue("@id", id);
                conn.Open();
                cmd.ExecuteNonQuery();
            }

            OnLedgerUpdated?.Invoke("선택한 내역이 수정되었습니다.");
        }

        // 삭제 (DELETE)
        public void DeleteRecord(int id)
        {
            const string sql = "DELETE FROM transactions WHERE id = @id;";
            using (var conn = new MySqlConnection(_connectionString))
            using (var cmd = new MySqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@id", id);
                conn.Open();
                cmd.ExecuteNonQuery();
            }

            OnLedgerUpdated?.Invoke("선택한 내역이 삭제되었습니다.");
        }
    }
}


