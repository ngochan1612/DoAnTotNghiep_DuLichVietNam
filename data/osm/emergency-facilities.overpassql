/* AT03: cơ sở hỗ trợ khẩn cấp. Bệnh viện và công an trên toàn quốc; trạm y tế, phòng khám, cây xăng ở TP.HCM.
   Import: dotnet run --project src/TourV.Api -- import-osm emergency-facilities --no-wiki */
[out:json][timeout:900];
area["ISO3166-1"="VN"][admin_level=2]->.vn;
area(id:3601973756)->.hcm;
(
  nwr["amenity"="hospital"]["name"](area.vn);
  nwr["amenity"="police"]["name"](area.vn);
  nwr["amenity"~"^(clinic|doctors|fuel)$"]["name"](area.hcm);
);
out center tags;
