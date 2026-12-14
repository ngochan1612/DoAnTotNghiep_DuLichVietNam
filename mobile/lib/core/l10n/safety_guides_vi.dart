/// SOS Offline: hướng dẫn xử lý tình huống, dòng trấn an và sơ cứu ban đầu, đóng gói sẵn trong app nên xem được khi mất
/// mạng. Chốt 05/12/2026 (6 bài chung); chốt 12/12/2026: 8 bài (thêm Leo núi / đi rừng, Sơ cứu ban đầu khi chờ cấp cứu),
/// chỉ ghi số 112 vì danh bạ chỉ giữ 112.
/// Nguồn tham chiếu đối chiếu (13/12/2026):
/// - Quy trình gọi khẩn cấp 112: Tổng đài Quốc gia tiếp nhận sự cố, thiên tai, tìm kiếm cứu nạn (112).
/// - Sơ cứu ban đầu (ép cầm máu, bất động chấn thương cột sống, xử trí say nắng): Tài liệu Hướng dẫn sơ cấp cứu
///   cộng đồng của Hội Chữ thập đỏ Việt Nam / Liên đoàn Chữ thập đỏ và Trăng lưỡi liềm đỏ Quốc tế (IFRC).
/// - An toàn giao thông & xử lý sự cố lạc đường/leo núi: Khuyến cáo Cục Cảnh sát PCCC & CNCH (Bộ Công an).
class SafetyGuide {
  const SafetyGuide({
    required this.key,
    required this.title,
    required this.steps,
    this.calmNote,
    this.appTip,
    this.emergencyNumber,
  });

  /// Khóa ổn định (biểu tượng, kiểm thử).
  final String key;
  final String title;
  final List<String> steps;

  /// Dòng trấn an ngắn giúp người dùng bình tĩnh trước khi thao tác.
  final String? calmNote;

  /// Gợi ý sử dụng chức năng phù hợp ngay trong ứng dụng.
  final String? appTip;

  /// Số khẩn cấp gợi ý gọi cho tình huống. Nút "Gọi" chỉ hiện khi số này có trong danh bạ khẩn cấp đã đồng bộ (bảng
  /// Hotlines), không gọi số không có trong danh bạ.
  final String? emergencyNumber;
}

