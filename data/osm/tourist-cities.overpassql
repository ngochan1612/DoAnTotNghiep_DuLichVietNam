/* Dữ liệu chi tiết quanh các điểm du lịch lớn ngoài TP.HCM (quán cà phê, nhà hàng, lưu trú, điểm tham quan),
   để chatbot, gợi ý và lịch trình có đủ địa điểm ở các nơi khách hay đến. Mỗi dòng: (bán kính m, vĩ độ, kinh độ).
   Import: dotnet run --project src/TourV.Api -- import-osm tourist-cities (hoặc trang admin "Dữ liệu OSM") */
[out:json][timeout:900];
(
  /* Hà Nội: phố cổ, Hồ Hoàn Kiếm, Văn Miếu, Hồ Tây */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:2500,21.0300,105.8480);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:4000,21.0350,105.8400);
  nwr["historic"]["name"](around:4000,21.0350,105.8400);
  /* Huế: Kinh thành, bờ nam sông Hương */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:3000,16.4650,107.5850);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:6000,16.4550,107.5800);
  nwr["historic"]["name"](around:6000,16.4550,107.5800);
  /* Đà Nẵng: trung tâm, biển Mỹ Khê, Sơn Trà, Ngũ Hành Sơn */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:4000,16.0600,108.2300);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:9000,16.0500,108.2500);
  nwr["historic"]["name"](around:9000,16.0500,108.2500);
  /* Hội An: phố cổ, An Bàng */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:2500,15.8790,108.3300);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:5000,15.8850,108.3400);
  nwr["historic"]["name"](around:5000,15.8850,108.3400);
  /* Nha Trang */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:3500,12.2450,109.1930);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:6000,12.2450,109.1950);
  nwr["historic"]["name"](around:6000,12.2450,109.1950);
  /* Đà Lạt */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:3500,11.9420,108.4400);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:7000,11.9420,108.4400);
  nwr["historic"]["name"](around:7000,11.9420,108.4400);
  /* Mũi Né – Phan Thiết */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:5000,10.9450,108.2500);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:9000,10.9500,108.2600);
  /* Sa Pa */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:2500,22.3360,103.8420);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:8000,22.3360,103.8420);
  /* Hạ Long: Bãi Cháy, Hòn Gai */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:4000,20.9550,107.0600);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:7000,20.9550,107.0600);
  /* Ninh Bình: Tràng An, Tam Cốc, Hoa Lư */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:6000,20.2350,105.9200);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:9000,20.2350,105.9200);
  nwr["historic"]["name"](around:9000,20.2350,105.9200);
  /* Phú Quốc: Dương Đông, Bãi Trường */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:6000,10.2000,103.9700);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:12000,10.1800,103.9800);
  /* Cần Thơ: bến Ninh Kiều, chợ nổi Cái Răng */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:3000,10.0340,105.7870);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:6000,10.0250,105.7800);
  /* Quy Nhơn */
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](around:3500,13.7700,109.2280);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](around:7000,13.7650,109.2300);
);
out center tags;
