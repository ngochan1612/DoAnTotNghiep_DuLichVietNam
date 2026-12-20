/// PR (bảng giá cộng đồng) và TI (thời điểm lý tưởng) của một địa điểm.
library;

double? _dn(Object? v) => v == null ? null : (v as num).toDouble();
int _i(Object? v) => (v as num?)?.toInt() ?? 0;
List<Map<String, dynamic>> _maps(Object? v) => [for (final e in (v as List? ?? const [])) Map<String, dynamic>.from(e as Map)];

/// Đường dây nóng du lịch của tỉnh (từ bảng Hotlines ở backend, không viết cứng trong app).
class HotlineRef {
  const HotlineRef({required this.id, required this.name, required this.number});
  final int id;
  final String name;
  final String number;

  static HotlineRef? maybeFromJson(Object? j) =>
      j is Map ? HotlineRef(id: _i(j['id']), name: j['name'] as String, number: j['number'] as String) : null;
}

/// Khớp enum PriceItemType của backend (camelCase).
const priceItemTypes = ['ticket', 'food', 'drink', 'parking', 'room', 'transport', 'rental', 'other'];

/// Thống kê một loại: chỉ có trung vị và P10–P90 khi đủ ≥ 5 báo giá đã duyệt trong 6 tháng.
class PriceStat {
  const PriceStat({required this.itemType, required this.count, required this.enoughData, this.median, this.p10, this.p90});
  final String itemType;
  final int count;
  final bool enoughData;
  final double? median;
  final double? p10;
  final double? p90;

  factory PriceStat.fromJson(Map<String, dynamic> j) => PriceStat(
        itemType: '${j['itemType']}',
        count: _i(j['count']),
        enoughData: j['enoughData'] == true,
        median: _dn(j['median']),
        p10: _dn(j['p10']),
        p90: _dn(j['p90']),
      );
}

class PriceReportItem {
  const PriceReportItem({
    required this.id,
    required this.itemType,
    required this.itemName,
    required this.price,
    required this.paidAt,
    required this.hasReceipt,
    required this.verifiedByLocation,
    this.simulated = false,
    required this.status,
  });
  final String id;
  final String itemType;
  final String itemName;
  final int price;
  final DateTime paidAt;
  final bool hasReceipt;
  final bool verifiedByLocation;
  final bool simulated;
  /// approved | pending | rejected
  final String status;

  factory PriceReportItem.fromJson(Map<String, dynamic> j) => PriceReportItem(
        id: j['id'] as String,
        itemType: '${j['itemType']}',
        itemName: j['itemName'] as String,
        price: _i(j['price']),
        paidAt: DateTime.parse(j['paidAt'] as String),
        hasReceipt: j['hasReceipt'] == true,
        verifiedByLocation: j['verifiedByLocation'] == true,
        simulated: j['simulated'] == true,
        status: '${j['status']}',
      );
}

/// Ước tính theo khu vực (chốt 06/12/2026) khi địa điểm chưa đủ 5 báo giá: trung vị báo giá của các nơi cùng danh mục
/// trong bán kính 2 km (scope nearby), nếu chưa đủ thì trong cả tỉnh (scope province). Cần ≥ 5 báo giá từ ≥ 2 nơi.
class PriceEstimate {
  const PriceEstimate({
    required this.itemType,
    required this.scope,
    required this.count,
    required this.placeCount,
    required this.median,
    required this.p10,
    required this.p90,
    required this.radiusKm,
  });
  final String itemType;
  /// nearby | province
  final String scope;
  final int count;
  final int placeCount;
  final double median;
  final double p10;
  final double p90;
  final double radiusKm;

  bool get nearby => scope == 'nearby';