const safetyGuides = <SafetyGuide>[
  SafetyGuide(
    key: 'call',
    title: 'Gọi 112: nói gì cho nhanh',
    calmNote: 'Hít thở sâu 3 nhịp. Tổng đài 112 luôn trực 24/7 và sẽ hướng dẫn bạn từng bước.',
    appTip: 'Mở mục "Vị trí & hỗ trợ quanh tôi" trước khi gọi để đọc sẵn tọa độ GPS.',
    emergencyNumber: '112',
    steps: [
      'Giữ bình tĩnh, nói vị trí trước: địa chỉ, mốc dễ nhận biết, hoặc đọc tọa độ trong mục "Vị trí của tôi".',
      'Nói chuyện gì đang xảy ra, bao nhiêu người cần giúp, có ai bị thương hay mắc kẹt không.',
      'Cho biết số điện thoại để tổng đài gọi lại. Không tự tắt máy khi tổng đài viên chưa cho phép.',
      'Làm theo hướng dẫn của tổng đài viên.',
    ],
  ),
  SafetyGuide(
    key: 'location',
    title: 'Báo vị trí khi không biết địa chỉ',
    calmNote: 'Không nhớ tên đường cũng không sao — GPS vệ tinh vẫn định vị được ngay cả khi mất mạng.',
    appTip: 'Vào "Vị trí & hỗ trợ quanh tôi" → bấm "Lấy GPS" → "Sao chép" hoặc "Gửi SMS vị trí mới".',
    emergencyNumber: '112',
    steps: [
      'Ra chỗ thoáng, mở "Vị trí & hỗ trợ quanh tôi" và bấm "Lấy GPS". GPS vẫn chạy khi không có mạng, chỉ chậm hơn.',
      'Đọc vĩ độ trước, kinh độ sau, đủ các chữ số sau dấu phẩy.',
      'Nói thêm mốc dễ thấy: cột cây số, cây cầu, ngã ba, cây xăng, tên quán gần nhất và hướng bạn đang đi.',
      'Không có mạng: bấm "Gửi SMS vị trí mới" để gửi tọa độ cho người thân bằng tin nhắn.',
    ],
  ),
  SafetyGuide(
    key: 'lost',
    title: 'Bị lạc đường',
    calmNote: 'Đừng hoảng loạn và đừng đi tiếp vô định. Dừng lại ngay là cách an toàn nhất để người khác tìm thấy bạn nhanh hơn.',
    appTip: 'Giữ nút SOS 3 giây để lưu tọa độ (hoặc gửi ngay nếu có mạng), sau đó xem "Sơ đồ quanh bạn".',
    emergencyNumber: '112',
    steps: [
      'Dừng lại, uống một ngụm nước và hít thở đều. Nếu đường rõ ràng và an toàn, chỉ quay về mốc cuối cùng bạn biết chắc.',
      'Ở nơi thoáng, dễ nhìn thấy. Tránh đi tiếp khi trời tối và tuyệt đối không lội qua suối nước chảy xiết.',
      'Gửi vị trí cho người thân qua SOS (hoặc SMS khi mất mạng), rồi bật chế độ tiết kiệm pin.',
      'Khi đã báo được vị trí, ở yên một chỗ sẽ giúp đội cứu hộ hoặc người thân tiếp cận chính xác.',
    ],
  ),
  SafetyGuide(
    key: 'hiking',
    title: 'Leo núi, đi rừng gặp sự cố hoặc mất sóng',
    calmNote: 'Bình tĩnh giữ sức và giữ ấm. Phần lớn sự cố khi leo núi trở nên nguy hiểm do cố di chuyển lúc mệt hoặc trời tối.',
    appTip: 'Trước khi vào rừng: tải sẵn gói hỗ trợ tỉnh và bật "Hẹn giờ an toàn" để ứng dụng tự báo người thân nếu quá giờ về.',
    emergencyNumber: '112',
    steps: [
      'Không tách khỏi nhóm. Nếu đi một mình, ở yên tại điểm thoáng gần đường mòn để dễ bắt GPS và dễ được phát hiện.',
      'Ưu tiên giữ ấm và tránh gió/mưa bằng áo khoác, áo mưa; không nằm trực tiếp xuống nền đất ẩm.',
      'Dùng còi hoặc đèn pin phát tín hiệu theo nhịp 3 lần liên tiếp (tín hiệu cầu cứu quốc tế) khi nghe có người gần đó.',
      'Mở "Vị trí & hỗ trợ quanh tôi" để xem hướng về trạm y tế/công an gần nhất và tiết kiệm pin để gửi SMS khi có vạch sóng.',
    ],
  ),
  SafetyGuide(
    key: 'vehicle',
    title: 'Xe hỏng giữa đường',
    calmNote: 'An toàn tính mạng luôn quan trọng hơn chiếc xe. Hãy đưa người ra khỏi làn đường xe chạy trước tiên.',
    appTip: 'Mở "Vị trí & hỗ trợ quanh tôi" để xem cây xăng gần nhất (hỏi thợ sửa xe) và lấy tọa độ gửi cứu hộ.',
    steps: [
      'Bật đèn cảnh báo, đưa xe sát vào lề, ra khỏi làn xe đang chạy.',
      'Ô tô: đặt biển hoặc vật cảnh báo phía sau xe; mọi người ra khỏi xe, đứng ngoài lề đường hoặc sau hàng rào hộ lan.',
      'Xem cơ sở hỗ trợ gần nhất; cây xăng gần đó thường biết số thợ sửa xe lưu động quanh khu vực.',
      'Ghi lại vị trí (tọa độ, cột cây số) để báo cho người thân hoặc cứu hộ.',
    ],
  ),
  SafetyGuide(
    key: 'first_aid',
    title: 'Sơ cứu ban đầu trong lúc chờ cấp cứu (112)',
    calmNote: 'Giữ giọng nói nhẹ nhàng, trấn an người bị nạn hít thở chậm và không để họ hoảng loạn. Gọi ngay 112 nếu có dấu hiệu nặng.',
    appTip: 'Mở "Vị trí & hỗ trợ quanh tôi" để tìm bệnh viện / trạm y tế gần nhất kèm số điện thoại và hướng đi.',
    emergencyNumber: '112',
    steps: [
      'Chảy máu ngoài: dùng gạc hoặc vải sạch ép chặt trực tiếp lên vết thương; nâng cao vùng bị thương nếu không nghi gãy xương.',
      'Bong gân, trật khớp: dừng di chuyển vùng bị đau, chườm mát (bọc qua vải), băng nhẹ cố định và kê cao chi.',
      'Say nắng, kiệt sức: đưa vào chỗ râm mát, nới lỏng quần áo, lau mát cổ/nách/trán và cho uống từng ngụm nước nhỏ nếu còn tỉnh táo.',
      'Nghi chấn thương đầu, cổ, cột sống hoặc bất tỉnh: KHÔNG tự ý xốc dậy hay di chuyển nạn nhân (trừ khi nơi đó có nguy cơ cháy nổ/sạt lở); gọi ngay 112.',
      'Lưu ý: hướng dẫn này chỉ hỗ trợ ban đầu, không thay thế chẩn đoán hay điều trị của nhân viên y tế.',
    ],
  ),
  SafetyGuide(
    key: 'belongings',
    title: 'Mất ví, giấy tờ hoặc điện thoại',
    calmNote: 'Bình tĩnh xử lý theo thứ tự ưu tiên: khóa thẻ/tài khoản trước, trình báo công an sau.',
    appTip: 'Mở "Vị trí & hỗ trợ quanh tôi" để tìm trụ sở công an xã/phường gần nhất trình báo.',
    steps: [
      'Khóa thẻ ngân hàng ngay trong ứng dụng ngân hàng, hoặc gọi số tổng đài in trên thẻ hay trên trang web chính thức của ngân hàng.',
      'Trình báo mất giấy tờ tại công an xã, phường nơi bị mất (xem cơ sở hỗ trợ gần nhất).',
      'Mất điện thoại: dùng máy khác đăng nhập tài khoản Google hoặc Apple để định vị, khóa máy; liên hệ nhà mạng để khóa SIM.',
      'Cẩn thận với người tự nhận "tìm lại đồ giúp" nhưng đòi chuyển tiền trước.',
    ],
  ),
  SafetyGuide(
    key: 'battery',
    title: 'Điện thoại sắp hết pin',
    calmNote: 'Chỉ cần còn vài phần trăm pin vẫn đủ để gửi một tin nhắn tọa độ quan trọng cho người thân.',
    appTip: 'Khi đang bật SOS và pin dưới 15%, ứng dụng tự giảm nhịp gửi vị trí còn 5 phút/lần để tiết kiệm pin.',
    steps: [
      'Bật chế độ tiết kiệm pin, giảm độ sáng màn hình tối đa, tắt Bluetooth và các ứng dụng không cần thiết.',
      'Gửi vị trí cho người thân trước khi pin cạn.',
      'Ghi nhanh số điện thoại người thân và tọa độ hiện tại ra giấy phòng khi điện thoại tắt nguồn.',
      'Nếu chưa cần gọi ngay, có thể bật chế độ máy bay để giữ pin rồi bật lại định kỳ khi tới vùng thoáng.',
    ],
  ),
];
