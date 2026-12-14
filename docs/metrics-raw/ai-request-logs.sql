-- Tổng hợp AiRequestLogs theo mô hình và loại yêu cầu (AI02 itinerary, AI03 post, CB01 chat) cho chương đánh giá.
-- Chạy:  sqlcmd -S .\SQLEXPRESS -d TourV -E -C -f 65001 -W -s "|" -i docs\metrics-raw\ai-request-logs.sql
-- Chỉ lấy các lần gọi từ một thời điểm (vd sau khi nạp key Gemini): sửa @From (giờ Việt Nam). NULL = lấy hết.
SET NOCOUNT ON;
DECLARE @From datetime2 = NULL; -- vd '2026-12-06 07:20'
DECLARE @FromUtc datetime2 = DATEADD(hour, -7, @From);

WITH l AS (
    SELECT COALESCE(NULLIF(Model, ''), N'(không có phản hồi)') AS Model, Kind, Success, JsonValidFirstTry, Attempts,
           LatencyMs, ItemsReturned, ItemsRemoved
    FROM AiRequestLogs
    WHERE @FromUtc IS NULL OR CreatedAt >= @FromUtc
),
p AS (
    SELECT DISTINCT Model, Kind,
           PERCENTILE_CONT(0.5)  WITHIN GROUP (ORDER BY LatencyMs) OVER (PARTITION BY Model, Kind) AS MedianMs,
           PERCENTILE_CONT(0.95) WITHIN GROUP (ORDER BY LatencyMs) OVER (PARTITION BY Model, Kind) AS P95Ms
    FROM l
)
SELECT l.Model, l.Kind,
       COUNT(*)                                                          AS Requests,
       CAST(100.0 * SUM(CAST(l.Success AS int)) / COUNT(*) AS decimal(5,1))           AS SuccessPct,
       CAST(100.0 * SUM(CAST(l.JsonValidFirstTry AS int)) / COUNT(*) AS decimal(5,1)) AS JsonFirstTryPct,
       CAST(AVG(1.0 * l.Attempts) AS decimal(4,2))                       AS AvgAttempts,
       AVG(l.LatencyMs)                                                  AS AvgMs,
       CAST(MAX(p.MedianMs) AS int)                                      AS MedianMs,
       CAST(MAX(p.P95Ms) AS int)                                         AS P95Ms,
       SUM(l.ItemsReturned)                                              AS ItemsReturned,
       SUM(l.ItemsRemoved)                                               AS ItemsRemoved,
       CAST(100.0 * SUM(l.ItemsRemoved) / NULLIF(SUM(l.ItemsReturned), 0) AS decimal(5,1)) AS RemovedPct
FROM l JOIN p ON p.Model = l.Model AND p.Kind = l.Kind
GROUP BY l.Model, l.Kind
ORDER BY l.Model, l.Kind;