  factory PriceEstimate.fromJson(Map<String, dynamic> j) => PriceEstimate(
        itemType: '${j['itemType']}',
        scope: '${j['scope']}',
        count: _i(j['count']),
        placeCount: _i(j['placeCount']),
        median: _dn(j['median']) ?? 0,
        p10: _dn(j['p10']) ?? 0,
        p90: _dn(j['p90']) ?? 0,
        radiusKm: _dn(j['radiusKm']) ?? 2,
      );
}

class PriceBoard {
  const PriceBoard({
    required this.stats,
    required this.recent,
    this.tourismHotline,
    required this.minReports,
    required this.windowMonths,
    this.estimates = const [],
    this.catalogPrice,
  });
  final List<PriceStat> stats;
  final List<PriceReportItem> recent;
  final HotlineRef? tourismHotline;
  final int minReports;
  final int windowMonths;
  final List<PriceEstimate> estimates;
  final Map<String, dynamic>? catalogPrice;

  PriceEstimate? estimateFor(String itemType) => estimates.where((e) => e.itemType == itemType).firstOrNull;

  factory PriceBoard.fromJson(Map<String, dynamic> j) => PriceBoard(
        stats: _maps(j['stats']).map(PriceStat.fromJson).toList(),
        recent: _maps(j['recent']).map(PriceReportItem.fromJson).toList(),
        tourismHotline: HotlineRef.maybeFromJson(j['tourismHotline']),
        minReports: _i(j['minReports']),
        windowMonths: _i(j['windowMonths']),
        estimates: _maps(j['estimates']).map(PriceEstimate.fromJson).toList(),
        catalogPrice: j['catalogPrice'] as Map<String, dynamic>?,
      );
}

/// Điểm có nhiều báo giá cao bất thường (chốt 06/12/2026): ≥ 2 báo giá đã duyệt và ≥ 20% số báo giá cao hơn
/// 1,5 × trung vị tham chiếu (trung vị của chính nơi đó nếu đủ dữ liệu, nếu không thì ước tính khu vực).
class PriceHotspot {
  const PriceHotspot({
    required this.placeId,
    required this.name,
    this.address,
    required this.latitude,
    required this.longitude,
    this.provinceName,
    required this.reports,
    required this.unusual,
    required this.rate,
    required this.itemTypes,
    this.tourismHotline,
  });
  final String placeId;
  final String name;
  final String? address;
  final double latitude;
  final double longitude;
  final String? provinceName;
  final int reports;
  final int unusual;
  final double rate;
  final List<String> itemTypes;
  final HotlineRef? tourismHotline;

  factory PriceHotspot.fromJson(Map<String, dynamic> j) => PriceHotspot(
        placeId: j['placeId'] as String,
        name: j['name'] as String,
        address: j['address'] as String?,
        latitude: _dn(j['latitude']) ?? 0,
        longitude: _dn(j['longitude']) ?? 0,
        provinceName: j['provinceName'] as String?,
        reports: _i(j['reports']),
        unusual: _i(j['unusual']),
        rate: _dn(j['rate']) ?? 0,
        itemTypes: [for (final t in (j['itemTypes'] as List? ?? const [])) '$t'],
        tourismHotline: HotlineRef.maybeFromJson(j['tourismHotline']),
      );
}

class PriceHotspots {
  const PriceHotspots({required this.places, required this.minUnusual, required this.minRate, required this.unusualFactor, required this.windowMonths});
  final List<PriceHotspot> places;
  final int minUnusual;
  final double minRate;
  final double unusualFactor;
  final int windowMonths;

  factory PriceHotspots.fromJson(Map<String, dynamic> j) => PriceHotspots(
        places: _maps(j['places']).map(PriceHotspot.fromJson).toList(),
        minUnusual: _i(j['minUnusual']),
        minRate: _dn(j['minRate']) ?? 0.2,
        unusualFactor: _dn(j['unusualFactor']) ?? 1.5,
        windowMonths: _i(j['windowMonths']),
      );
}

