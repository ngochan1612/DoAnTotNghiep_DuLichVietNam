# Kiểm thử TourV sau khi clone

| Luồng | Thao tác và kết quả cần quan sát | Bằng chứng hiện có |
|---|---|---|
| Tài khoản | Đăng nhập bằng guest, sửa hồ sơ, đăng xuất và đổi sang han. Đăng ký/OTP dùng bộ nhận email thử trong integration test. | API đã thử; OAuth thật chưa nghiệm thu |
| Khám phá | Tìm Đà Lạt có dấu và không dấu, lọc tỉnh, chuyển danh sách/bản đồ, từ chối GPS rồi chọn vùng thủ công | API và một số màn hình emulator; chưa đủ mọi thiết bị |
| Sổ tay, lịch trình, giá | Mở gợi ý và sáu phần đóng góp; tạo lịch ba ngày, đổi số người và phòng, đối chiếu tổng nhóm với bình quân. Thiếu giá phải có nhãn. | Unit và integration |
| Thời tiết và mùa | Mở chi tiết và lịch mùa; phân biệt dữ liệu thiếu, dự báo và mùa qua năm. Host dùng weather fake. | API; nhà cung cấp thật trên điện thoại chưa thử |
| Mạng xã hội | Gắn địa điểm, chọn ảnh/video thử, đăng và đọc từ tài khoản khác; thử quyền riêng tư, bình luận, lưu và báo cáo | API và widget; phát/tua/âm thanh đầu cuối còn mở |
| AI | Soạn bản nháp tổng hợp, mở xem trước Gemini, hủy rồi mở lại. Khi AI lỗi phải giữ nháp và đăng thủ công được. Trợ lý chỉ dẫn thẻ địa điểm hợp lệ. | API và widget với LLM thử; Gemini thật đầu cuối chưa nghiệm thu |
| Đà Lạt | Hân mở nhóm, Trúc xem lịch trình, Hà xem checklist chuẩn bị nước, Quí kiểm tra thảo luận và bình chọn 3–1. Tổng bốn phần tiền cọc bằng 480.001 đồng. Guest không xem được nội dung nhóm. | Bốn phiên đăng nhập API; dữ liệu được giữ sau test |
| An toàn | Mở danh bạ; thử chọn tỉnh và mất mạng. Chỉ trình bày SOS qua kịch bản tích hợp với push giả lập. Không bấm gọi điện hoặc gửi SMS thật. | Integration với SQL riêng; chưa nghiệm thu thực địa |
| Quản trị | Đăng nhập admin trên cổng 5087; thử dashboard, tìm kiếm, duyệt/từ chối báo giá, đọc lại từ ứng dụng. Tài khoản thường phải bị từ chối. Chỉ thao tác trên dữ liệu thử. | Đã kiểm tra trang đăng nhập trên Edge và luồng MVC/API; chưa nghiệm thu từng menu sau đăng nhập |

Bản vòng 8: 216 Flutter test đạt; cold start trên Pixel_7 trả OK ba lần trong 6,85–7,78 giây, đọc được màn hình đăng nhập ở hai lần đầu. Máy thật chưa kiểm thử. Mốc 635 unit và 88 integration là của vòng trước thay đổi bàn giao portable. Không coi các số này là nghiệm thu mọi nút hay mọi bản Android.

Từ gốc repository: dotnet test backend/tests/TourV.UnitTests. Chạy tools/New-DaLatDemo.ps1 -FullSuite nếu muốn tạo thêm database riêng để kiểm thử tích hợp; bộ này có thêm tài khoản fixture nên chỉ dùng cục bộ. Tại mobile chạy flutter test. Chỉ chia sẻ kết quả tổng hợp đã loại bỏ bí mật.
