Đo lại ngày 06/12/2026: evaluate-recommendations --k 10 (dữ liệu đã có phần bổ sung cho Web Admin).

Tách theo thời gian tại 26/09/2026: 2,797 check-in lịch sử, 700 check-in kiểm tra. Đánh giá 140 người dùng mẫu; trung bình 3.6 địa điểm mới cần đoán và 4,459 ứng viên trong bán kính 20 km quanh vị trí quen thuộc của người dùng.

| Phương pháp (trọng số S1/S2/S3/S4/S5) | P@5 | P@10 | Recall@10 | HitRate@10 |
|---|---:|---:|---:|---:|
| Công thức AI01 theo đặc tả (0.35/0.25/0.2/0.1/0.1) | 0.033 | 0.024 | 0.058 | 0.207 |
| Chỉ sở thích (S1) | 0.001 | 0.001 | 0.001 | 0.007 |
| Chỉ khoảng cách (S2) | 0.001 | 0.001 | 0.004 | 0.007 |
| Chỉ phổ biến (S4) | 0.059 | 0.037 | 0.091 | 0.271 |
| Ngẫu nhiên | 0.000 | 0.001 | 0.002 | 0.007 |

Dò 216 bộ trọng số trên 70 người dùng, đo trên 70 người dùng còn lại:

| Bộ trọng số (đo trên nửa kiểm tra) | P@5 | P@10 | Recall@10 | HitRate@10 |
|---|---:|---:|---:|---:|
| Mặc định theo đặc tả (0.35/0.25/0.2/0.1/0.1) | 0.023 | 0.016 | 0.034 | 0.143 |
| Tốt nhất khi dò (0/0.25/0/0.5/0) | 0.034 | 0.027 | 0.062 | 0.229 |