/// Kiểm tra khi đang nhập giá: unusual khi giá > 1,5 × trung vị.
class PriceCheck {
  const PriceCheck({this.median, required this.unusual, this.tourismHotline});
  final double? median;
  final bool unusual;
  final HotlineRef? tourismHotline;

  factory PriceCheck.fromJson(Map<String, dynamic> j) => PriceCheck(
        median: _dn(j['median']),
        unusual: j['unusual'] == true,
        tourismHotline: HotlineRef.maybeFromJson(j['tourismHotline']),
      );
}

class PriceReportResult {
  const PriceReportResult({required this.report, required this.unusual, required this.pendingModeration, this.median, this.tourismHotline});
  final PriceReportItem report;
  final bool unusual;
  /// Lệch > 3 × trung vị: vào hàng chờ kiểm duyệt.
  final bool pendingModeration;
  final double? median;
  final HotlineRef? tourismHotline;

  factory PriceReportResult.fromJson(Map<String, dynamic> j) => PriceReportResult(
        report: PriceReportItem.fromJson(Map<String, dynamic>.from(j['report'] as Map)),
        unusual: j['unusual'] == true,
        pendingModeration: j['pendingModeration'] == true,
        median: _dn(j['median']),
        tourismHotline: HotlineRef.maybeFromJson(j['tourismHotline']),
      );
}

class MonthStat {
  const MonthStat({required this.month, required this.checkIns, this.averageRating});
  final int month;
  final int checkIns;
  final double? averageRating;

  factory MonthStat.fromJson(Map<String, dynamic> j) =>
      MonthStat(month: _i(j['month']), checkIns: _i(j['checkIns']), averageRating: _dn(j['averageRating']));
}

/// dayOfWeek: 1 = Thứ Hai … 7 = Chủ Nhật; counts: một giá trị cho mỗi khung giờ.
class WeekdayStat {
  const WeekdayStat({required this.dayOfWeek, required this.counts});
  final int dayOfWeek;
  final List<int> counts;

  factory WeekdayStat.fromJson(Map<String, dynamic> j) =>
      WeekdayStat(dayOfWeek: _i(j['dayOfWeek']), counts: [for (final c in (j['counts'] as List? ?? const [])) _i(c)]);
}

/// TI: chỉ có số liệu khi đủ ≥ 20 check-in (nếu không: "Chưa đủ dữ liệu").
class IdealTime {
  const IdealTime({
    required this.enoughData,
    required this.totalCheckIns,
    required this.minCheckIns,
    required this.byMonth,
    required this.byWeekday,
    required this.slotNames,
    required this.bestMonths,
    this.busiestDayOfWeek,
    this.busiestSlot,
    this.quietestDayOfWeek,
  });

  final bool enoughData;
  final int totalCheckIns;
  final int minCheckIns;
  final List<MonthStat> byMonth;
  final List<WeekdayStat> byWeekday;
  final List<String> slotNames;
  final List<int> bestMonths;
  final int? busiestDayOfWeek;
  final int? busiestSlot;
  final int? quietestDayOfWeek;

  factory IdealTime.fromJson(Map<String, dynamic> j) => IdealTime(
        enoughData: j['enoughData'] == true,
        totalCheckIns: _i(j['totalCheckIns']),
        minCheckIns: _i(j['minCheckIns']),
        byMonth: _maps(j['byMonth']).map(MonthStat.fromJson).toList(),
        byWeekday: _maps(j['byWeekday']).map(WeekdayStat.fromJson).toList(),
        slotNames: [for (final s in (j['slotNames'] as List? ?? const [])) '$s'],
        bestMonths: [for (final m in (j['bestMonths'] as List? ?? const [])) _i(m)],
        busiestDayOfWeek: (j['busiestDayOfWeek'] as num?)?.toInt(),
        busiestSlot: (j['busiestSlot'] as num?)?.toInt(),
        quietestDayOfWeek: (j['quietestDayOfWeek'] as num?)?.toInt(),
      );
}
