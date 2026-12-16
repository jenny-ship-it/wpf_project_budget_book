-- 1. 데이터베이스 생성 및 선택
CREATE DATABASE IF NOT EXISTS budget_db
    DEFAULT CHARACTER SET utf8mb4
    DEFAULT COLLATE utf8mb4_general_ci;

USE budget_db;

-- 2. 거래(월급/지출/미래예정) 테이블 생성 (이미 있으면 유지)
CREATE TABLE IF NOT EXISTS transactions (
    id INT AUTO_INCREMENT PRIMARY KEY,
    tx_date DATE NOT NULL,
    title VARCHAR(100) NOT NULL,
    category VARCHAR(40) NOT NULL,
    amount INT NOT NULL,
    tx_time VARCHAR(20) NOT NULL,
    is_income TINYINT(1) NOT NULL DEFAULT 0,       -- 1: 월급/수입, 0: 지출
    is_future_plan TINYINT(1) NOT NULL DEFAULT 0,  -- 1: 미래 계획 지출, 0: 확정 내역
    icon VARCHAR(16) NOT NULL DEFAULT '💳',
    receipt_path VARCHAR(255) NULL
);

-- 3. 기존 테이블에 is_future_plan 컬럼이 없는 경우 안전하게 추가
SET @col_exists := (
    SELECT COUNT(*)
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_NAME = 'transactions'
      AND COLUMN_NAME = 'is_future_plan'
);

SET @alter_sql := IF(
    @col_exists = 0,
    'ALTER TABLE transactions ADD COLUMN is_future_plan TINYINT(1) NOT NULL DEFAULT 0 AFTER is_income;',
    'SELECT ''is_future_plan column already exists'' AS info_msg;'
);

PREPARE stmt FROM @alter_sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;

-- 4. 현재 월 기준 샘플 월급 및 지출 데이터 입력 (확정 지출 + 미래 예상 지출 총 12건)
INSERT INTO transactions (tx_date, title, category, amount, tx_time, is_income, is_future_plan, icon)
VALUES
    -- 월급/수입 (1건)
    (DATE_FORMAT(CURDATE(), '%Y-%m-01'), '정기 월급', '월급/수입', 1500000, '09:00', 1, 0, '💰'),

    -- 확정 지출 내역 (8건)
    (DATE_FORMAT(CURDATE(), '%Y-%m-02'), '편의점 간편식', '식비/장보기', 6400, '08:10', 0, 0, '🍱'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-03'), '마트 장보기', '식비/장보기', 42000, '18:20', 0, 0, '🛒'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-05'), '교통카드 충전', '교통', 35000, '08:15', 0, 0, '🚌'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-06'), '아침 베이커리 & 커피', '카페/간식', 8500, '08:30', 0, 0, '🥐'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-07'), '점심 분식 식사', '식비/장보기', 9500, '12:15', 0, 0, '🍜'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-08'), '필기구 및 노트 구매', '쇼핑', 14800, '15:40', 0, 0, '🛍️'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-09'), '오후 라떼 한 잔', '카페/간식', 5200, '16:05', 0, 0, '☕'),
    (DATE_FORMAT(CURDATE(), '%Y-%m-10'), '시내버스 추가 충전', '교통', 20000, '19:10', 0, 0, '🚍'),

    -- 미래 예상 지출 (is_future_plan = 1, 4건)
    (DATE_ADD(CURDATE(), INTERVAL 2 DAY), '주말 약속 저녁 식사', '식비/장보기', 24000, '예정', 0, 1, '🍽️'),
    (DATE_ADD(CURDATE(), INTERVAL 4 DAY), '스터디 카페 이용', '카페/간식', 7000, '예정', 0, 1, '☕'),
    (DATE_ADD(CURDATE(), INTERVAL 6 DAY), '겨울 니트 쇼핑', '쇼핑', 39000, '예정', 0, 1, '🧥'),
    (DATE_ADD(CURDATE(), INTERVAL 9 DAY), '월말 교통비 정산', '교통', 25000, '예정', 0, 1, '🚌');

-- 5. 생성 및 입력 결과 확인
SELECT id, tx_date, title, category, amount, tx_time, is_income, is_future_plan, icon
FROM transactions
ORDER BY tx_date ASC, id ASC;