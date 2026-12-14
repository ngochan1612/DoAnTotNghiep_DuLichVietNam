/* Chợ và chợ đêm toàn quốc (amenity=marketplace có tên), chốt 12/12/2026: khách hay tìm "chợ Đà Lạt", "chợ đêm Phú Quốc".
   Ánh xạ: Tham quan, thẻ local-food (OsmPlaceMapper). Chợ đã có thẻ tourism=attraction (Chợ Bến Thành) giữ thẻ landmark.
   Import: dotnet run --project src/TourV.Api -- fetch-osm markets, rồi import-osm markets --no-wiki
   (hoặc trang admin "Dữ liệu OSM"). Chạy lại không thêm trùng (theo OsmId). */
[out:json][timeout:900];
area["ISO3166-1"="VN"][admin_level=2]->.vn;
(
  nwr["amenity"="marketplace"]["name"](area.vn);
);
out center tags;
