using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace wpf_project
{
    public class CategoryReportRow
    {
        public string Category { get; set; }
        public int Count { get; set; }
        public int TotalAmount { get; set; }
        public double RatioPercent { get; set; }
        public Brush SliceBrush { get; set; }

        public string CountText => $"{Count}건";
        public string TotalAmountText => $"{TotalAmount:N0}원";
        public string RatioText => $"{RatioPercent:0.0}%";
    }

    public partial class ReportForm : Window
    {
        private readonly string _connectionString;
        private readonly Brush[] _palette =
        {
            new SolidColorBrush(Color.FromRgb(37, 99, 235)),
            new SolidColorBrush(Color.FromRgb(16, 185, 129)),
            new SolidColorBrush(Color.FromRgb(249, 115, 22)),
            new SolidColorBrush(Color.FromRgb(139, 92, 246)),
            new SolidColorBrush(Color.FromRgb(236, 72, 153)),
            new SolidColorBrush(Color.FromRgb(100, 116, 139))
        };

        public ReportForm(string connectionString, DateTime? initialDate = null)
        {
            InitializeComponent();
            _connectionString = connectionString;

            DateTime baseDate = initialDate ?? DateTime.Today;
            for (int y = baseDate.Year - 1; y <= baseDate.Year + 1; y++)
            {
                YearComboBox.Items.Add(y);
            }
            for (int m = 1; m <= 12; m++)
            {
                MonthComboBox.Items.Add(m);
            }

            YearComboBox.SelectedItem = baseDate.Year;
            MonthComboBox.SelectedItem = baseDate.Month;

            LoadReportData();
        }

        private void FilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (YearComboBox.SelectedItem == null || MonthComboBox.SelectedItem == null) return;
            LoadReportData();
        }

        private void LoadReportData()
        {
            int year = Convert.ToInt32(YearComboBox.SelectedItem);
            int month = Convert.ToInt32(MonthComboBox.SelectedItem);

            DateTime startDate = new DateTime(year, month, 1);
            DateTime endDate = startDate.AddMonths(1);

            const string sql = @"
                SELECT category, COUNT(*) AS cnt, COALESCE(SUM(amount), 0) AS total_amt
                FROM transactions
                WHERE tx_date >= @start_date AND tx_date < @end_date AND is_income = 0
                GROUP BY category
                ORDER BY total_amt DESC;";

            var rows = new List<CategoryReportRow>();

            try
            {
                using (var conn = new MySqlConnection(_connectionString))
                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@start_date", startDate.ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@end_date", endDate.ToString("yyyy-MM-dd"));
                    conn.Open();

                    using (var reader = cmd.ExecuteReader())
                    {
                        int idx = 0;
                        while (reader.Read())
                        {
                            rows.Add(new CategoryReportRow
                            {
                                Category = reader["category"]?.ToString() ?? "기타",
                                Count = Convert.ToInt32(reader["cnt"]),
                                TotalAmount = Convert.ToInt32(reader["total_amt"]),
                                SliceBrush = _palette[idx % _palette.Length]
                            });
                            idx++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"리포트 데이터를 불러오는 중 오류가 발생했습니다.\n{ex.Message}",
                    "DB 조회 오류", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            int grandTotal = rows.Sum(r => r.TotalAmount);
            foreach (var r in rows)
            {
                r.RatioPercent = grandTotal > 0 ? (r.TotalAmount * 100.0 / grandTotal) : 0.0;
            }

            MonthlyTotalText.Text = $"총 소비: {grandTotal:N0}원";
            if (rows.Count > 0)
            {
                TopCategoryText.Text = $"최다 지출: {rows[0].Category} ({rows[0].TotalAmount:N0}원, {rows[0].RatioText})";
            }
            else
            {
                TopCategoryText.Text = "선택한 연월에 등록된 소비 내역이 없습니다.";
            }

            CategoryReportGrid.ItemsSource = rows;
            DrawPieChart(rows, grandTotal);
        }

        private void DrawPieChart(List<CategoryReportRow> rows, int grandTotal)
        {
            PieChartCanvas.Children.Clear();
            if (grandTotal <= 0 || rows.Count == 0) return;

            double centerX = PieChartCanvas.Width / 2.0;
            double centerY = PieChartCanvas.Height / 2.0;
            double radius = Math.Min(centerX, centerY) - 6;

            double startAngle = -90.0;

            foreach (var row in rows)
            {
                double sweepAngle = (row.TotalAmount / (double)grandTotal) * 360.0;
                if (sweepAngle <= 0) continue;

                // 360도에 가까운 단일 카테고리일 경우 원 전체를 그림
                if (sweepAngle >= 359.99)
                {
                    var fullCircle = new Ellipse
                    {
                        Width = radius * 2,
                        Height = radius * 2,
                        Fill = row.SliceBrush
                    };
                    Canvas.SetLeft(fullCircle, centerX - radius);
                    Canvas.SetTop(fullCircle, centerY - radius);
                    PieChartCanvas.Children.Add(fullCircle);
                    break;
                }

                double endAngle = startAngle + sweepAngle;
                Point startPoint = PolarToCartesian(centerX, centerY, radius, startAngle);
                Point endPoint = PolarToCartesian(centerX, centerY, radius, endAngle);
                bool isLargeArc = sweepAngle > 180.0;

                var pathFigure = new PathFigure
                {
                    StartPoint = new Point(centerX, centerY),
                    IsClosed = true
                };
                pathFigure.Segments.Add(new LineSegment(startPoint, true));
                pathFigure.Segments.Add(new ArcSegment
                {
                    Point = endPoint,
                    Size = new Size(radius, radius),
                    SweepDirection = SweepDirection.Clockwise,
                    IsLargeArc = isLargeArc
                });

                var pathGeometry = new PathGeometry();
                pathGeometry.Figures.Add(pathFigure);

                var slicePath = new Path
                {
                    Data = pathGeometry,
                    Fill = row.SliceBrush,
                    Stroke = Brushes.White,
                    StrokeThickness = 1.5
                };

                PieChartCanvas.Children.Add(slicePath);
                startAngle = endAngle;
            }
        }

        private static Point PolarToCartesian(double cx, double cy, double r, double angleDeg)
        {
            double rad = angleDeg * Math.PI / 180.0;
            return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}