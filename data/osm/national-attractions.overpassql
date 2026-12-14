/* Điểm tham quan tiêu biểu toàn quốc. Lệnh import giữ top N mỗi tỉnh theo mức "nổi bật"
   (có Wikipedia/Wikidata/ảnh được ưu tiên), nên truy vấn lấy rộng để tỉnh nào cũng đủ điểm.
   Núi, hồ, đảo, công viên chỉ lấy khi có Wikidata (Fansipan, Hồ Hoàn Kiếm, Cù Lao Chàm...), để không lấy hồ chứa nước, đồi nhỏ.
   Import: dotnet run --project src/TourV.Api -- import-osm national-attractions (lấy hết; --max-per-province N để giữ top N mỗi tỉnh),
   hoặc trang admin "Dữ liệu OSM". Hồ Hoàn Kiếm, Bà Nà Hills... không có thẻ tourism nên dễ bị loại khi giới hạn top N. */
[out:json][timeout:900];
area["ISO3166-1"="VN"][admin_level=2]->.vn;
(
  nwr["tourism"~"^(attraction|viewpoint|museum|theme_park|zoo|aquarium)$"]["name"](area.vn);
  nwr["natural"~"^(beach|waterfall|cave_entrance|bay)$"]["name"](area.vn);
  nwr["natural"~"^(peak|volcano|water|island|spring|wetland)$"]["wikidata"]["name"](area.vn);
  nwr["place"~"^(island|islet)$"]["wikidata"]["name"](area.vn);
  nwr["leisure"~"^(park|garden|nature_reserve)$"]["wikidata"]["name"](area.vn);
  nwr["waterway"="waterfall"]["name"](area.vn);
  nwr["boundary"="national_park"]["name"](area.vn);
  nwr["historic"]["historic"!="no"]["wikidata"]["name"](area.vn);
  nwr["amenity"="place_of_worship"]["wikidata"]["name"](area.vn);
);
out center tags;
