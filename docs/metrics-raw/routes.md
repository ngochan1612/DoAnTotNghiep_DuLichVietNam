Đo lại ngày 06/12/2026: evaluate-routes --runs 100 (chạy song song với dotnet test nên thời gian chạy cao hơn).

100 lịch trình ngẫu nhiên cho mỗi cỡ, các điểm cách nhau ≤ 10 km ở TP.HCM, lưu lại 60 phút mỗi điểm, bắt đầu 08:00, có giờ mở cửa thật (OSM).

| Số điểm | Thuật toán | Km ban đầu (TB) | Km sau tối ưu (TB) | Tiết kiệm TB | Tiết kiệm trung vị | Thời gian TB | Thời gian max | Có cảnh báo giờ mở cửa |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 4 | brute-force | 17.2 | 12.8 | 23.6 % | 24.9 % | 0.3 ms | 10.8 ms | 1 % |
| 6 | brute-force | 33.0 | 19.2 | 40.5 % | 41.9 % | 1.3 ms | 24.4 ms | 0 % |
| 8 | brute-force | 44.4 | 22.8 | 47.3 % | 47.1 % | 66.4 ms | 321.2 ms | 1 % |
| 10 | nearest-neighbour+2-opt | 57.8 | 27.6 | 50.8 % | 50.5 % | 0.3 ms | 1.6 ms | 2 % |
| 12 | nearest-neighbour+2-opt | 69.5 | 30.2 | 55.7 % | 56.2 % | 0.4 ms | 1.3 ms | 1 % |
| 15 | nearest-neighbour+2-opt | 86.9 | 37.2 | 56.2 % | 56.8 % | 0.8 ms | 4.4 ms | 4 % |
