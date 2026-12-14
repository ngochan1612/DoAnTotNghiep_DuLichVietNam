/* Dữ liệu chi tiết TP. Hồ Chí Minh (gồm cả Bình Dương, Bà Rịa – Vũng Tàu cũ). */
[out:json][timeout:600];
area(id:3601973756)->.a;
(
  nwr["amenity"~"^(cafe|restaurant)$"]["name"](area.a);
  nwr["tourism"~"^(hotel|guest_house|hostel|museum|attraction|viewpoint)$"]["name"](area.a);
  nwr["historic"]["name"](area.a);
  nwr["natural"~"^(beach|waterfall|cave_entrance)$"]["name"](area.a);
);
out center tags;
